$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
if(Test-Path .work/cargo/bin/rustc.exe){
 $env:RUSTUP_HOME="$PWD\.work\rustup"; $env:CARGO_HOME="$PWD\.work\cargo"; $env:PATH="$env:CARGO_HOME\bin;$env:PATH"
}
. "$PSScriptRoot\targets.ps1"
foreach($row in $targets){
$abi,$target,$headers=$row
$linker=Join-Path $tool 'lib\rustlib\x86_64-pc-windows-msvc\bin\rust-lld.exe'
$dest="android/app/src/main/jniLibs/$abi"
New-Item -ItemType Directory -Force $dest | Out-Null
rustc android/rust/stream.rs --edition 2021 --target $target --crate-type cdylib -C 'panic=abort' -C 'opt-level=3' -C 'lto=fat' -C 'strip=symbols' -C "linker=$linker" -C 'linker-flavor=ld.lld' -C 'link-arg=--no-undefined' -C 'link-arg=-z' -C 'link-arg=max-page-size=16384' -C 'link-arg=-soname=libalpha.so' -o "$dest/libalpha.so"
if($LASTEXITCODE){throw 'Rust mobile core failed'}
}
