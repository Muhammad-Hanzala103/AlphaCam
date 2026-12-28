$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
New-Item -ItemType Directory -Path .work -Force | Out-Null
dotnet build tests -c Release --nologo
if($LASTEXITCODE){throw 'Test build failed'}
Copy-Item dist/Windows/AlphaCore.dll,dist/Windows/AlphaDecode.dll,dist/Windows/AlphaOpus.dll tests/bin/Release/net10.0-windows/
dotnet tests/bin/Release/net10.0-windows/Checks.dll core
if($LASTEXITCODE){throw 'Rust core checks failed'}
dotnet tests/bin/Release/net10.0-windows/Checks.dll sound
if($LASTEXITCODE){throw 'Audio test failed'}
ffmpeg -loglevel error -y -f lavfi -i "testsrc2=size=1280x720:rate=30" -frames:v 1 -c:v libx264 -threads 2 -preset ultrafast -tune zerolatency -x264-params 'aud=1' -f h264 .work/other.h264
if($LASTEXITCODE){throw 'Could not create switching fixture'}
foreach($w in @(1280,1920)){
 $h=if($w -eq 1280){720}else{1080}
 ffmpeg -loglevel error -y -f lavfi -i "testsrc2=size=$($w)x$($h):rate=30" -frames:v 90 -c:v libx264 -threads 2 -preset ultrafast -tune zerolatency -x264-params 'aud=1:keyint=30:scenecut=0' -f h264 .work/motion.h264
 if($LASTEXITCODE){throw 'Could not create test fixture'}
 dotnet tests/bin/Release/net10.0-windows/Checks.dll .work/motion.h264 $w
 if($LASTEXITCODE){throw 'Video test failed'}
 dotnet tests/bin/Release/net10.0-windows/Checks.dll .work/motion.h264 $w portrait
 if($LASTEXITCODE){throw 'Portrait video test failed'}
 $stats=ffmpeg -loglevel error -f dshow -video_size "$($w)x$($h)" -pixel_format nv12 -i video=AlphaCam -frames:v 3 -vf 'signalstats,metadata=print:file=-' -f null - 2>&1
 if($LASTEXITCODE -ne 0 -or ($stats | Where-Object { "$_" -eq 'lavfi.signalstats.YMAX=16' }).Count -lt 3){throw 'Output was not black'}
 "PASS black after disconnect $h"
 ffmpeg -loglevel error -y -f lavfi -i "testsrc2=size=$($w)x$($h):rate=60" -frames:v 180 -c:v libx264 -threads 2 -preset ultrafast -tune zerolatency -x264-params 'aud=1:keyint=60:scenecut=0' -f h264 .work/fast.h264
 if($LASTEXITCODE){throw 'Could not create fast fixture'}
 dotnet tests/bin/Release/net10.0-windows/Checks.dll .work/fast.h264 $w 60
 if($LASTEXITCODE){throw 'High speed test failed'}
 if($w -eq 1920){
    dotnet tests/bin/Release/net10.0-windows/Checks.dll .work/fast.h264 $w 60 combined
    if($LASTEXITCODE){throw 'Combined audio and video test failed'}
 }
}