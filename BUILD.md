# Build AlphaCam

The public downloads contain the runtime files. This guide is for contributors building from source on Windows x64 with PowerShell 7. Run commands in the repository root. Use an ordinary user account.

## Development tools

* .NET 11 SDK and Desktop Runtime. See global.json for the SDK feature band.
* Java 21, Android SDK platform 37, build tools 36.0.0 and platform tools. Set JAVA_HOME and ANDROID_HOME. Gradle uses the checked in 9.9.4 wrapper, Android Gradle plugin 9.5.3 and Kotlin 2.5.0. The default build uses MediaPipe 1.5.0 for Android 9 and newer. Pass `-Pandroid8` to select 0.10.29 for API 26 and 27. Android Studio can open the android directory.
* LLVM MinGW UCRT x64 with clang 23 and LLD. The build was tested with the 20261215 package. Set LLVM_MINGW to its extracted directory. The scripts also recognize .work/llvm-mingw-20261215-ucrt-x86_64.
* Rust 1.101.0 for the x64 Windows MSVC host with the Android targets below. The Windows Rust library uses rustc, rust lld and the LLVM MinGW import library tool. Windows supplies winsqlite3.dll.
* FFmpeg with DirectShow, AAC and libx264 and ffprobe for tests. FFmpeg is required for recording and looping backgrounds only. The paired camera, portrait processing and voice rack work independently.
* Run scripts/model.ps1 before a standalone Gradle or .NET build. It verifies the pinned portrait, face and hand models and Android dependency notices. The full build calls it automatically. Microsoft ONNX Runtime is restored by NuGet and Gradle.

Tool sources include [Android Studio](https://developer.android.com/studio), [Microsoft .NET](https://dotnet.microsoft.com/download/dotnet/11.0), [LLVM MinGW](https://github.com/mstorsjo/llvm-mingw/releases), [rustup](https://rustup.rs) and [FFmpeg](https://ffmpeg.org/download.html).

```powershell
rustup target add aarch64-linux-android armv7-linux-androideabi x86_64-linux-android i686-linux-android
.\scripts\build.ps1
```

The scripts/backend.ps1 step builds AlphaCore.dll for Windows audio processing, local SQLite preferences and preview scheduling. The build downloads digest checked Opus 1.6.1 source and NDK headers packaged by Termux. It compiles the mobile JNI libraries for all four targets, the Windows Opus library, the native decoder and DirectShow devices, the receiver and a debug APK. NuGet and Gradle resolve managed dependencies. Intermediate tools and archives stay in .work. The Android Gradle build alone does not compile the native libraries.

## Test

Stop the receiver and close camera and audio clients before running these commands. The test pattern and generated audio can appear on the registered devices. Registration is per Windows user.

```powershell
.\scripts\Register.ps1
.\scripts\test.ps1
dotnet tests/bin/Release/net11.0-windows/Checks.dll sound studio
dotnet tests/bin/Release/net11.0-windows/Checks.dll .work/fast.h264 1920 60 combined take
javac -d .work/gain android/app/src/main/java/app/alphacam/mobile/VoiceGain.java tests/VoiceGainCheck.java
java -cp .work/gain app.alphacam.mobile.VoiceGainCheck
dotnet tests/bin/Release/net11.0-windows/Checks.dll .work/fast.h264 1920 60 combined tls12
```

Tests cover the Rust settings database, PCM conversion and mute, preview throttling, authentication, frame validation, orientation, flash commands and state feedback, bitrate updates, format switching, DirectShow delivery, disconnect behavior and generated mono Opus. The combined test interleaves audio and AVC from a simulated phone. It cannot verify a physical camera light. The optional command below requires a separately installed VB Audio virtual cable.

```powershell
dotnet tests/bin/Release/net11.0-windows/Checks.dll sound cable
```

During a consented live video session, scripts/cadence.ps1 compares frame counts using phone presentation times. It discards all frames. To remove the test registration use scripts/Register.ps1 with the Remove switch.

## Release packages

Start with a successful native build. Include the two OFL licenses in both packages. The Figtree regular and bold and Fraunces semibold static instances are bundled in android/app/src/main/assets/fonts and embedded by the Windows project. Publish a Windows receiver with its own runtime, then prepare the ZIP. The release script checks its file list and includes the relevant license notices.

```powershell
.\scripts\model.ps1
dotnet publish windows -c Release -r win-x64 --self-contained true -o .work/public/AlphaCam -p:DebugType=None -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
.\scripts\windowsRelease.ps1
.\android\gradlew.bat -p android :app:lintRelease :app:testDebugUnitTest :app:assembleRelease
```

Sign the unsigned release APK with your own private release key outside the checkout. Set ALPHACAM_KEYSTORE to its path and ALPHACAM_ALIAS to your alias. The signing tool prompts for the password. Keep keys and signing credentials out of Git and release archives.

```powershell
$tools = Join-Path $env:ANDROID_HOME 'build-tools/36.0.0'
& "$tools/zipalign.exe" -P 16 -f 4 android/app/build/outputs/apk/release/app-release-unsigned.apk .work/aligned.apk
& "$tools/apksigner.bat" sign --ks $env:ALPHACAM_KEYSTORE --ks-key-alias $env:ALPHACAM_ALIAS --out release/AlphaCam.apk .work/aligned.apk
& "$tools/apksigner.bat" verify --verbose --print-certs release/AlphaCam.apk
& "$tools/aapt.exe" dump badging release/AlphaCam.apk
Get-FileHash release/AlphaCam.apk,release/AlphaCamWindows.zip
```

Repeat the Gradle command with `-Pandroid8` after signing the standard APK. Use the same key and change the output and verification filename to `AlphaCamAndroid8.apk`. Check that the standard package reports minimum SDK 28, the Android 8 package reports 26 and both include all four ABIs. Confirm that each ABI has both libalpha.so and libalphavoice.so. Test installation and the lamp on a supported phone before claiming hardware coverage.

### Camera checks

Run `rustc --edition 2021 --test android/rust/stream.rs -o .work/policy-tests.exe` and `.work/policy-tests.exe` for exposure limits, automatic WiFi sharing and manual rate protection. Run the Windows core checks with AlphaCore.dll beside Checks.dll. They verify original and extended studio packets, crop, tracker expiration, hand overlays, face color and bounded gaze adjustment using synthetic inputs. Keep the original 50 indices intact. Only send 62 controls after the phone acknowledges the capability greeting.

Before a camera comparison, verify video only mode and use a nonprivate test target. Compare 1080p30 with 1080p60 under the same lighting. Test a dark and bright transition, near and far refocusing, finger motion across hair, a mirror and rotated crop, all three gestures and tracking loss. Measure actual output FPS and target separately. Synthetic checks do not establish real camera performance.
