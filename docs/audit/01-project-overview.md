# Project overview

Read-only review of the Windows working tree reporting 1.0.9 (MP4A.Desktop.csproj:6–17). Source paths in these reports are relative to src/MP4A.Desktop unless rooted at the repository. Evidence refers to this checkout, including local files, without assuming HEAD matches a release. Each risk ID links by ID to the evidence and validation table in [the roadmap](17-prioritized-roadmap.md). Severity reflects exposure, not measured incident frequency.

| Area | Implementation and entry |
|---|---|
| Desktop | MP4A.slnx → C# .NET 10 WinUI, App.xaml.cs:31–72, UI/MainWindow.xaml.cs:80–138 |
| Interface | src/MP4A.Web/src/main.tsx:1–8 mounts React. App.tsx:253 dispatches track selection. TypeScript, CSS, Vite, npm. demo.ts:170 is simulated playback. |
| Library | Library/Library.cs:150–185 probes local files. Library/LibraryCatalog.cs:135,318–361 builds searchable rows and ordering. Windows SQLite provider via MP4A.Desktop.csproj:44–45. |
| Audio | Audio/Playback/Playback.cs:90–150 selects decoding, processing and outputs. Audio/Analysis/FileAnalysis.cs:98–105 runs separate file analysis. |
| Distribution | Root build.ps1:14–90, build-app.ps1, packaging/MP4A.nsi, build-store.ps1:17–126, packaging/AppxManifest.xml:1–56. |
| Example | examples/native-host/native/CMakeLists.txt:1–15,38 builds a separate C++20 WebView2 demo. |

The source inventory below excludes installed dependencies, binary assets, generated build trees, private media and test profiles. No builds or new tests were run. Historical observations are explicitly identified. No fresh dependency advisory scan or hardware characterization was performed.


## Source inventory

| Source | Lines |
|---|---:|
| [src/MP4A.Desktop/App.xaml](../../src/MP4A.Desktop/App.xaml) | 12 |
| [src/MP4A.Desktop/App.xaml.cs](../../src/MP4A.Desktop/App.xaml.cs) | 106 |
| [src/MP4A.Desktop/Audio/Analysis/FileAnalysis.cs](../../src/MP4A.Desktop/Audio/Analysis/FileAnalysis.cs) | 214 |
| [src/MP4A.Desktop/Audio/Analysis/LiveAnalysis.cs](../../src/MP4A.Desktop/Audio/Analysis/LiveAnalysis.cs) | 210 |
| [src/MP4A.Desktop/Audio/Decoding/CavernSource.cs](../../src/MP4A.Desktop/Audio/Decoding/CavernSource.cs) | 222 |
| [src/MP4A.Desktop/Audio/Decoding/DsdReader.cs](../../src/MP4A.Desktop/Audio/Decoding/DsdReader.cs) | 136 |
| [src/MP4A.Desktop/Audio/Decoding/FFmpegFailure.cs](../../src/MP4A.Desktop/Audio/Decoding/FFmpegFailure.cs) | 29 |
| [src/MP4A.Desktop/Audio/Decoding/MinimumPhaseSource.cs](../../src/MP4A.Desktop/Audio/Decoding/MinimumPhaseSource.cs) | 108 |
| [src/MP4A.Desktop/Audio/Decoding/PcmDecoder.cs](../../src/MP4A.Desktop/Audio/Decoding/PcmDecoder.cs) | 65 |
| [src/MP4A.Desktop/Audio/Dsp/Convolution.cs](../../src/MP4A.Desktop/Audio/Dsp/Convolution.cs) | 138 |
| [src/MP4A.Desktop/Audio/Dsp/Dsp.cs](../../src/MP4A.Desktop/Audio/Dsp/Dsp.cs) | 267 |
| [src/MP4A.Desktop/Audio/Dsp/GraphicEqPreset.cs](../../src/MP4A.Desktop/Audio/Dsp/GraphicEqPreset.cs) | 29 |
| [src/MP4A.Desktop/Audio/Dsp/Spatial.cs](../../src/MP4A.Desktop/Audio/Dsp/Spatial.cs) | 218 |
| [src/MP4A.Desktop/Audio/Playback/AsioDsdOut.cs](../../src/MP4A.Desktop/Audio/Playback/AsioDsdOut.cs) | 156 |
| [src/MP4A.Desktop/Audio/Playback/AudioBuffer.cs](../../src/MP4A.Desktop/Audio/Playback/AudioBuffer.cs) | 36 |
| [src/MP4A.Desktop/Audio/Playback/AudioSource.cs](../../src/MP4A.Desktop/Audio/Playback/AudioSource.cs) | 308 |
| [src/MP4A.Desktop/Audio/Playback/HardwareOutput.cs](../../src/MP4A.Desktop/Audio/Playback/HardwareOutput.cs) | 32 |
| [src/MP4A.Desktop/Audio/Playback/OutputFormat.cs](../../src/MP4A.Desktop/Audio/Playback/OutputFormat.cs) | 73 |
| [src/MP4A.Desktop/Audio/Playback/PcmWasapiOut.cs](../../src/MP4A.Desktop/Audio/Playback/PcmWasapiOut.cs) | 299 |
| [src/MP4A.Desktop/Audio/Playback/Playback.cs](../../src/MP4A.Desktop/Audio/Playback/Playback.cs) | 710 |
| [src/MP4A.Desktop/Audio/Playback/SignalPathReport.cs](../../src/MP4A.Desktop/Audio/Playback/SignalPathReport.cs) | 148 |
| [src/MP4A.Desktop/Infrastructure/Diagnostics.cs](../../src/MP4A.Desktop/Infrastructure/Diagnostics.cs) | 63 |
| [src/MP4A.Desktop/Library/ArtworkCache.cs](../../src/MP4A.Desktop/Library/ArtworkCache.cs) | 323 |
| [src/MP4A.Desktop/Library/AutoEq.cs](../../src/MP4A.Desktop/Library/AutoEq.cs) | 37 |
| [src/MP4A.Desktop/Library/CoverStore.cs](../../src/MP4A.Desktop/Library/CoverStore.cs) | 142 |
| [src/MP4A.Desktop/Library/CueSheet.cs](../../src/MP4A.Desktop/Library/CueSheet.cs) | 91 |
| [src/MP4A.Desktop/Library/Library.cs](../../src/MP4A.Desktop/Library/Library.cs) | 429 |
| [src/MP4A.Desktop/Library/LibraryCatalog.cs](../../src/MP4A.Desktop/Library/LibraryCatalog.cs) | 526 |
| [src/MP4A.Desktop/Library/MusicSource.cs](../../src/MP4A.Desktop/Library/MusicSource.cs) | 96 |
| [src/MP4A.Desktop/Library/PlaylistFiles.cs](../../src/MP4A.Desktop/Library/PlaylistFiles.cs) | 40 |
| [src/MP4A.Desktop/Library/SacdImage.cs](../../src/MP4A.Desktop/Library/SacdImage.cs) | 82 |
| [src/MP4A.Desktop/Library/TrackMetadata.cs](../../src/MP4A.Desktop/Library/TrackMetadata.cs) | 7 |
| [src/MP4A.Desktop/Library/TrackSequence.cs](../../src/MP4A.Desktop/Library/TrackSequence.cs) | 30 |
| [src/MP4A.Desktop/UI/Artwork.cs](../../src/MP4A.Desktop/UI/Artwork.cs) | 312 |
| [src/MP4A.Desktop/UI/Glassroom.cs](../../src/MP4A.Desktop/UI/Glassroom.cs) | 436 |
| [src/MP4A.Desktop/UI/GlassroomLibrary.cs](../../src/MP4A.Desktop/UI/GlassroomLibrary.cs) | 332 |
| [src/MP4A.Desktop/UI/ImportResults.cs](../../src/MP4A.Desktop/UI/ImportResults.cs) | 70 |
| [src/MP4A.Desktop/UI/Inspector.cs](../../src/MP4A.Desktop/UI/Inspector.cs) | 102 |
| [src/MP4A.Desktop/UI/LibraryMetadata.cs](../../src/MP4A.Desktop/UI/LibraryMetadata.cs) | 117 |
| [src/MP4A.Desktop/UI/LibraryReset.cs](../../src/MP4A.Desktop/UI/LibraryReset.cs) | 83 |
| [src/MP4A.Desktop/UI/LibraryView.cs](../../src/MP4A.Desktop/UI/LibraryView.cs) | 182 |
| [src/MP4A.Desktop/UI/MainWindow.xaml](../../src/MP4A.Desktop/UI/MainWindow.xaml) | 58 |
| [src/MP4A.Desktop/UI/MainWindow.xaml.cs](../../src/MP4A.Desktop/UI/MainWindow.xaml.cs) | 542 |
| [src/MP4A.Desktop/UI/MusicSources.cs](../../src/MP4A.Desktop/UI/MusicSources.cs) | 417 |
| [src/MP4A.Desktop/UI/OutputSettings.cs](../../src/MP4A.Desktop/UI/OutputSettings.cs) | 181 |
| [src/MP4A.Desktop/UI/PlaybackHealth.cs](../../src/MP4A.Desktop/UI/PlaybackHealth.cs) | 41 |
| [src/MP4A.Desktop/UI/PlaybackOrder.cs](../../src/MP4A.Desktop/UI/PlaybackOrder.cs) | 195 |
| [src/MP4A.Desktop/UI/PresentationVisibility.cs](../../src/MP4A.Desktop/UI/PresentationVisibility.cs) | 67 |
| [src/MP4A.Desktop/UI/SignalInspector.cs](../../src/MP4A.Desktop/UI/SignalInspector.cs) | 103 |
| [src/MP4A.Desktop/UI/SystemMediaControls.cs](../../src/MP4A.Desktop/UI/SystemMediaControls.cs) | 214 |
| [src/MP4A.Desktop/UI/TaskbarWidget.cs](../../src/MP4A.Desktop/UI/TaskbarWidget.cs) | 352 |
| [src/MP4A.Desktop/UI/UserPlaylists.cs](../../src/MP4A.Desktop/UI/UserPlaylists.cs) | 147 |
| [src/MP4A.Desktop/UI/WindowCaption.cs](../../src/MP4A.Desktop/UI/WindowCaption.cs) | 85 |
| [src/MP4A.Web/src/Ambient.tsx](../../src/MP4A.Web/src/Ambient.tsx) | 89 |
| [src/MP4A.Web/src/App.tsx](../../src/MP4A.Web/src/App.tsx) | 312 |
| [src/MP4A.Web/src/Artwork.tsx](../../src/MP4A.Web/src/Artwork.tsx) | 59 |
| [src/MP4A.Web/src/artworkResource.ts](../../src/MP4A.Web/src/artworkResource.ts) | 125 |
| [src/MP4A.Web/src/bridge.ts](../../src/MP4A.Web/src/bridge.ts) | 190 |
| [src/MP4A.Web/src/demo.ts](../../src/MP4A.Web/src/demo.ts) | 225 |
| [src/MP4A.Web/src/desktop.ts](../../src/MP4A.Web/src/desktop.ts) | 69 |
| [src/MP4A.Web/src/DiscoverCoverFlow.tsx](../../src/MP4A.Web/src/DiscoverCoverFlow.tsx) | 162 |
| [src/MP4A.Web/src/DspTools.tsx](../../src/MP4A.Web/src/DspTools.tsx) | 169 |
| [src/MP4A.Web/src/FileTools.tsx](../../src/MP4A.Web/src/FileTools.tsx) | 148 |
| [src/MP4A.Web/src/keyboardShortcuts.ts](../../src/MP4A.Web/src/keyboardShortcuts.ts) | 50 |
| [src/MP4A.Web/src/Library.tsx](../../src/MP4A.Web/src/Library.tsx) | 360 |
| [src/MP4A.Web/src/LibraryTools.tsx](../../src/MP4A.Web/src/LibraryTools.tsx) | 75 |
| [src/MP4A.Web/src/LiveTelemetry.tsx](../../src/MP4A.Web/src/LiveTelemetry.tsx) | 112 |
| [src/MP4A.Web/src/main.tsx](../../src/MP4A.Web/src/main.tsx) | 11 |
| [src/MP4A.Web/src/NowPlaying.tsx](../../src/MP4A.Web/src/NowPlaying.tsx) | 481 |
| [src/MP4A.Web/src/OutputSettings.tsx](../../src/MP4A.Web/src/OutputSettings.tsx) | 110 |
| [src/MP4A.Web/src/player.ts](../../src/MP4A.Web/src/player.ts) | 193 |
| [src/MP4A.Web/src/PlaylistTools.tsx](../../src/MP4A.Web/src/PlaylistTools.tsx) | 101 |
| [src/MP4A.Web/src/Plot.tsx](../../src/MP4A.Web/src/Plot.tsx) | 64 |
| [src/MP4A.Web/src/Settings.tsx](../../src/MP4A.Web/src/Settings.tsx) | 150 |
| [src/MP4A.Web/src/SignalTools.tsx](../../src/MP4A.Web/src/SignalTools.tsx) | 137 |
| [src/MP4A.Web/src/smoothWheel.ts](../../src/MP4A.Web/src/smoothWheel.ts) | 69 |
| [src/MP4A.Web/src/style.css](../../src/MP4A.Web/src/style.css) | 512 |
| [src/MP4A.Web/src/ToolDialog.tsx](../../src/MP4A.Web/src/ToolDialog.tsx) | 32 |
| [examples/native-host/native/DemoEngine.cpp](../../examples/native-host/native/DemoEngine.cpp) | 183 |
| [examples/native-host/native/Engine.hpp](../../examples/native-host/native/Engine.hpp) | 79 |
| [examples/native-host/native/Main.cpp](../../examples/native-host/native/Main.cpp) | 403 |
| [examples/native-host/native/Protocol.cpp](../../examples/native-host/native/Protocol.cpp) | 75 |
| [examples/native-host/native/Protocol.hpp](../../examples/native-host/native/Protocol.hpp) | 17 |
| [examples/native-host/native/Worker.cpp](../../examples/native-host/native/Worker.cpp) | 69 |
| [examples/native-host/native/Worker.hpp](../../examples/native-host/native/Worker.hpp) | 31 |
