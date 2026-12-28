# AlphaCam

Use an Android phone as a webcam or microphone on a Windows PC. Connect over your local WiFi network, including a PC connected by Ethernet, or use a USB data cable.

**[Download for Android](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest/download/AlphaCam.apk)** · **[Download for Windows](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest/download/AlphaCamWindows.zip)** · [Release notes and checksums](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest)

**[v0.8.0](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/tag/v0.8.0)** · **Android 8+** · **Windows x64** · **Kotlin and Rust** · **[MIT](LICENSE)**

[Setup](#install-and-pair) · [Camera](#camera-controls) · [Microphone](#microphone) · [Troubleshooting](#connection-help) · [Architecture](#architecture) · [Tests](#verification-and-limits) · [Contributing](#contributing)

AlphaCam is for calls, streaming and recording through a compatible PC application. The phone handles capture and encoding. Choose camera only, microphone only or both. After pairing, start from the phone without typing an address every time. The receiver can wait in the Windows tray. Neither device needs a cloud account.

![Windows receiver with a paired phone at rest](docs/Studio.png)

## Requirements

| Device | Requirements |
| --- | --- |
| Android | Android 8.0 or later, Camera2, a supported 720p or 1080p capture mode and AVC encoder for video. The APK includes ARM and Intel libraries for 32 and 64 bit Android. |
| Windows | Windows 10 version 22H2 or Windows 11, x64, with Media Foundation. Windows N editions need the Media Feature Pack. The download includes the .NET Desktop runtime. |
| Network | The phone and PC must be able to reach one another on a private local network. Internet speed is separate from local throughput. |
| Optional USB | Google Android SDK Platform Tools on the PC, a data cable and USB debugging authorized for that PC. |
| Optional audio | A microphone on the phone. Apps that require a Windows system microphone need a separate virtual audio cable. |

No development SDK is required to use WiFi. Available frame rates, lens controls, microphone channels and audio precision depend on the phone. The Windows devices are 64 bit DirectShow sources. Some meeting apps support different capture interfaces.

## Install and pair

1. Download the Windows ZIP from Releases. Extract the entire AlphaCam folder to a permanent location. Close camera clients and run **Install.cmd** once. It registers AlphaCam and AlphaCam Mic for your Windows user and starts the receiver. Keep the folder together. The Windows binaries are unsigned.
2. Open the APK on Android and approve installation for the download source if prompted. Restore that source's previous installation permission afterwards. The APK uses a dedicated release signing key. An older debug build with the same package name cannot be updated in place. Removing a debug build clears its pairing and preferences.
3. Open **Settings** on Windows. Under **Connection**, select your Ethernet or WiFi adapter. Close Settings and click **Start receiver**. Choose WiFi in phone Settings and tap **Scan PC QR**. Treat the QR as private. Tap **Start**. You can also use Manual pairing and compare the confirmation codes.
4. In OBS or VCam select **AlphaCam** as the input. When using VCam effects select **VCam Camera** in the destination app. Match the camera resolution, frame rate and orientation to the phone. Select NV12 when offered.
5. Next time, open the receiver and tap Start on your phone. Settings on Windows can start the receiver at sign in. Only the phone can start streaming.

## Camera controls

Open **Settings** on your phone or **Settings → Camera** in Windows. The main screen keeps the preview, status and start or stop controls visible. Settings on Windows also has **Connection**, **Microphone** and **General** sections. Stream commands apply immediately. Use **Save settings** for preferences.

| Control | What it does |
| --- | --- |
| Video quality | Select 720p or 1080p at 30 or 60 FPS. Select Auto or a target of 2 to 40 Mbps. Apply on either device. The phone reports its accepted target and actual throughput. |
| Orientation | Switch between portrait and landscape on either device. Match the physical phone position and receiving app format. |
| Flash | Start video on a camera with a light. Tap **Flash off** to turn it on. Tap **Flash on** to switch it off. Both screens show the state. Stopping video or rebuilding the camera resets it. When fresh frames stop arriving, Windows shows **Flash** without an on or off state. Try 30 FPS if the camera rejects torch mode at high speed. |
| Focus | At 30 FPS, tap the preview or choose Refocus on a compatible lens. High speed capture uses camera managed focus. |
| Performance | Windows Settings can reduce or disable local preview work. Minimizing also skips preview conversion. The camera feed keeps its own frame rate. |

Use bright light for 60 FPS. Some devices expose fixed high speed modes only. The app can request 120 FPS capture and encode at 60 FPS on supported devices. It can fall back to 30 FPS. Actual delivery varies with the camera, heat, PC load and link quality.

## Microphone

Stop the stream. On the phone open **Settings**, choose video only, video and microphone, or microphone only, then save. The phone remembers your choice. Tap **Start mic** or **Start with mic** to begin. Grant microphone permission only if you want to transmit sound. Voice boost applies up to 24 dB of gain on the phone before encoding. Turn it off for original levels. Microphone only mode shows the peak level on both screens. Audio uses mono Opus at 48 kHz with an 800 byte packet budget every 20 ms. The app requests unprocessed stereo where available and mixes to mono. Android chooses the actual hardware route.

Select **AlphaCam Mic** in a compatible DirectShow app. For a system microphone, install [VB Audio Cable](https://vb-audio.com/Cable/) separately and follow its installation instructions. In AlphaCam on Windows, open Settings, Microphone and enable **Use CABLE Output for calling apps** and save. In the call select **CABLE Output** as the microphone. Keep your headphones as the speaker device. If Windows hides the cable, open Sound Control Panel and show disabled devices. Enable **CABLE Input** in Playback and **CABLE Output** in Recording, or use **Enable call devices** in AlphaCam. This button tries to restore disabled VB Audio endpoints and keep your previous defaults. The virtual playback end must remain enabled for the bridge. Never use it as the speaker in a call. For DirectShow only, leave cable routing off. The receiver does not play a copy of your voice through speakers. Optional PC processing reduces rumble and noise during pauses. PC mute silences output. Stop on the phone to end capture.

![Windows microphone settings showing the call device check](docs/Microphone.png)

## Connection help

* For a stalled WiFi video stream, AlphaCam turns the light off and can retry a previously trusted connection twice while the phone app is visible. Pause or Stop cancels recovery. Sessions using the microphone require a manual restart. If stalls persist, try a less congested WiFi channel or USB.
* If automatic discovery fails, choose Change connection and enter the phone WiFi address shown in AlphaCam. Check guest isolation, VPN routing and the selected PC adapter.
* For USB, install [Platform Tools](https://developer.android.com/tools/releases/platform-tools) and make adb available on PATH. Connect only to a trusted computer. Select USB on both devices and start the receiver before starting the phone. This mode uses an ADB tunnel.
* If a client cannot see the camera, close it, run Install.cmd and reopen the client. Try a matching landscape format and 720p at 30 FPS.
* Close the receiver and video clients, run **Uninstall.cmd** and remove the extracted folder to remove the Windows devices. Use Forget on both devices to clear pairing. See [the guide](docs/QUICKSTART.md) for more details.

## Privacy and responsible use

Pair only devices you control. Obtain consent before transmitting video or sound. The receiver can request orientation, focus, flash, bitrate and resolution during an active camera session. The link uses TLS with a pinned PC certificate. Pairing data stays on the devices. AlphaCam does not save media. Other applications receiving your camera or microphone may record it.

## Architecture

```mermaid
flowchart LR
    A[Camera2] --> B[AVC encoder]
    C[Phone microphone] --> D[Voice boost and mono Opus]
    D --> E[Paired TLS link]
    B --> E
    E --> F[Windows receiver]
    F --> G[Media Foundation decoder]
    G --> H[AlphaCam camera]
    F --> I[Rust audio processing]
    I --> J[AlphaCam Mic]
    I --> K[Optional VB Audio Cable]
    L[Windows settings] --> M[Rust preferences and local SQLite]
```

| Source | Responsibility |
| --- | --- |
| `android/app` | Kotlin interface, Android camera and microphone APIs, hardware encoding and connection management |
| `android/rust` and `android/voice.c` | Stream policy, frame counters and the native Opus adapter |
| `windows/rust` | Preview scheduling, 24 bit PCM processing, optional filtering, mute and preferences through Windows SQLite |
| `windows` | C# Windows Forms interface, device selection, TLS receiver and media integration |
| `camera` | C++ Windows decoder and DirectShow filters |
| `scripts`, `tests`, `docs` | Build, installation, generated media checks and documentation |

Windows stores local preferences in `%LOCALAPPDATA%\AlphaCam\preferences.sqlite3`. The database holds a single settings record. It contains no media, passwords or pairing credentials. On the first launch, the receiver reads earlier preferences from the current user registry. Pairing stays separate. Android stores preferences locally. The repository does not ship a database or require a database server.

## Verification and limits

The Windows checks use generated audio and video to exercise pairing, bitrate, orientation, flash state, disconnect, audio silence on mute, and simultaneous microphone and camera packets. A Windows 11 test run measured 1080p NV12 rotation between 2.36 and 2.62 ms per frame. This is the rotation step only. Prior high CPU load caused dropped frames. The receiver reduces preview work if decoding falls behind and skips it when minimized. This cannot guarantee continuous 60 FPS.

The interface uses English labels, named controls, a dark theme and keyboard navigation in the Windows settings. Android buttons expose action names and the main controls have a minimum height of 48 dp. Screen reader and high DPI coverage is incomplete. Device modes, display scale and call application compatibility need real hardware tests.

## Build and test

See [BUILD.md](BUILD.md) for SDKs, dependencies, compilation, packaging and generated media tests. The compatibility targets describe the intended platform range. Test your own devices before relying on the app for a call.

## Versions and next steps

* **0.8.0** brings grouped settings, a dark Windows title bar, voice boost, cable diagnostics, bounded WiFi video recovery and the Rust desktop library.
* **0.7.0** introduced the public Android and Windows downloads, camera light control and 60 FPS settings.
* Planned coverage includes more Android cameras, Windows 10 devices and longer call tests. A standalone Windows system microphone driver is outside this release.

## Contributing

Open an issue with the app version, OS version, selected mode and steps to reproduce. Omit network addresses, pairing codes, personal data and recordings. For changes, include a focused test and the checks you ran. The maintainer is [Muhammad Hanzala](https://github.com/Muhammad-Hanzala103).

## License

Copyright © 2026 Muhammad Hanzala. AlphaCam is provided under the [MIT License](LICENSE). Retain the copyright and permission notices when distributing copies or substantial portions. Third party components retain their own [licenses](docs/NOTICES.txt). Figtree and Fraunces are bundled under the SIL Open Font License. The Windows filters build on [PhoneCam](camera/LICENSE).
