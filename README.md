# AlphaCam

Use an Android phone as a webcam or microphone on a Windows PC. Connect over your local WiFi network, including a PC connected by Ethernet, or use a USB data cable.

**[Android 9 and newer](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest/download/AlphaCam.apk)** · **[Android 8](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest/download/AlphaCamAndroid8.apk)** · **[Download for Windows](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest/download/AlphaCamWindows.zip)** · [Release notes and checksums](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/latest)

**[v0.11.2](https://github.com/Muhammad-Hanzala103/AlphaCam/releases/tag/v0.11.2)** · **Android 8+** · **Windows x64** · **Kotlin and Rust** · **[MIT](LICENSE)**

[Setup](#install-and-pair) · [Studio](#live-studio) · [Recording](#record-locally) · [Camera](#camera-controls) · [Microphone](#microphone) · [Troubleshooting](#connection-help) · [Architecture](#architecture) · [Tests](#verification-and-limits) · [Contributing](#contributing)

AlphaCam is for calls, streaming and recording through a compatible PC application. The phone handles capture and encoding. Choose camera only, microphone only or both. After pairing, start from the phone without typing an address every time. The receiver can wait in the Windows tray. Neither device needs a cloud account.

![Windows receiver with a paired phone at rest](docs/Studio.png)

## Requirements

| Device | Requirements |
| --- | --- |
| Android | Android 8.0 or later, Camera2, a supported 720p or 1080p capture mode and AVC encoder for video. Both APKs include ARM and Intel libraries for 32 and 64 bit Android. Face and hand effects in the Android 9 package require ARM or 64 bit Intel. Android 15 is supported by the standard APK. |
| Windows | Windows 10 version 22H2 or Windows 11, x64, with Media Foundation. Windows N editions need the Media Feature Pack. The download includes the .NET Desktop runtime. |
| Network | The phone and PC must be able to reach one another on a private local network. Internet speed is separate from local throughput. |
| Optional USB | Google Android SDK Platform Tools on the PC, a data cable and USB debugging authorized for that PC. |
| Optional audio | A microphone on the phone. Apps that require a Windows system microphone need a separate virtual audio cable. |

No development SDK is required to use WiFi. Available frame rates, lens controls, microphone channels and audio precision depend on the phone. The Windows devices are 64 bit DirectShow sources. Some meeting apps support different capture interfaces.

## Install and pair

1. Download the Windows ZIP from Releases. Extract the entire AlphaCam folder to a permanent location. Close camera clients and run **Install.cmd** once. It registers AlphaCam and AlphaCam Mic for your Windows user, adds AlphaCam to the Start menu and starts the receiver. Enable **Settings → General → Open in the tray when I sign in** and save for automatic startup. Keep the folder together. The Windows binaries are unsigned.
2. Open the APK on Android and approve installation for the download source if prompted. Restore that source's previous installation permission afterwards. The APK uses a dedicated release signing key. An older debug build with the same package name cannot be updated in place. Removing a debug build clears its pairing and preferences.
3. Open **Settings** on Windows. Under **Connection**, select your Ethernet or WiFi adapter. Close Settings and click **Start receiver**. Choose WiFi in phone Settings and tap **Scan PC QR**. Treat the QR as private. Tap **Start video**. You can also use Manual pairing and compare the confirmation codes.
4. In OBS or VCam select **AlphaCam** as the input. When using VCam effects select **VCam Camera** in the destination app. Match the camera resolution, frame rate and orientation to the phone. Select NV12 when offered.
5. Next time, open the receiver and tap Start on your phone. Settings on Windows can start the receiver at sign in. Only the phone can start streaming.

## Live studio

![Video filters showing names, descriptions, current values and ranges](docs/VideoControls.png)

Install Windows 0.11.2 first, then Android 0.11.2. Paired devices keep their credentials. On Android 17 or later allow local network access for WiFi. USB remains available without this permission.

On your phone, tap **Camera** on the home screen. You can edit controls before you connect. The phone shows the last known values and sends only your pending edits when you reconnect. Windows supplies the other values. The live session synchronizes changes from either screen. To keep a recording private, file choices and recording permission stay on Windows. The studio resets when the Windows app exits.

Each slider shows its name, current value, range and a short description. Select **?** for more detail. For example, **Video exposure** adjusts the processed picture while **Camera exposure** adjusts light during capture. **Recording bitrate** changes the saved file, and **Live video bitrate** changes the stream.

On Windows open **Settings → Camera**. Drag the sliders or use the arrow keys. Use **Original camera** to remove effects and return to continuous autofocus and automatic light without changing audio, recording or stream resolution. **Full frame** clears zoom and pan without changing your focus mode. These two actions work on either device.

| Section | What to try |
| --- | --- |
| Background | Choose portrait blur, removal onto green for OBS, a solid color, a photo, or a looping MP4 or MOV clip. Select the file on Windows first. Use green, blue, another key color or luma with edge softness and threshold controls. Choose a replacement under Key fill. |
| Portrait AI | Select PC or Phone for the person mask. Keep the phone preview open for Phone mode. Windows takes over if masks stop arriving. Face light lifts the detected subject, favoring warm skin tones. It does not track individual faces. |
| Video filters | Try the phone camera looks and exposure steps on supported lenses. The phone returns supported settings and disables these controls during constrained high speed capture. Adjust exposure, gamma, contrast, color, sharpness, zoom, pan, mirror, framing and scroll in the receiver. Choose a PNG, BMP or JPEG for a luma mask or overlay. |
| Tone | Try film, contrast or shadow lift. Import a 1D .cube file for a luminance curve. The curve averages RGB channels and replaces exposure and gamma adjustments. 3D LUTs and OBS plugin binaries are unsupported. |
| Voice filters | Start with Original, Podcast, Clear calls or Warm studio. Adjust gain, high pass, three band EQ, de esser, gate, expander, compression, attack, release, polarity, limiter and pause noise reduction. Gate and expander switch off at the minimum. Microphone mute and cable routing are separate. |
| Sync | Render delay buffers up to 200 ms with a 32 MiB queue cap. Recording audio offset delays recorded audio. Stop recording before rotating the phone or changing stream format. |

### Smart camera

Open **Settings → Modes** on Windows or **Camera → Modes** on Android. Select the info button for a control to learn what it changes. The five presets keep the full frame and leave voice and recording settings alone.

| Mode | Best for | What changes |
| --- | --- | --- |
| Everyday call | One person moving around | Face and eye focus, natural color and full view |
| Low light | An indoor desk | Exposure assistance, subject light and subtle smoothing |
| Portrait studio | An uncluttered shot | Phone segmentation, edge refinement, blur and natural color |
| Shared WiFi | A busy network | Video target of 2 to 4 Mbps in Auto, with lighter portrait settings |
| Reactions | Casual calls | Hand stickers and face color |

**Focus and light.** Keep the phone preview visible. Tap the phone or click within the Windows picture to meter focus on a supported lens. Autofocus normally resumes after three seconds. Choose Lock focus to hold the distance on supported lenses. Tap again to refocus. Continuous uses hardware detection where available. Face and eyes adds landmark tracking. High speed capture may switch to 30 FPS for a tap. Auto lighting uses center weighted brightness, highlights and supported noise reduction. It can switch a dark 60 FPS scene to 30 and retry 60 after sustained brighter light. Automatic changes pause while recording or using flash. The phone cannot promise a fixed frame rate on every camera.

**Bandwidth.** Select Auto bitrate before using the WiFi policy. Motion adaptive raises the target gradually, up to the chosen cap, and backs off when writes or queues slow down. The default cap is 10 Mbps. Manual video targets still take priority, subject to heat and codec limits. A cap covers encoded video, excluding protocol overhead, audio and optional masks. Choose PC portrait processing to save additional WiFi traffic.

**Portrait and reactions.** Hair and hands favors frequent segmentation and edges guided by picture brightness. Use Balanced or Light to reduce processing. Chair cleanup weakens uncertain regions beside the body. It can affect sleeves and cannot reliably separate every chair. Face style, skin softness, framing and eye contact use one tracked face. Eye contact is a subtle local correction for small gaze offsets. It cannot recreate a face turned sideways. The eye line guide appears only on the Windows preview. Hold a heart with both hands, a peace sign or a thumbs up, then release before repeating. Avoid scrolling the picture while using tracking. Keep phone preview visible. Tracking and segmentation are estimates and may fail with occlusion or low contrast.

**Privacy.** Each fresh launch starts with video only. Optional Google MediaPipe models run locally on the phone. During the paired session, the receiver can request tracking. Compact face positions and reaction events travel over the same encrypted link as the video. They are used in memory. Visible effects can appear in recordings. Use Off for tracking effects when they are not needed.

The phone applies supported camera looks before encoding. Portrait AI can run on either device. Composition, tone processing and the voice filters run on Windows. The phone preview does not display the complete composite. An unfiltered image can cross the paired link. Subject segmentation can miss edges or people. Do not rely on it for privacy. The camera uses opaque NV12, so for transparency select **Remove to green** and add a chroma key in OBS.

### Record locally

1. Install a Windows x64 build of [FFmpeg](https://ffmpeg.org/download.html) with DirectShow, libx264 and AAC. Make ffmpeg.exe available on PATH and reopen AlphaCam. This is also needed for looping video backgrounds. Other effects work without FFmpeg.
2. Run Install.cmd to register both AlphaCam devices. Start the matching video and microphone inputs. Under **Recording**, choose MKV or fragmented MP4, video only, video with mic, a separate WAV alongside video, or WAV only. Select encoding rate, FPS, audio bitrate and encoder. Software AVC uses two encoding threads. NVIDIA and Intel modes require a compatible encoder and driver.
3. Obtain consent. Press **Start recording** on Windows, or explicitly allow phone controls for this connection and press Start in the phone Record tab. Look for the recording indicator. Stop before closing the app. Check the files in **Videos / AlphaCam**. If recording fails, check device registration, FFmpeg, available space and software AVC. The WAV output is mono 24 bit PCM. Actual capture precision depends on the source.

No studio media is uploaded. Local files stay in their chosen locations. Recordings contain the processed camera or microphone feed, including effects and mute. Ending the connection stops recording and clears remote recording permission. The application does not start recording on launch.

## Camera controls

Open **Settings** on your phone or **Settings → Camera** in Windows. The main screen keeps the preview, status and start or stop controls visible. Settings on Windows also has **Connection**, **Microphone** and **General** sections. Stream commands apply immediately. Use **Save settings** for preferences.

| Control | What it does |
| --- | --- |
| Video quality | Select 720p or 1080p at 30 or 60 FPS. Select Auto or a target of 2 to 40 Mbps. Apply on either device. The phone reports its accepted target and actual throughput. |
| Orientation | Switch between portrait and landscape on either device. Match the physical phone position and receiving app format. |
| Flash | Start video on a camera with a light. Tap **Flash off** to turn it on. Tap **Flash on** to switch it off. Both screens show the state. Stopping video or rebuilding the camera resets it. When fresh frames stop arriving, Windows shows **Flash** without an on or off state. Try 30 FPS if the camera rejects torch mode at high speed. |
| Focus | Tap either preview or choose Refocus on a compatible lens. High speed capture may switch to 30 FPS for focusing. |
| Performance | Windows Settings can reduce or disable local preview work. Minimizing also skips preview conversion. The camera feed keeps its own frame rate. If the network address changes, automatic WiFi mode scans again while idle. |

Use bright light for 60 FPS. Some devices expose fixed high speed modes only. The app can request 120 FPS capture and encode at 60 FPS on supported devices. It can fall back to 30 FPS. Actual delivery varies with the camera, heat, PC load and link quality.

## Microphone

Stop the stream. On the phone open **Settings**, choose video only, video and microphone, or microphone only, then save. Every fresh launch starts with **Video only**. Microphone sharing lasts for one stream. Pause, Stop, a disconnect or a lens switch clears the choice. Resume uses video only unless you choose a microphone mode again. The default recording mode is also video only. Tap **Start mic** or **Start with mic** to begin. Grant microphone permission only if you want to transmit sound. Voice boost applies up to 24 dB of gain on the phone before encoding. Turn it off for original levels. Microphone only mode shows the peak level on both screens. Audio uses mono Opus at 48 kHz with an 800 byte packet budget every 20 ms. The app requests unprocessed stereo where available and mixes to mono. Android chooses the actual hardware route.

Select **AlphaCam Mic** in a compatible DirectShow app. For a system microphone, install [VB Audio Cable](https://vb-audio.com/Cable/) separately and follow its installation instructions. In AlphaCam on Windows, open Settings, Microphone and enable **Use CABLE Output for calling apps** and save. In the call select **CABLE Output** as the microphone. Keep your headphones as the speaker device. If Windows hides the cable, open Sound Control Panel and show disabled devices. Enable **CABLE Input** in Playback and **CABLE Output** in Recording, or use **Enable call devices** in AlphaCam. This button tries to restore disabled VB Audio endpoints and keep your previous defaults. The virtual playback end must remain enabled for the bridge. Never use it as the speaker in a call. For DirectShow only, leave cable routing off. The receiver does not play a copy of your voice through speakers. Optional PC processing reduces rumble and noise during pauses. PC mute silences output. Stop on the phone to end capture.

![Windows microphone settings showing the call device check](docs/Microphone.png)

## Connection help

* For a stalled WiFi video stream, AlphaCam turns the light off and can retry a previously trusted connection twice while the phone app is visible. Pause or Stop cancels recovery. Sessions using the microphone require a manual restart. If stalls persist, try a less congested WiFi channel or USB.
* If automatic discovery fails, choose Change connection and enter the phone WiFi address shown in AlphaCam. Check guest isolation, VPN routing and the selected PC adapter.
* For USB, install [Platform Tools](https://developer.android.com/tools/releases/platform-tools) and make adb available on PATH. Connect only to a trusted computer. Select USB on both devices and start the receiver before starting the phone. This mode uses an ADB tunnel.
* If a client cannot see the camera, close it, run Install.cmd and reopen the client. Try a matching landscape format and 720p at 30 FPS.
* Close the receiver and video clients, run **Uninstall.cmd** and remove the extracted folder to remove the Windows devices. Use Forget on both devices to clear pairing. See [the guide](docs/QUICKSTART.md) for more details.

## Privacy and responsible use

Pair only devices you control. Obtain consent before transmitting or recording video or sound. The receiver can control camera settings and filters during a session. The link uses TLS with a pinned PC certificate. Pairing data stays on the devices. Recording is optional. Other applications receiving your camera or microphone may record it.

## Architecture

```mermaid
flowchart LR
    A[Camera2] --> B[AVC encoder]
    C[Phone microphone] --> D[Voice boost and mono Opus]
    D --> E[Paired TLS link]
    B --> E
    E --> F[Windows receiver]
    F --> G[Media Foundation decoder]
    G --> N[Rust video filters]
    O[Phone or PC portrait AI] --> N
    N --> H[AlphaCam camera]
    H --> R[Optional local recording]
    J --> R
    F --> I[Rust audio processing]
    I --> J[AlphaCam Mic]
    I --> K[Optional VB Audio Cable]
    L[Windows settings] --> M[Rust preferences and local SQLite]
```

| Source | Responsibility |
| --- | --- |
| `android/app` | Kotlin interface, Android camera and microphone APIs, hardware encoding and connection management |
| `android/rust` and `android/voice.c` | Stream policy, frame counters and the native Opus adapter |
| `windows/rust` | NV12 blending and color processing, preview scheduling, mono DSP, 24 bit PCM processing and Windows SQLite preferences |
| `windows` | C# Windows Forms interface, device selection, TLS receiver and media integration |
| `camera` | C++ Windows decoder and DirectShow filters |
| `scripts`, `tests`, `docs` | Build, installation, generated media checks and documentation |

Windows stores local preferences in `%LOCALAPPDATA%\AlphaCam\preferences.sqlite3`. The database holds a single settings record. It contains no media, passwords or pairing credentials. On the first launch, the receiver reads earlier preferences from the current user registry. Pairing stays separate. Android stores preferences locally. The repository does not ship a database or require a database server.

## Verification and limits

The Android unit tests check single use microphone consent, pending edits, conflict recovery, repeated resets and full frame behavior. The Windows tests exercise 270 settings switches with native slider handles, reject audio in video only mode and verify control negotiation in both directions. Both clients share 62 control positions. The Windows checks use generated audio and video to exercise pairing, bitrate, orientation, flash state, disconnect, audio silence on mute, and simultaneous microphone and camera packets. A Windows 11 test run measured 1080p NV12 rotation between 2.36 and 2.62 ms per frame. This is the rotation step only. Prior high CPU load caused dropped frames. The receiver reduces preview work if decoding falls behind and skips it when minimized. This cannot guarantee continuous 60 FPS.

The interface uses English labels, named controls, a dark theme and keyboard navigation in the Windows settings. Android buttons expose action names and the main controls have a minimum height of 48 dp. Screen reader and high DPI coverage is incomplete. Device modes, display scale and call application compatibility need real hardware tests.

## Build and test

See [BUILD.md](BUILD.md) for SDKs, dependencies, compilation, packaging and generated media tests. The compatibility targets describe the intended platform range. Test your own devices before relying on the app for a call.

## Versions and next steps

* **0.11.2** buffers Windows settings pages and refreshes only the selected controls. Android requires a new microphone choice for each stream. Both apps default to video only recording.
* **0.11.1** keeps names and values visible for all 37 effect sliders, adds range labels and explanations on both platforms, and keeps video backgrounds reading frames when the settings window is busy.
* **0.11.0** adds a phone camera panel before connection, desktop sliders, separate autofocus and zoom, a Start menu shortcut and standby while waiting. Video runs at the selected stream settings when connected, even with the preview hidden.
* **0.10.0** adds Smart camera, adaptive light, shared WiFi controls, tap focus on the PC, guided portrait edges, reaction stickers and a video only launch default. Windows includes an aperture icon and tray controls.
* **0.9.1** targets Android 17, adds explicit backup exclusions, uses the Android platform trust manager with a verified PC certificate, formats camera status with Android resources, and fixes connection and discovery reliability (Android multicast discovery lock and socket reuse on retries, Windows auto-discovery no longer clears manual IP/route selection while Settings is open, session phone-IP caching, clearer TLS/version mismatch errors, and non-throwing video queue offers).
* **0.9.0** adds live studio controls, local portrait masks, voice presets, camera effects and optional recording. The mask model loads only when selected. Camera cadence is requested independently of mask updates. Integration checks use simulated phones. Device validation is still needed.
* **0.8.0** brings grouped settings, a dark Windows title bar, voice boost, cable diagnostics, bounded WiFi video recovery and the Rust desktop library.
* **0.7.0** introduced the public Android and Windows downloads, camera light control and 60 FPS settings.
* Planned coverage includes more Android cameras, Windows 10 devices and longer call tests. A standalone Windows system microphone driver is outside this release.

## Contributing

Open an issue with the app version, OS version, selected mode and steps to reproduce. Omit network addresses, pairing codes, personal data and recordings. For changes, include a focused test and the checks you ran. The maintainer is [Muhammad Hanzala](https://github.com/Muhammad-Hanzala103).

## Credits

[OBS filters](https://obsproject.com/kb/filters-guide) inspired the workflow. [ONNX Runtime](https://onnxruntime.ai/) runs the [MediaPipe selfie model](https://huggingface.co/onnx-community/mediapipe_selfie_segmentation) locally. The Android app also uses [MediaPipe Face Landmarker](https://ai.google.dev/edge/mediapipe/solutions/vision/face_landmarker/android) and [Hand Landmarker](https://ai.google.dev/edge/mediapipe/solutions/vision/hand_landmarker/android). The project does not include OBS, FFmpeg or VB Audio binaries.

## License

Copyright © 2026 Muhammad Hanzala. AlphaCam is provided under the [MIT License](LICENSE). Retain the copyright and permission notices when distributing copies or substantial portions. Third party components retain their own [licenses](docs/NOTICES.txt). Figtree and Fraunces are bundled under the SIL Open Font License. The Windows filters build on [PhoneCam](camera/LICENSE).
