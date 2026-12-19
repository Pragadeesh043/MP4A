# MP4A v1.0.9 engineering audit

**Assessment** — The implemented Windows player has a coherent streaming pipeline and limited successful installed playback evidence. Production confidence is strongest for ordinary PCM playback on the previously tested machine. Strict sample identity, bounded worst-case latency and broad device qualification remain **Not verified**. No confirmed P0 incident emerged. The five P1 items are R1–R4 and R12.

The C# WinUI host owns a React/WebView2 interface, SQLite catalog, external FFmpeg processes and a buffered producer feeding PCM WASAPI, DoP or native ASIO DSD. The C++ host is a separate example. Prior records show installed Explorer playback of 48 kHz stereo WAV, a rejected unsupported mono exclusive format and unpacked artwork recovery (artifacts/MP4A-v1.0.9-Store/Validation.md:12–13,42). No fresh runtime tests were performed.

Direct PCM changes startup samples. Gapless blocks can use the next track’s gain too soon. Driver waits may block the UI. Unbounded diagnostic and metadata capture can exhaust memory. Producer pressure includes Cavern packet parsing, analysis allocations and large FIRs. Device deadlines depend on actual padding and callback size. Historical USB results do not justify increasing scanner concurrency.

Cavern-enabled builds can attach decoded E-AC-3 objects to a headphone listener. Steam Audio processes speaker feeds. Dolby certification, object accuracy, ADM ingestion, RF64/BW64 correctness, DSD hardware lock and long-running stability are **Not verified**.

## Ten recommended priorities

1. **R12** — Add isolated golden PCM and installed activation gates, then expand report 14.
2. **R1** — Offer explicit strict bypass for direct PCM, retain intentional fades elsewhere and disclose their scope.
3. **R2** — Await open/play and serialize shutdown off dispatcher with cancellation and timeout diagnostics. Retain resources until workers exit.
4. **R3** — Stream bounded metadata, retain a diagnostic tail, limit text lines and cancel/reap stalled children.
5. **R4** — Carry gain offsets with transitions and apply per segment before final block effects.
6. **R7** — Transfer ownership immediately or dispose rejected candidates explicitly.
7. **R5** — Trace parser and lock time. Validate packet continuity, then evaluate a bounded binary packet adapter preserving PTS.
8. **R8** — Preallocate completion state, validate driver output contract and route managed errors through a bounded notification. Track lost frames.
9. **R14** — Expose overload and provide optional matrix headroom for processed output.
10. **R6** — Skip raw meter work when disabled, retain block accounting. Profile before pooling published arrays.

## Reports

- [Project overview](01-project-overview.md)
- [Existing architecture](02-existing-architecture.md)
- [Playback pipeline](03-audio-pipeline.md)
- [Real-time safety](04-realtime-safety.md)
- [FLAC and WAV](05-decoder-analysis.md)
- [Memory and ownership](06-memory-analysis.md)
- [Thread ownership and synchronization](07-concurrency-analysis.md)
- [Spatial capability matrix](08-spatial-audio-analysis.md)
- [Output negotiation and latency](09-audio-output-analysis.md)
- [Performance evidence and profiling](10-performance-analysis.md)
- [Fidelity and DSP](11-audio-quality.md)
- [Failure paths](12-reliability-analysis.md)
- [Build and dependencies](13-build-dependencies.md)
- [Test coverage and acceptance](14-testing-gaps.md)
- [Defensive input handling](15-security-analysis.md)
- [Incremental architecture](16-proposed-architecture.md)
- [Prioritized engineering roadmap](17-prioritized-roadmap.md)

Severity, source evidence, impacts, fixes and validation are consolidated in report 17. Findings describe the inspected working tree. Implementation awaits approval.
