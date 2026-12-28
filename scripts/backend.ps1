$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
. "$PSScriptRoot/targets.ps1"
$linker=Join-Path $tool 'lib/rustlib/x86_64-pc-windows-msvc/bin/rust-lld.exe'
$llvm=if($env:LLVM_MINGW){$env:LLVM_MINGW}else{'.work/llvm-mingw-20261215-ucrt-x86_64'}
New-Item -ItemType Directory -Force dist/Windows,.work/backend|Out-Null
@('LIBRARY winsqlite3.dll','EXPORTS','sqlite3_open16','sqlite3_close','sqlite3_prepare_v2','sqlite3_bind_int','sqlite3_step','sqlite3_column_int','sqlite3_finalize','sqlite3_busy_timeout')|Set-Content .work/backend/sql.def -Encoding ascii
& "$llvm/bin/llvm-dlltool.exe" -m i386:x86-64 -d .work/backend/sql.def -l .work/backend/sql.lib
if($LASTEXITCODE){throw 'Missing Windows SQLite imports'}
@('LIBRARY ucrtbase.dll','EXPORTS','memset')|Set-Content .work/backend/crt.def -Encoding ascii
& "$llvm/bin/llvm-dlltool.exe" -m i386:x86-64 -d .work/backend/crt.def -l .work/backend/crt.lib
if($LASTEXITCODE){throw 'Missing C runtime imports'}
rustc windows/rust/backend.rs --edition 2021 --target x86_64-pc-windows-msvc --crate-type lib --emit obj -C panic=abort -C opt-level=3 -o .work/backend/core.obj
if($LASTEXITCODE){throw 'Rust compile failed'}
& $linker -flavor link /dll /noentry /nodefaultlib /machine:x64 /export:ac_settings /export:ac_audio /export:ac_preview_limit /out:dist/Windows/AlphaCore.dll /implib:.work/backend/core.lib .work/backend/core.obj .work/backend/sql.lib .work/backend/crt.lib
if($LASTEXITCODE){throw 'Rust link failed'}
