param([ValidateRange(1,300)][int]$Seconds=10,[ValidateSet(30,60)][int]$Fps=60,[ValidateSet('1080x1920','1920x1080','720x1280','1280x720')][string]$Size='1080x1920')
$ErrorActionPreference='Stop'
$m=[IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting("Local\AlphaCam_Frame_v2")
$v=$m.CreateViewAccessor(0,64,[IO.MemoryMappedFiles.MemoryMappedFileAccess]::Read)
try{
    $psi=[Diagnostics.ProcessStartInfo]::new("ffmpeg.exe","-hide_banner -v error -nostats -progress pipe:1 -f dshow -rtbufsize 64M -pixel_format nv12 -video_size $Size -framerate $Fps -i video=AlphaCam -an -t $Seconds -c:v copy -f null -")
    $psi.UseShellExecute=$false
    $psi.CreateNoWindow=$true
    $psi.RedirectStandardOutput=$true
    $psi.RedirectStandardError=$true
    $proc=[Diagnostics.Process]::Start($psi)
    $stdout=$proc.StandardOutput.ReadToEndAsync()
    $stderr=$proc.StandardError.ReadToEndAsync()
    $app=Get-Process AlphaCam
    $cpu=$app.CPU
    $i=$v.ReadInt32(24);$pts=$v.ReadInt64(40)
    $res="$($v.ReadInt32(8))x$($v.ReadInt32(12))"
    $sw=[Diagnostics.Stopwatch]::StartNew()
    if(!$proc.WaitForExit(1000*($Seconds+6))){$proc.Kill();throw 'Timeout'}
    $t=$sw.Elapsed.TotalSeconds
    $last=$v.ReadInt32(24);$lastpts=$v.ReadInt64(40)
    $app.Refresh()
    if($proc.ExitCode){$stderr.Result;throw "Camera read failed"}
    $n=[int](($stdout.Result -split "\n"|Where-Object {$_ -match '^frame='}|Select-Object -Last 1) -replace '^frame=','')
    $f=($last-$i)/2
    [pscustomobject]@{Output=$res;Requested=$Size;Nominal=$v.ReadInt32(36);ReceiverFPS=[math]::Round($f/$t,2);SourcePTSfps=[math]::Round($f*1e6/[math]::Max(1.0,($lastpts-$pts)),2);CameraFrames=$n;Seconds=$Seconds;CameraFPS=$n/$Seconds;ReceiverCPU=[math]::Round(($app.CPU-$cpu)/[Environment]::ProcessorCount/$t*100,1);Warnings=($stderr.Result.Length -gt 0)}|ConvertTo-Json -Compress
}finally{$v.Dispose();$m.Dispose()}