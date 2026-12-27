# AlphaCam

Use an Android phone as a webcam or microphone on a Windows PC. Connect over your local WiFi network, including a PC connected by Ethernet, or use a USB data cable.

**[Download for Android](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest/download/AlphaCam.apk)** · **[Download for Windows](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest/download/AlphaCamWindows.zip)** · [Release notes and checksums](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest)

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
3. Select Ethernet or WiFi on Windows, then **Start receiver**. Choose WiFi on the phone and tap **Scan PC QR**. Treat the QR as private. Tap **Start**. You can also use Manual pairing and compare the confirmation codes.
4. In OBS or VCam select **AlphaCam** as the input. When using VCam effects select **VCam Camera** in the destination app. Match the camera resolution, frame rate and orientation to the phone. Select NV12 when offered.
5. Next time, open the receiver and tap Start on your phone. Settings on Windows can start the receiver at sign in. Only the phone can start streaming.

## Camera controls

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

Select **AlphaCam Mic** in a compatible DirectShow app. For a system microphone, install [VB Audio Cable](https://vb-audio.com/Cable/) separately and follow its installation instructions. In AlphaCam on Windows, open Settings, Microphone and enable cable routing. In the call select **CABLE Output** as the microphone. Keep your headphones as the speaker device. If Windows hides the cable, open Sound Control Panel and show disabled devices. Enable **CABLE Input** in Playback and **CABLE Output** in Recording, then click **Check cable again**. The receiver does not play a copy of your voice through speakers. Optional PC processing reduces rumble and noise during pauses. PC mute silences output. Stop on the phone to end capture.

## Connection help

* For a stalled WiFi video stream, AlphaCam turns the light off and can retry a previously trusted connection twice while the phone app is visible. Pause or Stop cancels recovery. Sessions using the microphone require a manual restart. If stalls persist, try a less congested WiFi channel or USB.
* If automatic discovery fails, choose Change connection and enter the phone WiFi address shown in AlphaCam. Check guest isolation, VPN routing and the selected PC adapter.
* For USB, install [Platform Tools](https://developer.android.com/tools/releases/platform-tools) and make adb available on PATH. Connect only to a trusted computer. Select USB on both devices and start the receiver before starting the phone. This mode uses an ADB tunnel.
* If a client cannot see the camera, close it, run Install.cmd and reopen the client. Try a matching landscape format and 720p at 30 FPS.
* Close the receiver and video clients, run **Uninstall.cmd** and remove the extracted folder to remove the Windows devices. Use Forget on both devices to clear pairing. See [the guide](docs/QUICKSTART.md) for more details.

## Privacy and responsible use

Pair only devices you control. Obtain consent before transmitting video or sound. The receiver can request orientation, focus, flash, bitrate and resolution during an active camera session. The link uses TLS with a pinned PC certificate. Pairing data stays on the devices. AlphaCam does not save media. Other applications receiving your camera or microphone may record it.

## Build and test

See [BUILD.md](BUILD.md) for SDKs, dependencies, compilation, packaging and generated media tests. The compatibility targets describe the intended platform range. Test your own devices before relying on the app for a call.

## License

Copyright © 2026 Muhammad Hanzala. AlphaCam is provided under the [MIT License](LICENSE). Retain the copyright and permission notices when distributing copies or substantial portions. Third party components retain their own [licenses](docs/NOTICES.txt). The Windows filters build on [PhoneCam](camera/LICENSE).
