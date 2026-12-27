param([ValidateRange(5,60)][int]$Seconds=15)
$ErrorActionPreference='Stop'
$m=[IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting("Local\AlphaCam_Frame_v2")
$v=$m.CreateViewAccessor(0,64,[IO.MemoryMappedFiles.MemoryMappedFileAccess]::Read)
function Read-Publication {
    for($j=0;$j -lt 20;$j++){
        $a=$v.ReadUInt32(24)
        if($a -eq 0){throw 'Video stopped'}
        if($a%2){Start-Sleep -Milliseconds 1;continue}
        $stamp=$v.ReadInt64(40)
        if($a -eq $v.ReadUInt32(24)){return [pscustomobject]@{Serial=$a;PTS=$stamp}}
    }
    throw 'Busy producer'
}
$p=$null
try{
    $start=Read-Publication
    $Size="$($v.ReadInt32(8))x$($v.ReadInt32(12))"
    $Fps=$v.ReadInt32(36)
    $psi=[Diagnostics.ProcessStartInfo]::new('ffmpeg.exe',"-hide_banner -v error -nostats -stats_period 0.25 -progress pipe:1 -f dshow -rtbufsize 64M -pixel_format nv12 -video_size $Size -framerate $Fps -i video=AlphaCam -an -t $($Seconds*2+5) -c:v copy -f null -")
    $psi.UseShellExecute=$false;$psi.CreateNoWindow=$true;$psi.RedirectStandardOutput=$true
    $p=[Diagnostics.Process]::Start($psi)
    $first=$null
    while(($line=$p.StandardOutput.ReadLine()) -ne $null){
        if($line -notmatch '^frame=\s*(\d+)'){continue}
        $n=[int]$Matches[1]
        $now=Read-Publication
        if($n -lt $Fps){continue}
        if(!$first){$first=$now;$base=$n;continue}
        if("$($v.ReadInt32(8))x$($v.ReadInt32(12))" -ne $Size -or $v.ReadInt32(36) -ne $Fps){throw 'Mode changed'}
        $sec=($now.PTS-$first.PTS)/1e6
        if($sec -ge $Seconds){
            $published=($now.Serial-$first.Serial)/2
            [pscustomobject]@{Size=$Size;SensorSeconds=[math]::Round($sec,3);Received=$published;DirectShow=$n-$base;ReceivedFPS=[math]::Round($published/$sec,2);CameraFPS=[math]::Round(($n-$base)/$sec,2)} | ConvertTo-Json -Compress
            return
        }
    }
    throw 'The camera ended before the measurement window'
}finally{
    if($p){if(!$p.HasExited){$p.Kill()};$p.Dispose()}
    $v.Dispose();$m.Dispose()
}