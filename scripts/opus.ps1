param([string]$OnlyAbi)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$base="$PWD"
. "$PSScriptRoot\targets.ps1"
$bin=if($env:LLVM_MINGW){"$env:LLVM_MINGW\bin"}else{(Get-Item '.work/llvm-mingw-*/bin').FullName}
$sys="$base/.work/sys/data/data/com.termux/files/usr"
$env:PATH="$bin;$env:PATH"
function Get-CheckedArchive($path,$url,$digest){
 if(!(Test-Path $path)){curl.exe -fsSL --retry 3 $url -o $path}
 if((Get-FileHash $path).Hash -ne $digest){throw "Archive mismatch $path"}
}
New-Item -Force -ItemType Directory .work/sys,dist/Windows,android/app/src/main/jniLibs/arm64-v8a | Out-Null
Get-CheckedArchive .work/opus161.tar.gz https://downloads.xiph.org/releases/opus/opus-1.6.1.tar.gz '6FFCB593207BE92584DF15B32466ED64BBEC99109F007C82205F0194572411A1'
if(!(Test-Path .work/opus-1.6.1/include/opus.h)){tar.exe -xzf .work/opus161.tar.gz -C .work}
if(!(Test-Path "$sys/include/jni.h")){
 Get-CheckedArchive .work/sys/sys.deb https://packages.termux.dev/apt/termux-main/pool/main/n/ndk-sysroot/ndk-sysroot_30_aarch64.deb '73502f9b04fce210c430c83bf9ae2b8e332ba5c319f3eb94a61ba5cef090f787'
 tar.exe -xf .work/sys/sys.deb -C .work/sys
 tar.exe -xf .work/sys/data.tar.xz -C .work/sys ./data/data/com.termux/files/usr/include
}
Copy-Item .work/opus-1.6.1/COPYING dist/Opus.txt
Copy-Item dist/Opus.txt android/app/src/main/assets/Opus.txt
Push-Location .work/opus-1.6.1
try{
 $sources=foreach($mk in 'opus','silk','celt'){
    $lines=(Get-Content -Raw "$($mk)_sources.mk") -replace '\\\r?\n',' '
    foreach($line in $lines -split '\n'){if($line -match '^\w+_SOURCES(_FLOAT)?\s*=\s*(.*)$'){($Matches[2].Trim() -split '\s+')}}
 }
 if($sources.Count -lt 100){throw 'Incomplete Opus source list'}
 $common=@('-O2','-DOPUS_BUILD','-DHAVE_LRINTF','-DHAVE_LRINT','-DUSE_ALLOCA','-Iinclude','-I.','-Icelt','-Isilk','-Isilk/float','-std=gnu11','-Wno-deprecated-declarations')
 $win="$base/dist/Windows/AlphaOpus.dll"
 if(!(Test-Path $win) -or (Get-Item $win).LastWriteTimeUtc -lt (Get-Item "$base/.work/opus161.tar.gz").LastWriteTimeUtc){
   & "$bin/clang.exe" @common -DDLL_EXPORT -shared -static @sources -o $win
   if($LASTEXITCODE){throw 'Windows Opus build failed'}
 }
 foreach($row in $targets){
 $abi,$target,$headers=$row
 if($OnlyAbi -and $OnlyAbi -ne $abi){continue}
 Write-Output "Building Opus for $abi"
 $folder="$base/android/app/src/main/jniLibs/$abi"
 New-Item -ItemType Directory -Path $folder -Force|Out-Null
 $phone="$folder/libalphavoice.so"
 $builtins=(Get-Item "$tool/lib/rustlib/$target/lib/libcompiler_builtins-*.rlib").FullName
 $cross=@("--target=${target}26","-isystem","$sys/include/$headers","-isystem","$sys/include",'-nostdlib','-fPIC','-shared','-fuse-ld=lld')
 $stub="$base/.work/stubs/$abi"
 New-Item -Force -ItemType Directory $stub | Out-Null
 # Android resolves Bionic symbols in libc and libm at load. Only these SONAMEs are needed for linking.
 'void unused(void){}'|Set-Content "$stub/placeholder.c" -Encoding ascii
 foreach($lib in 'libm.so','libc.so'){
   & "$bin/clang-23.exe" @cross "$stub/placeholder.c" "-Wl,-soname,$lib" -o "$stub/$lib"
   if($LASTEXITCODE){throw 'Android linker unavailable'}
 }
 & "$bin/clang-23.exe" @cross @common @sources "$base/android/voice.c" '-Wl,-z,max-page-size=16384,-soname,libalphavoice.so,--no-as-needed' "$stub/libm.so" "$stub/libc.so" $builtins "-Wl,--exclude-libs,ALL" -o $phone
 if($LASTEXITCODE){throw 'Android Opus build failed'}
 & "$bin/llvm-readelf.exe" --dyn-syms $phone | Select-String ' UND |Java_app_'
 }
}finally{Pop-Location}
