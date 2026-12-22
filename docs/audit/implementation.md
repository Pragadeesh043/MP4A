# Development build after the engineering audit

The numbered reports are a snapshot from before these changes. This update covers the working tree, including local changes that were already present. It is separate from the Store and GitHub releases.

## Playback

- **R1** — Strict direct PCM is opt-in per endpoint in Exclusive direct PCM. It skips the startup and pause envelopes and drains pending audio on pause. Abrupt changes may click. Hardware volume and processing outside MP4A remain outside this guarantee.
- **R4** — The gain smoother now receives each track’s target at its decoded frame boundary. The EQ, convolution and limiter continue across the same block. The test compares a boundary at frame 257 against unchanged samples before it.
- **R14** — The Stereo downmix option for multichannel headroom uses the larger of the two output weight sums to bound coherent input peaks. The existing attenuation remains the default. Later DSP boosts can still clip. Inspect output overs in Signal Inspector.
- **R2** — PCM startup and cleanup run off the dispatcher. A new open waits for the preceding close. A ten-second timeout stops waiting without freeing an in-use driver. ASIO and DoP still use their existing driver lifecycle. Native driver stalls, contention during pause and device removal require more testing.
- **R6, R8** — Direct PCM skips analysis conversion when meters are off. Playback health counts unfilled frames. ASIO validates channel pointers and packet alignment and schedules one completion for managed failures. Real driver behavior and allocation rates need measurement.
- **R5, R7** — Bounded packet text, timestamp anomaly counts and optional parser and lock timings via MP4A_TRACE_CAVERN=1. The transport still uses FFprobe text. It flags reversed timestamps and gaps over 33 ms without changing timing. A binary replacement requires matched JOC playback and seek comparisons. Stereo coding unsupported by Cavern falls back to the channel path.

**R7 correction** — The bundled EnhancedAC3Renderer creates its applier only for object streams. Dispose calls applier.Dispose unconditionally. The base disposal only suppresses finalization. Calling this override on a plain 5.1 candidate reproduced a NullReferenceException. MP4A retains only an object renderer for disposal and closes the packet process for both paths. Reassess this workaround if updating Cavern.

## Input and memory

- **R3, R9** — Metadata has a 4,194,304-character limit, diagnostic tails retain 32,768 characters and metadata probes have a 45-second deadline. PCM pipe reads have a stall watchdog. Successful decoder exits with error output produce a diagnostic. Incomplete frames are rejected. This cannot detect every truncated source that FFmpeg converts to whole frames.
- **R10** — Unknown durations stream directly. Preload reserves chunks against the user limit and a shared 1 GiB cap before allocation. Underestimated duration can still cause a second decode. Peak resident memory and simultaneous sessions need profiling.
- **R13** — M3U and CUE input is limited to 8 MiB and 32,768 characters per line. Explicit UNC entries in a playlist require a choice before connecting. Mapped drives and CUE references are outside that prompt. Cancellation stops waiting for a path check but cannot interrupt a synchronous Windows filesystem call already in progress.

## Reproduction

Run from the project root in PowerShell 7 with the project prerequisites and local Cavern and FFmpeg inputs.

~~~powershell
$env:MP4ADevBuild = 'true'
$env:CavernDirectory = (Resolve-Path .tools/cavern).Path
./build.ps1 -OutputDirectory artifacts/Audit-Dev
./tests/Test-Playback.ps1 -Device -Activation
./packaging/Write-BuildEvidence.ps1 -Payload artifacts/Audit-Dev -ReportDirectory artifacts/Audit-Local
~~~

**R11** — Release FFmpeg checks now record versions, hashes and decoders. The separate evidence script captures selected binaries and tool versions. Online advisory verification remains incomplete. Automatic approval review blocked sending dependency metadata to public registries. Use a fresh shell without MP4ADevBuild for release packaging.

**Results** — The development desktop build compiled with zero warnings and errors. The final run passed 24 assertions including repeated fallback and device cycles. WAV and FLAC decoder bytes matched the synthetic fixture. A deliberate mismatch failed the comparison as expected. Two shared WASAPI cycles paused and resumed with no source underruns observed. The isolated desktop process opened a silent WAV and progressed beyond one second. These results do not establish acoustic quality or hardware bit identity.

**R12** — The console suite generates temporary fixtures. Omit both switches for offline decoder and DSP checks. The device option plays silence through the default shared endpoint. Activation opens a development window with a separate profile and verifies playback advancement. The mismatch option intentionally alters one reference byte and must fail. A signed installed MSIX, Explorer file association, exclusive endpoint capture, native ASIO DSD, DoP, known JOC object trajectories and prolonged stress tests remain separate release checks.
