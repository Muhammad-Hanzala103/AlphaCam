$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$out='.work/public/AlphaCam'
New-Item -ItemType Directory -Force release | Out-Null
if(!(Test-Path "$out/AlphaCam.exe")){throw 'Publish the Windows receiver first'}
foreach($name in 'AlphaCore.dll','AlphaCamera.dll','AlphaMic.dll','AlphaOpus.dll','AlphaDecode.dll','PhoneCam.LICENSE.txt'){
    Copy-Item "dist/Windows/$name" $out -Force
}
Copy-Item scripts/Install.cmd,scripts/Uninstall.cmd,LICENSE,docs/QUICKSTART.md,docs/NOTICES.txt,docs/LLVM.txt,dist/Opus.txt $out -Force
$version=(Get-Content windows/obj/project.assets.json -Raw|ConvertFrom-Json -AsHashtable).project.frameworks.Values | ForEach-Object {$_.downloadDependencies}|Where-Object {$_.name -eq 'Microsoft.NETCore.App.Runtime.win-x64'}|Select-Object -First 1 -ExpandProperty version
if(!$version){$version=(Get-Content windows/bin/Release/net10.0-windows/win-x64/AlphaCam.runtimeconfig.json -Raw |ConvertFrom-Json).runtimeOptions.includedFrameworks[0].version}
$version=[regex]::Match("$version",'\d+\.\d+\.\d+').Value
$nuget=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{"$HOME\.nuget\packages"}
Copy-Item "$nuget/microsoft.netcore.app.runtime.win-x64/$version/LICENSE.TXT" "$out/RuntimeLicense.txt" -Force
Copy-Item "$nuget/microsoft.netcore.app.runtime.win-x64/$version/THIRD-PARTY-NOTICES.TXT" "$out/RuntimeNotices.txt" -Force
Copy-Item "$nuget/microsoft.windowsdesktop.app.runtime.win-x64/$version/LICENSE" "$out/DesktopLicense.txt" -Force
Copy-Item android/app/src/main/assets/fonts/heading-font-license.txt,android/app/src/main/assets/fonts/latin-font-license.txt $out -Force
$files=@('heading-font-license.txt','latin-font-license.txt','AlphaCam.exe','AlphaCore.dll','AlphaCamera.dll','AlphaMic.dll','AlphaOpus.dll','AlphaDecode.dll','PhoneCam.LICENSE.txt','Install.cmd','Uninstall.cmd','LICENSE','QUICKSTART.md','NOTICES.txt','LLVM.txt','Opus.txt','RuntimeLicense.txt','RuntimeNotices.txt','DesktopLicense.txt')
Copy-Item "$nuget/microsoft.ml.onnxruntime/1.24.4/LICENSE" "$out/OnnxLicense.txt" -Force
Copy-Item "$nuget/microsoft.ml.onnxruntime/1.24.4/ThirdPartyNotices.txt" "$out/OnnxNotices.txt" -Force
Copy-Item docs/Apache.txt $out -Force
$files+=@('OnnxLicense.txt','OnnxNotices.txt','Apache.txt')
$entries=Get-ChildItem $out -Name | Where-Object {$_ -notin 'onnxruntime.lib','onnxruntime_providers_shared.lib'}
if((Compare-Object $files $entries)){throw 'Unexpected release contents'}
$zip=[IO.Compression.ZipFile]::Open("$PWD/release/AlphaCamWindows.zip.new",'Create')
try{
    foreach($name in $files){
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,"$PWD/$out/$name","AlphaCam/$name",'Fastest') | Out-Null
    }
}finally{$zip.Dispose()}
Move-Item -LiteralPath 'release/AlphaCamWindows.zip.new' -Destination 'release/AlphaCamWindows.zip' -Force
