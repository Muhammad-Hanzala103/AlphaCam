$targets=@(
    @('armeabi-v7a','armv7-linux-androideabi','arm-linux-androideabi'),
    @('x86','i686-linux-android','i686-linux-android'),
    @('x86_64','x86_64-linux-android','x86_64-linux-android'),
    @('arm64-v8a','aarch64-linux-android','aarch64-linux-android')
)
if(Test-Path .work/cargo/bin/rustc.exe){
 $env:RUSTUP_HOME="$PWD\.work\rustup"; $env:CARGO_HOME="$PWD\.work\cargo"; $env:PATH="$env:CARGO_HOME\bin;$env:PATH"
}
$tool=(rustc --print sysroot)