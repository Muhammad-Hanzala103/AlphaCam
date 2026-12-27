$ErrorActionPreference='Stop'
$os=Get-CimInstance Win32_OperatingSystem
$cpu=Get-CimInstance Win32_Processor
$adb="$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
$phones=if(Test-Path $adb){@(& $adb devices | Where-Object {$_ -match '\sdevice$'}).Count}else{'ADB unavailable'}
$vcam="$env:ProgramFiles\VCam\VCam.exe"
$obs="$env:ProgramFiles\obs-studio\bin\64bit\obs64.exe"
$key='HKCU:\Software\Classes\CLSID\{746FE98D-B912-4F26-B29E-03F6B0EBA247}\InprocServer32'
[pscustomobject]@{
 OS=$os.Caption;Build=$os.Version;Arch=$os.OSArchitecture
 CPU=$cpu.Name;Load=$cpu.LoadPercentage;MemoryMB=[int]($os.TotalVisibleMemorySize/1024)
 Adapters=@(Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion,CurrentHorizontalResolution)
 VCam=if(Test-Path $vcam){(Get-Item $vcam).VersionInfo.ProductVersion}
 OBS=if(Test-Path $obs){(Get-Item $obs).VersionInfo.ProductVersion}
 CameraRegistered=if(Test-Path $key){Test-Path (Get-Item $key).GetValue('')}else{$false}
 AuthorizedAndroidDevices=$phones
 Desktop10=[bool](dotnet --list-runtimes | Select-String '^Microsoft.WindowsDesktop.App 10\.')
} | ConvertTo-Json -Depth 3