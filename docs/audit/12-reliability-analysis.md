# Failure paths

| Event | Observed handling in source | Remaining check |
|---|---|---|
| Missing tools or unsupported stream | Library/Library.cs:105–132,166–174 reports missing tools, FFmpegFailure or empty stream. UI/MainWindow.xaml.cs:156–177 presents errors. | Missing decoder and malformed tags with following playable track |
| Source disappears | UI/MusicSources.cs:151,198–223,369–414 cancels scans and checks mount. MainWindow.xaml.cs:426–445 checks current file on stop. | Reconnect with changed drive letter, position and queue |
| Device failure | Audio/Playback/PcmWasapiOut.cs:187–188,240–255 handles stalled drain and worker errors. UI/OutputSettings.cs:66 refreshes devices. | Driver stall outside drain, rapid output changes R2 |
| Decoder interruption | Audio/Playback/Playback.cs:271–280,408–450 reports failures, raw underflow stops, processed underflow emits zero fill. | Silent gap duration and recovery counters R8 |
| Spatial mismatch | Playback.cs:98–135 rejects invalid layouts or reports conditional Cavern fallback. | Missing objects versus parser exception R5, R7 |
| Shutdown | MainWindow.xaml.cs:96–109 closes controls and cancels work. App.xaml.cs:28–69 logs unhandled exceptions and catches window construction failures. | Child process exit, late dispatch and driver callbacks R2 |
| Memory pressure | AudioSource.cs:248–277 checks byte budget before allocation. | Allocation failure recovery and cleanup **Not verified** R10 |

Infrastructure/Diagnostics.cs:10–53 stores per-profile logs, rotates around 1 MiB and tolerates some log-write failures. A catch-and-log handler does not guarantee recovery. Historical installed WAV acceptance and rejection are recorded in artifacts/MP4A-v1.0.9-Store/Validation.md:42. No recent crash count inferred from source.
