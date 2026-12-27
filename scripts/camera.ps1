$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$compiler = if($env:LLVM_MINGW) { "$env:LLVM_MINGW\bin\clang++.exe" } else { ".work\llvm-mingw-20261215-ucrt-x86_64\bin\clang++.exe" }
New-Item -Force -ItemType Directory dist\Windows | Out-Null
& $compiler -std=c++17 -shared -static -O2 -DUNICODE -D_UNICODE camera/AlphaCamFilter.cpp camera/AlphaCamFilter.def -o dist/Windows/AlphaCamera.dll -lole32 -loleaut32 -luuid -lstrmiids -ladvapi32 -luser32 -lgdi32
if ($LASTEXITCODE) { throw 'Camera compilation failed' }
& $compiler -std=c++17 -shared -static -O2 -DUNICODE -D_UNICODE -DALPHA_MIC camera/AlphaCamFilter.cpp camera/AlphaCameraMic.def -o dist/Windows/AlphaMic.dll -lole32 -loleaut32 -luuid -lstrmiids -ladvapi32 -luser32 -lgdi32
if ($LASTEXITCODE) { throw 'Mic compilation failed' }
Copy-Item camera/LICENSE dist/Windows/PhoneCam.LICENSE.txt
& $compiler -std=c++17 -shared -static -O2 -DUNICODE -D_UNICODE camera/Decoder.cpp -o dist/Windows/AlphaDecode.dll -lole32 -luuid -lmfplat -lmfuuid -lwmcodecdspuuid -ld3d11 -ldxguid
if ($LASTEXITCODE) { throw 'Decoder compilation failed' }
