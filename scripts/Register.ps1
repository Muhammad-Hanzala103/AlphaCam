param([switch]$Remove)
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot 'AlphaCamera.dll'
if(!(Test-Path -LiteralPath $src)){ $src=Join-Path (Split-Path $PSScriptRoot) 'dist\Windows\AlphaCamera.dll' }
if(![Environment]::Is64BitProcess){ throw 'Run in 64 bit PowerShell' }
foreach($file in 'AlphaCamera.dll','AlphaMic.dll'){
$src=Join-Path (Split-Path $src) $file
$folder=Join-Path $env:LOCALAPPDATA ('AlphaCam\Camera\'+(Get-FileHash -LiteralPath $src).Hash.Substring(0,16))
$dll=Join-Path $folder $file
if(!$Remove){
    New-Item -Force -ItemType Directory -Path $folder | Out-Null
    if(!(Test-Path -LiteralPath $dll) -or (Get-FileHash $src).Hash -ne (Get-FileHash $dll).Hash){Copy-Item -LiteralPath $src -Destination $dll -Force}
} else { $dll=$src }
$argsList=if($Remove){'/s /u "'+$dll+'"'}else{'/s "'+$dll+'"'}
$p=Start-Process -WindowStyle Hidden -FilePath "$env:WINDIR\System32\regsvr32.exe" -ArgumentList $argsList -Wait -PassThru
$key='HKCU:\Software\Classes\CLSID\{746FE98D-B912-4F26-B29E-03F6B0EBA247}\InprocServer32'
if($file -eq 'AlphaMic.dll'){$key=$key.Replace('746FE98D-B912-4F26-B29E-03F6B0EBA247','3949BDF6-A0E2-4767-8C72-1B538DBB52CE')}
if($p.ExitCode -ne 0 -or ((Test-Path $key) -eq [bool]$Remove)){throw "Could not update AlphaCam registration ($($p.ExitCode))"}
}
if($Remove){'AlphaCam unregistered'}else{'AlphaCam registered for this user'}