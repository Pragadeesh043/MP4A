# Incremental architecture

Keep React, WinUI, FFmpeg, the single producer ring and each existing output backend. Keep selection on the dispatcher and pass immutable requests to the session. Separate device lifetime from UI waiting. Preserve the decoded-source interface and isolate packet timing from the spatial renderer. Keep render-owned DSP history continuous across queued transitions. Release resources only after consumption has stopped.

The table identifies the current responsibility and proposed change. The matching roadmap ID supplies cause and validation. Effort is a rough single-engineer estimate, including local checks. Complexity reflects cross-component interaction.

| ID | Current owner | Change | Benefit | Complexity | Regression risk |
|---|---|---|---|---|---|
| R1 | Audio/Playback/PcmWasapiOut.cs:129,154,227–228,259–290 Ramp | Offer explicit strict bypass for direct PCM, retain intentional fades elsewhere and disclose their scope. | Accurate fidelity contract | Medium | Medium, clicks |
| R2 | UI/MainWindow.xaml.cs:448,466,498 StartAsync/Stop and Audio/Playback/PcmWasapiOut.cs:44,90–100,144–157 and Playback.cs:707 | Await open/play and serialize shutdown off dispatcher with cancellation and timeout diagnostics. Retain resources until workers exit. | Responsive stop and device changes | High | High, teardown races |
| R3 | Library/Library.cs:154–170 ProbeAsync, Audio/Decoding/PcmDecoder.cs:33, CavernSource.cs:126–144, Library/PlaylistFiles.cs:11, CueSheet.cs:17 | Stream bounded metadata, retain a diagnostic tail, limit text lines and cancel/reap stalled children. | Predictable memory and failure | Medium | Medium, large tags |
| R4 | Audio/Playback/AudioSource.cs:140–201 Read and Playback.cs:499–532 Fill | Carry gain offsets with transitions and apply per segment before final block effects. | Correct normalization timing | High | High, DSP history |
| R5 | Audio/Decoding/CavernSource.cs:92–104,126–151,181–186 | Trace parser and lock time. Validate packet continuity, then evaluate a bounded binary packet adapter preserving PTS. | More reliable seeking and lower producer load | High | High, metadata timing |
| R6 | Audio/Playback/Playback.cs:517–524,551–580 Fill | Skip raw meter work when disabled, retain block accounting. Profile before pooling published arrays. | Lower CPU and GC load | Low | Low, stale meters |
| R7 | Audio/Decoding/CavernSource.cs:104–108,214–218 Initialize/Dispose | Transfer ownership immediately or dispose rejected candidates explicitly. | Deterministic cleanup | Low | Low, double disposal |
| R8 | Audio/Playback/AsioDsdOut.cs:83–119 Fill and Playback.cs:445–452 | Preallocate completion state, validate driver output contract and route managed errors through a bounded notification. Track lost frames. | More diagnosable interruptions | High | High, driver behavior |
| R9 | Audio/Decoding/PcmDecoder.cs:37–45 Read and Audio/Playback/Playback.cs:499–502 | Validate frame alignment and surface recoverable decode warnings separately from fatal exits. | Visible corruption diagnostics | Medium | Medium, false warnings |
| R10 | Audio/Playback/AudioSource.cs:58–88,248–277 TryLoad | Measure peak across concurrent sessions, cap aggregate reservations and prefer streaming for uncertain duration. | Lower startup and allocation spikes | Medium | Medium, preload behavior |
| R11 | build-store.ps1:17–53,126 and src/MP4A.Desktop/MP4A.Desktop.csproj:23–46 | Record tool versions, hashes, enabled decoders and dependency audit results per release. | Repeatable diagnosis | Low | Low, CI setup |
| R12 | src/MP4A.Web/package.json:6–10 and AGENTS.md testing guidance | Add isolated golden PCM and installed activation gates, then expand report 14. | Earlier regression detection | Medium | Low, fixture maintenance |
| R13 | Library/PlaylistFiles.cs:31–35 | Flag remote entries on import and make resolution cancellable. | Clearer source choice | Low | Low, network users |
| R14 | Audio/Playback/Playback.cs:607–637 Mix and Audio/Dsp/Dsp.cs:166–174 | Expose overload and provide optional matrix headroom for processed output. | Reduced clipping risk | Medium | Medium, level changes |
