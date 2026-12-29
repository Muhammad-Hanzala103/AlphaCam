param([switch]$SkipPhone,[switch]$SkipCamera)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
if(!$env:ANDROID_HOME){$env:ANDROID_HOME="$env:LOCALAPPDATA\Android\Sdk"}
if(!$env:JAVA_HOME -and (Test-Path "$env:ProgramFiles\Android\Android Studio\jbr\bin\java.exe")){
    $env:JAVA_HOME="$env:ProgramFiles\Android\Android Studio\jbr"
}
New-Item -ItemType Directory dist/Windows -Force | Out-Null
if(!(Test-Path dist/Windows/AlphaOpus.dll) -or !$SkipPhone){& "$PSScriptRoot\opus.ps1"}
if(!$SkipCamera){& "$PSScriptRoot\camera.ps1"}
& "$PSScriptRoot/model.ps1"
& "$PSScriptRoot/backend.ps1"
dotnet publish windows -c Release --self-contained false -o dist/Windows -p:DebugType=None
if($LASTEXITCODE){throw 'Windows build failed. Close AlphaCam before publishing.'}
if(!$SkipPhone){
    & "$PSScriptRoot\rust.ps1"
    & .\android\gradlew.bat -p android assembleDebug
    if($LASTEXITCODE){throw 'APK build failed'}
    Copy-Item android/app/build/outputs/apk/debug/app-debug.apk dist/AlphaCam.apk -Force
    & "$env:ANDROID_HOME\build-tools\36.0.0\apksigner.bat" verify dist/AlphaCam.apk
    if($LASTEXITCODE){throw 'APK signature check failed'}
}
& "$PSScriptRoot\package.ps1"
