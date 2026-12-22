# MP4A — Music Player 4 Audiophiles

**MP4A** (**M**usic **P**layer **4** **A**udiophiles) is a local Windows 11 desktop music player built for bit-perfect playback, headphone DSP, and real-time signal inspection. It indexes and plays music from its original location on your PC.

[![Latest release](https://img.shields.io/github/v/release/Pragadeesh043/MP4A?label=Release&color=2563eb)](https://github.com/Pragadeesh043/MP4A/releases/latest) [![Total release asset downloads](https://img.shields.io/github/downloads/Pragadeesh043/MP4A/total?label=Asset%20downloads&color=64748b)](https://github.com/Pragadeesh043/MP4A/releases) [![MIT license](https://img.shields.io/github/license/Pragadeesh043/MP4A?label=License&color=16a34a)](LICENSE)

![Platform: Windows 11 x64](https://img.shields.io/badge/Platform-Windows_11_x64-2563eb) ![Desktop: C# and WinUI](https://img.shields.io/badge/Desktop-C%23_%2B_WinUI-7c3aed) ![Interface: React and WebView2](https://img.shields.io/badge/Interface-React_%2B_WebView2-0891b2)

![Audio: FFmpeg](https://img.shields.io/badge/Decoding-FFmpeg-16a34a) ![Audio: WASAPI and ASIO](https://img.shields.io/badge/Output-WASAPI_%2B_ASIO-f97316) ![Optional Atmos rendering: Cavern](https://img.shields.io/badge/Optional%20Atmos-Cavern-be185d)

[**Download for Windows 11 x64**](https://github.com/Pragadeesh043/MP4A/releases/latest) · [Changelog](CHANGELOG.md) · [Report an issue](https://github.com/Pragadeesh043/MP4A/issues) · [Privacy policy](PRIVACY.md)

v1.0.13 adds offline headphone EQ discovery and named listening profiles inside the DSP window, with safe preview, comparison, and rollback. See the [changelog](CHANGELOG.md) and [listening-profile guide](docs/listening-profiles.md) for details.
![Discover album carousel](Screenshots/Screenshot%202026-12-13%20090156.png)

> The feature list below describes v1.0.13. See the [changelog](CHANGELOG.md) for verification limits.

## Features

### Local Library & Navigation

- **Import and browse.** Add folders or individual files from **Settings**. Tracks appear in playable batches during a folder scan, and Browse loads 256px thumbnails as they come into view. Review import results, retry failed files, and resume an interrupted track after its music source reconnects.
- **Library-only corrections.** Edit tags and artwork in Track Details. Corrections survive rescans, can be reverted, and leave the source files untouched.
- **Reset library.** Use **Settings → Reset library…** to clear the local catalog and artwork cache, listening history, queue, playlists, and remembered folders. The confirmation explains what is cleared. Your original audio files, output preferences, and custom EQ presets are preserved.
- **Library backup and recovery.** MP4A creates a complete SQLite snapshot before a library reset or before a different app version opens an existing library. Snapshots preserve playlists, sources, output preferences and DSP presets. A validated backup can be restored using `--restore-library-backup`.
- **Discover Cover Flow.** Discover reshuffles albums on entry. Click a cover to open its album, or use the arrow keys when a cover has focus. The caption shows only the album name; reduced motion turns off automatic rotation and drift.
- **Playlists.** Create named playlists, add the current track from either player view, and remove entries or delete a playlist. Your playlists appear on Discover and in the sidebar. The Playlists view imports and exports UTF-8 `.m3u` and `.m3u8` files containing local audio paths. M3U/M3U8 imports ask before opening explicit UNC network entries and support cancellation.
- **Search and filters.** Press `Ctrl+K` to search the current view. Library searches album names with case-insensitive partial matches as you type; open an album directly, use Back to return to results, or clear search to return to Songs. Screen readers announce match counts. Open **Library tools** for filters including codec, sample rate, bit depth, genre, rating, and play count.
- **Up Next.** Add, play, or remove manually queued tracks. When the manual queue is empty and Shuffle is on, select one of the next five entries to play it now and continue from that point in the shuffle order. **Repeat One** loops the current song and still lets you skip manually.
- **Keyboard shortcuts.** Press Space to play or pause, Left or Right to seek five seconds, and hold Shift to seek 30 seconds. Up and Down adjust volume where the output supports it. Press `M` to mute or restore volume, `S` to toggle shuffle, and Escape to close the active panel. Open **Settings → Keyboard shortcuts** for the full list.
- **Formats.** Play E-AC-3 (Dolby Digital Plus) in M4A with the bundled decoder, along with FLAC, ALAC, WAV, AIFF/AIFC, WavPack, APE, TAK, AAC, MP3, Opus, Ogg Vorbis, Musepack, DSF, and DSDIFF. Open CUE sheets as individual tracks and import SACD ISOs with the optional helper below.

### Windows Audio Output & Bit-Perfect Playback

- **PCM output.** Use shared stereo, binaural headphones with Steam Audio HRTF, or 7.1 output for a device or HeSuVi. WASAPI Exclusive direct PCM negotiates sample rate and bit depth per track and preserves decoded integer samples during playback, with DSP bypassed. Optional Strict direct PCM skips startup and pause fades; abrupt pauses can click. Exclusive DSP mode adds double-precision resampling with linear or minimum phase and optional dither or noise shaping.
- **ASIO PCM (experimental).** Send stereo 32-bit floating-point PCM through a compatible 64-bit ASIO driver, with DSP and software volume available. This is not a bit-perfect route, and hardware compatibility must be verified per device. Probe supported WASAPI exclusive PCM sample rates and bit depths from Output settings.
- **Dolby Digital Plus Atmos for headphones.** Cavern-enabled builds can render local 48 kHz E-AC-3 JOC tracks live. In **Output settings → Binaural headphones**, enable **Use Cavern for Dolby Digital Plus Atmos** for your headphone output and save. Signal Inspector identifies live Cavern playback. Credits and license details are in **Settings → About**.
- **DSD output.** Play uncompressed DSD via WASAPI Exclusive DSD over PCM (DoP) with a compatible DAC, or via native DSD with a compatible 64-bit ASIO driver. DSD decoding to PCM is also available.
- **Playback and profiles.** Play compatible neighboring tracks gaplessly, preload tracks within a configurable RAM limit, and adjust PCM pause and resume fades. Save per-device routing, DSP, and volume settings, including digital volume, fixed line-out, and hardware volume and mute where supported.
- **Signal path.** The live pill distinguishes the source format and rate from the PCM output rate when they differ. Open the Signal Inspector for processing stages and available hardware readback, including the 3 dB of headroom applied before sample-rate conversion in Shared 7.1.

### Headphone DSP & Acoustic Processing

- **Listening profiles.** Open DSP to find an exact headphone or IEM in the offline OPRA correction catalog, preview its modeled EQ, and save a named profile with the output route, volume, crossfeed, loudness and FIR settings. Confirm before applying, undo the last change, and compare EQ on a processed route. Passive headphones are selected manually; the catalog does not provide raw measured response curves.
- **Equalization.** Preview 16 graphic EQ curves, including Flat, Warm and Bright Tilt, Telephone, and V, M, W, and U. **Apply DSP** commits the curve with its preset trim and peak protection. Build a parametric EQ with up to 64 bands, adjustable frequency, gain, and Q, eight filter shapes, and separate L/R response curves. Import AutoEQ or compatible Equalizer APO presets.
- **Headphone and stereo controls.** Adjust crossfeed, preamp, bass shelf, stereo width, balance, and polarity. Optional 20 Hz subsonic filtering removes DC and low-frequency rumble. Stereo width above 100% reserves headroom against width-only clipping; opt-in matrix headroom reduces coherent multichannel downmix peaks. Load validated mono or stereo PCM WAV impulses for FIR convolution, and bypass FIR independently for comparison while retaining other DSP settings.
- **Loudness and presets.** Apply track or album ReplayGain or R128 normalization with adjustable headroom and stereo true-peak brickwall limiting. Save and recall your own DSP presets.

### Real-Time Signal Inspection

- **Plots and meters.** View a live waveform oscilloscope, FFT spectrum analyzer, scrolling spectrogram (Now Playing and Signal Inspector), and stereo phase scope. Monitor per-channel peak levels in dBFS, including L/R, with peak hold, plus `LUFS-M`, **True Peak** in dBTP, and stereo **Correlation**. Accessible help explains the readings.
- **Diagnostics.** Inspect source and output peak, RMS, clipping, limiter gain reduction, and audio processing load as a percentage of block time. Playback health reports buffer events, output route changes, source disconnects and underruns. Raw DSD routes show transport details.

### Now Playing, Lyrics & Metadata

- **Now Playing.** Expand the player for a dithered backdrop drawn from album art. While music plays, the main interface takes on a tint from the playing track’s artwork. Follow time-synced lyrics from embedded tags or a matching `.lrc` file, and select a line to seek. The seek bar previews the time under the pointer, and the modal queue supports keyboard focus management.
- **Settings.** Open Settings from the sidebar to find the installed build version, GitHub links, plain-language audio feature explanations, and shortcuts to output settings, DSP, and the keyboard reference.
- **Taskbar widget (experimental).** Choose **Settings → Show taskbar widget** for a compact rounded black controller with album art and previous, play/pause, and next buttons. It appears in an available slot on the left half of the Windows 11 taskbar. Use **Hide taskbar widget** to remove it. Placement depends on the taskbar layout and available space.
- **Track Info.** See format, sample rate, bit depth, channels, bitrate, and duration. Open file details for the path, container, size, tags, and rating. View full-size artwork and local PDF booklets.
- **File analysis.** Scan tracks or editions for loudness and ReplayGain. Track scans also report true peak, estimated dynamic range, spectral cutoff checks, and file integrity via FLAC PCM MD5 verification or a SHA-256 hash.

## Screenshots

| Browse album grid | Library track list |
| --- | --- |
| ![Browse album grid](Screenshots/Screenshot%202026-12-13%20090545.png) | ![Library track list](Screenshots/Screenshot%202026-12-13%20090610.png) |

| Playlists and import controls | Now Playing with Live Signal |
| --- | --- |
| ![Playlists and import controls](Screenshots/Screenshot%202026-12-13%20090819.png) | ![Now Playing with Live Signal](Screenshots/Screenshot%202026-12-13%20091001.png) |

| Now Playing with synchronized lyrics | Synchronized lyrics with red album artwork |
| --- | --- |
| ![Now Playing with synchronized lyrics](Screenshots/Screenshot%202026-12-13%20091029.png) | ![Synchronized lyrics with red album artwork](Screenshots/Screenshot%202026-12-13%20091050.png) |

| Synchronized lyrics with purple album artwork | Now Playing and the Windows taskbar widget |
| --- | --- |
| ![Synchronized lyrics with purple album artwork](Screenshots/Screenshot%202026-12-13%20091131.png) | ![Now Playing and the Windows taskbar widget](Screenshots/Screenshot%202026-12-13%20093715.png) |

## Installation & System Requirements

- **GitHub Releases.** Download `MP4A-Setup-x64.exe` and verify it using the published `SHA256SUMS.txt`. The installer is unsigned. v1.0.12 bundles the reviewed shared LGPL FFmpeg 8.0.3 build; installed upgrade, hardware playback, and long-duration tests have not been completed for this exact installer. [Get the installer](https://github.com/Pragadeesh043/MP4A/releases/latest)

Windows 11 x64 is the target platform. The installer and Store package bundle FFmpeg, FFprobe, .NET, and the Windows App SDK runtime. The interface requires WebView2 Evergreen. If prompted, install the runtime and choose **Reload Glassroom**. [Download WebView2](https://developer.microsoft.com/microsoft-edge/webview2/#download-section)

Open **Settings** and choose **Add folder** or **Add files** to start building your library.

For SACD ISO import, place the optional `sacd_extract.exe` in the installed `Tools/SACD` folder or on `PATH`. [Download the SACD helper](https://github.com/EuFlo/sacd-ripper/releases/tag/0.3.9.3b)

## Documentation & License

- [Build and contribute](docs/development.md)
- [Audio modes and DSP](docs/audio.md) · [Verification notes](docs/audio.md#verification)
- [Release checklist](docs/release.md) · [Changelog](CHANGELOG.md)
- [Third-party notices](THIRD-PARTY-NOTICES.md) and [FFmpeg source archive](https://github.com/Pragadeesh043/MP4A/releases/download/v1.0.10/MP4A-FFmpeg-8.0.3-win64-source.tar.gz)

MP4A is available under the [MIT License](LICENSE). Third-party components retain their own licenses.
