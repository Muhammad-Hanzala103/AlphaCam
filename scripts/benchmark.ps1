param([ValidateSet('AlphaCam','VCam Camera')][string]$Camera='AlphaCam',[ValidateSet(720,1080)][int]$Height=720,[ValidateRange(1,3600)][int]$Seconds=10,[ValidateSet('USB','LAN','Unknown')][string]$Link='Unknown',[switch]$ExpectBlack)
$ErrorActionPreference='Stop'
$size=if($Height -eq 720){'1280x720'}else{'1920x1080'}
$psi=New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName=(Get-Command ffmpeg.exe -ErrorAction Stop).Source
$psi.Arguments='-hide_banner -loglevel error -f dshow -rtbufsize 48M -pixel_format nv12 -video_size '+$size+' -framerate 30 -i "video='+$Camera+'" -an -t '+$Seconds+' -fps_mode passthrough -f framemd5 -'
$psi.UseShellExecute=$false
$psi.CreateNoWindow=$true
$psi.RedirectStandardOutput=$true
$psi.RedirectStandardError=$true
$p=[Diagnostics.Process]::Start($psi)
$stdout=$p.StandardOutput.ReadToEndAsync()
$stderr=$p.StandardError.ReadToEndAsync()
if(!$p.WaitForExit(1000*($Seconds+18))){$p.Kill();throw 'Camera timeout'}
if($p.ExitCode){throw $stderr.Result}
$lines=@($stdout.Result -split "\n" | Where-Object {$_ -match '^0,'})
if(!$lines.Count){throw 'No frames'}
$hashes=@($lines | ForEach-Object {($_ -split ',')[-1].Trim()})
$unique=@($hashes | Sort-Object -Unique).Count
$black=(& ffmpeg.exe -v error -f lavfi -i "color=black:size=$size,format=nv12" -frames:v 1 -f md5 -) -replace '^MD5=',''
$blackCount=@($hashes | Where-Object {$_ -eq $black}).Count
[pscustomobject]@{Camera=$Camera;Link=$Link;Requested=$size;Seconds=$Seconds;Frames=$lines.Count;DistinctFrames=$unique;BlackFrames=$blackCount;DistinctFPS=[math]::Round($unique/$Seconds,2);FFmpegWarnings=($stderr.Result.Length -gt 0)} | ConvertTo-Json -Compress
if($ExpectBlack){if($blackCount -ne $lines.Count){throw 'Nonblack frames detected'}}
elseif($unique -le 1){throw 'No changing frames detected'}