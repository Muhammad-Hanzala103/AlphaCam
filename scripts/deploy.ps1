param([string]$Serial)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$adb=if($env:ANDROID_HOME){"$env:ANDROID_HOME\platform-tools\adb.exe"}else{"$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"}
$all=@(& $adb devices | Where-Object {$_ -match '^(\S+)\s+(device|offline|unauthorized)\b'})
if(!$Serial){
 if($all.Count -ne 1){throw 'Connect one Android device over USB or specify Serial.'}
 $Serial=($all[0] -split '\s+')[0]
}
if($Serial -match ':|_adb|^emulator' -or !($all | Where-Object {($_ -split '\s+')[0] -eq $Serial -and ($_ -split '\s+')[1] -eq 'device'})){throw 'Select an authorized USB phone.'}
$sdk=[int](& $adb -s $Serial shell getprop ro.build.version.sdk)
if($sdk -lt 26){throw 'AlphaCam requires Android 8 or newer.'}
if(!(Test-Path -LiteralPath 'dist\AlphaCam.apk')){throw 'Build the debug APK first.'}
& $adb -s $Serial install -r 'dist\AlphaCam.apk'
if($LASTEXITCODE){throw 'Installation failed. Check the phone for a confirmation prompt. Keep existing data.'}
& $adb -s $Serial shell am start -W -n app.alphacam.mobile/.Home
if($LASTEXITCODE){throw 'Launch failed.'}