# AlphaCam 0.11.2

## Live studio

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

## Daily use

With both apps updated and paired, launch AlphaCam on the PC and tap Start on your phone. Windows automatically waits for the phone on your local network. To connect without opening the desktop app by hand, turn on Open in the tray when I sign in in AlphaCam Settings under General. This starts only the receiver. The phone always controls capture. To change to USB, open Settings, choose Connection and then Change connection on Windows and select the phone.

## First connection

1. Extract AlphaCamWindows.zip to a permanent folder on Windows 10 22H2 or Windows 11 x64. Run Install.cmd once, then restart any open video clients. Launch AlphaCam.exe for subsequent sessions. Keep the app folder together.
2. Install AlphaCam.apk for Android 9 and newer or AlphaCamAndroid8.apk for Android 8. Open Settings. Choose Landscape for a horizontal mount with the USB socket to the right, or Portrait for a vertical mount with the socket at the bottom.
3. For USB use a data cable. On a phone you own, enable Developer Options by tapping the OS version repeatedly in About phone. In Additional settings open Developer options and enable USB debugging. Accept the trust prompt only for your own computer. Windows needs Google Platform Tools on PATH or in the Android SDK. Refresh the receiver and choose USB. If multiple phones are listed, choose the correct one. USB uses a private ADB tunnel, not native UVC.
4. For WiFi, put both devices on the same local network. Connect the PC by Ethernet and choose its Ethernet adapter in AlphaCam. Tap WiFi in phone Settings. Enter the phone IP displayed on that screen in the Windows phone IP field, or leave it empty for automatic discovery. Windows connects to the phone. No inbound PC firewall rule is needed. If the phone IP changes, refresh it here. Check guest isolation and VPN routing if discovery fails.
5. Close Settings and press Start receiver. On an unpaired phone, choose Scan PC QR, allow Camera access, scan within three minutes, then tap Start. For manual pairing, choose the same connection type on both devices and use Manual pairing. Enter the PC fingerprint on the phone and confirm only matching codes. Keep the invitation private. Allow notifications to make Stop available in the notification area.
6. For subsequent sessions start the PC receiver, then tap Start on the phone. To change connections, stop both ends, choose USB or Ethernet in Windows receiver Settings, choose USB or WiFi on the phone, and start both ends. The pairing stays the same.

## Flash and camera orientation

During capture on a supported lens, open Settings and tap Flash off to turn on the continuous light. Tap Flash on to turn it off. The phone and PC share this state. Switch to 30 FPS if the high speed camera mode rejects the light. The flash resets when the camera is stopped or reconfigured.

On the phone, open Settings and tap Portrait or Landscape in Camera. The teal button shows the selected mode. Turn the phone to match. You can change orientation before or during capture. The phone saves your choice. Scroll the controls for additional options.

Portrait offers 720 × 1280 or 1080 × 1920. Landscape offers 1280 × 720 or 1920 × 1080. In OBS, use a matching capture resolution and canvas for a full vertical or horizontal picture. Existing clients keep their selected output size. A widescreen client may show side bars when receiving a portrait picture. Restart a client if the new vertical sizes are missing.

Use the matching Windows receiver with this phone update. The Windows receiver also accepts earlier AlphaCam clients.

## Resolution and bitrate

Open Settings on the phone and tap the current resolution or Bitrate. Select 720p or 1080p and 30 or 60 FPS. Keep Auto bitrate on or turn it off and drag the slider to select 2 to 40 Mbps. Press Apply. Choices are saved on the phone separately for USB and WiFi. Each resolution also remembers its last bitrate choice.

During a live stream, use the resolution menu and bitrate slider under Settings, Camera on Windows, then press Apply. The phone confirms its settings. A resolution change briefly pauses the video while the camera reconfigures. The virtual camera output keeps the format chosen by the receiving app.

For USB, Auto targets 28 Mbps at 1080p60, 16 Mbps at 1080p30 and 12 or 8 Mbps at 720p60 or 720p30. See Smart camera for WiFi.

Use bright light for 60 FPS. On supported Xiaomi cameras the phone uses high speed capture and lets the camera handle focus. At 30 FPS tap the preview or choose Refocus in Windows on autofocus lenses. Continuous autofocus resumes after three seconds. Choose To portrait or To landscape in Windows to change the phone as well. Turn the physical phone to match.

In the Windows receiver, Settings and General control the local preview rate. Choose 15 FPS or Off to save processing power. Minimize to skip the preview. The camera output continues at the requested stream rate when possible.

## Phone microphone

Stop streaming before changing media. On the phone open Settings and choose Video only, Video and microphone, or Microphone only. Save, then tap Start mic or Start with mic and allow microphone access if requested. Pause, Stop, a lens switch or a disconnect resets sharing to Video only. Choose a mic mode again before starting if you need audio. Recording defaults to Video only. Voice boost on the phone raises quiet input by up to 24 dB before encoding. Turn it off for original levels. In microphone only mode, watch the peak level on both screens while you speak. Audio uses Opus at 48 kHz with a 320 kbps mono packet budget. The app prefers the built in stereo input and mixes to mono. Actual channel routing and precision depend on Android. The live Settings panel reports the available input. Audio is saved only when recording is started.

In a DirectShow client choose AlphaCam Mic. It offers mono PCM at 48 kHz, with a 16 bit default for compatibility and 24 bit where the client can negotiate it. For calling apps install VB Audio Cable from its publisher, turn on Use CABLE Output for calling apps under Settings, Microphone in the Windows receiver and select CABLE Output as the microphone in the call. Leave speakers on your headphones. If the cable is installed but missing, open Windows Sound and show disabled devices in both lists. Enable CABLE Input under Playback and CABLE Output under Recording. For installed but disabled devices, the Enable call devices button attempts this repair. Save settings after enabling both devices. CABLE Input is a virtual destination used by the cable. Never select it as the speaker in a call. No sound plays through the speakers automatically. The PC audio panel has a mute switch, a level indicator and optional rumble filtering and noise reduction during pauses. Muting on Windows silences outputs. Stop on the phone to end capture.

## Choose a camera

For a direct feed, select AlphaCam as a Video Capture Device in OBS or choose it in your calling app. Match the resolution to the phone, with matching FPS and NV12 where available. To recover, choose 720p and Auto.

For effects, open VCam, go to Camera and choose AlphaCam under Device. Choose VCam Camera in OBS or your meeting preview. Refresh the camera list or reopen the client if missing. Choose AlphaCam directly to remove the effects. Do not route VCam back to itself. VCam manages its own effects and license.

## Five minute check

Move a sheet of paper in front of the lens and check the direct view. Confirm text and motion in VCam and in an OBS preview with VCam Camera selected. Stop the phone and verify that no private image remains. A VCam background can remain. Turn off video in the receiving app if it holds a frame. Restart, unplug USB and verify privacy again. Reconnect and refresh the desktop receiver before restarting the phone. Repeat using WiFi.

## Privacy and removal

Video only is the first launch default. Stop ends camera and microphone capture. Turn off launch at sign in before removal. Closing the desktop window stops its receiver. Use Forget phone on the PC and Forget PC on the phone to reset pairing. To remove the app, close camera clients and AlphaCam, run Uninstall.cmd, uninstall the Android app, and remove the extracted folder. Local identity files, preferences.sqlite3 and cached camera DLLs remain under %LOCALAPPDATA%\AlphaCam until you remove that folder. Revoke USB debugging trust on the phone if desired.
