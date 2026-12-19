# Prioritized engineering roadmap

No confirmed P0 crash, memory corruption or severe dropout in this review. P1 denotes high exposure or a core correctness issue, P2 a scoped improvement and P3 a lower urgency item. These estimates exclude hardware acquisition. Runtime consequences described as possible remain **Not verified**.

1. Baseline and protection — R12, R11, R3. Establish fixtures, provenance and bounded input.
2. Fidelity and responsiveness — R1, R4, R2. Change one behavior per release candidate.
3. Spatial and endpoint resilience — R7, R5, R8, R14. Require comparison on supported devices.
4. Efficiency and diagnostics — R6, R9, R10, R13. Compare with baseline before rollout.

## R1 · P1 · Direct fidelity

Startup applies a 6 ms envelope even to exclusive direct PCM. This changes initial samples and invalidates whole-stream identity. Evidence in Audio/Playback/PcmWasapiOut.cs:129,154,227–228,259–290 Ramp.

Offer explicit strict bypass for direct PCM, retain intentional fades elsewhere and disclose their scope. Expected result — Accurate fidelity contract. Effort — 2–4 days. Dependency — Reference capture. Regression risk — Medium, clicks.

**Validation** — Compare first 288 frames at 48 kHz and pause/resume against integer vectors.

## R2 · P1 · Output lifecycle

Dispatcher can wait synchronously for driver initialization, play or thread joins. Gate spans driver calls. A stalled driver can freeze controls. Evidence in UI/MainWindow.xaml.cs:448,466,498 StartAsync/Stop and Audio/Playback/PcmWasapiOut.cs:44,90–100,144–157 and Playback.cs:707.

Await open/play and serialize shutdown off dispatcher with cancellation and timeout diagnostics. Retain resources until workers exit. Expected result — Responsive stop and device changes. Effort — 5–9 days. Dependency — Lifecycle instrumentation. Regression risk — High, teardown races.

**Validation** — Delay driver init, unplug during close and check bounded UI response and no late buffer access.

## R3 · P1 · Input budgets

Whole outputs or lines are accumulated before validation. Excessive metadata or repeated errors can exhaust memory. Evidence in Library/Library.cs:154–170 ProbeAsync, Audio/Decoding/PcmDecoder.cs:33, CavernSource.cs:126–144, Library/PlaylistFiles.cs:11, CueSheet.cs:17.

Stream bounded metadata, retain a diagnostic tail, limit text lines and cancel/reap stalled children. Expected result — Predictable memory and failure. Effort — 3–6 days. Dependency — Shared child-process policy. Regression risk — Medium, large tags.

**Validation** — Use oversized auxiliary data and noisy decoders. Confirm bounded RSS, explicit error and next-track recovery.

## R4 · P1 · Transition gain

Read can span tracks. One gain derived from the last current track is applied to the block, potentially changing the prior track early. Evidence in Audio/Playback/AudioSource.cs:140–201 Read and Playback.cs:499–532 Fill.

Carry gain offsets with transitions and apply per segment before final block effects. Expected result — Correct normalization timing. Effort — 3–5 days. Dependency — Gain vectors. Regression risk — High, DSP history.

**Validation** — Place different ReplayGain tags at frame 257 and compare envelope onset and sample continuity.

## R5 · P2 · Spatial transport

Hex text, per-packet allocation and serialized rendering add CPU pressure. Later PTS are ignored, so timeline gaps may shift objects. Evidence in Audio/Decoding/CavernSource.cs:92–104,126–151,181–186.

Trace parser and lock time. Validate packet continuity, then evaluate a bounded binary packet adapter preserving PTS. Expected result — More reliable seeking and lower producer load. Effort — 5–10 days. Dependency — JOC reference set. Regression risk — High, metadata timing.

**Validation** — Compare real-time factor, allocations, seek alignment and rendered trajectories.

## R6 · P2 · Direct analysis

Integer decoding and array copy precede the disabled-analysis return. Meter snapshots allocate when enabled. Evidence in Audio/Playback/Playback.cs:517–524,551–580 Fill.

Skip raw meter work when disabled, retain block accounting. Profile before pooling published arrays. Expected result — Lower CPU and GC load. Effort — 1–2 days. Dependency — Reference capture. Regression risk — Low, stale meters.

**Validation** — Toggle visibility and compare bytes, CPU and meter restart.

## R7 · P2 · Renderer ownership

No-object return precedes renderer field assignment. Dispose misses the rejected candidate. Resource retention depends on Cavern internals. Evidence in Audio/Decoding/CavernSource.cs:104–108,214–218 Initialize/Dispose.

Transfer ownership immediately or dispose rejected candidates explicitly. Expected result — Deterministic cleanup. Effort — 1 day. Dependency — Confirm decoder ownership. Regression risk — Low, double disposal.

**Validation** — Repeat non-JOC opens and seek retries. Track live instances and handles.

## R8 · P2 · Render deadlines

ASIO exception guard covers provider read only. Copy and completion dispatch have separate failure exposure. Empty queues stop raw or inject processed silence. Evidence in Audio/Playback/AsioDsdOut.cs:83–119 Fill and Playback.cs:445–452.

Preallocate completion state, validate driver output contract and route managed errors through a bounded notification. Track lost frames. Expected result — More diagnosable interruptions. Effort — 3–6 days. Dependency — DSD hardware. Regression risk — High, driver behavior.

**Validation** — Exercise underflow and stop races on compatible hardware, verify one completion and callback timing.

## R9 · P2 · Decode completion

Exit code determines success. Recoverable damage or incomplete final frame may yield silent truncation. Evidence in Audio/Decoding/PcmDecoder.cs:37–45 Read and Audio/Playback/Playback.cs:499–502.

Validate frame alignment and surface recoverable decode warnings separately from fatal exits. Expected result — Visible corruption diagnostics. Effort — 2–3 days. Dependency — R3. Regression risk — Medium, false warnings.

**Validation** — Compare truncated and clean PCM/FLAC streams, including final partial reads.

## R10 · P2 · Preload pressure

Duration estimate can understate size. A failed preload then starts a second decode. Pinned memory is budgeted per source. Evidence in Audio/Playback/AudioSource.cs:58–88,248–277 TryLoad.

Measure peak across concurrent sessions, cap aggregate reservations and prefer streaming for uncertain duration. Expected result — Lower startup and allocation spikes. Effort — 2–4 days. Dependency — Memory trace. Regression risk — Medium, preload behavior.

**Validation** — Test missing duration and cancellation at budget edge. Count decoder starts and retained bytes.

## R11 · P2 · Build provenance

External SDK and media library inputs vary by environment. A version label alone cannot reconstruct codec support. Evidence in build-store.ps1:17–53,126 and src/MP4A.Desktop/MP4A.Desktop.csproj:23–46.

Record tool versions, hashes, enabled decoders and dependency audit results per release. Expected result — Repeatable diagnosis. Effort — 1–3 days. Dependency — Approved release inputs. Regression risk — Low, CI setup.

**Validation** — Compare two clean builds and run codec smoke checks.

## R12 · P1 · Regression coverage

Build and ad hoc checks do not continuously detect sample, state or packaging regressions. Evidence in src/MP4A.Web/package.json:6–10 and AGENTS.md testing guidance.

Add isolated golden PCM and installed activation gates, then expand report 14. Expected result — Earlier regression detection. Effort — 4–8 days. Dependency — Reference fixtures. Regression risk — Low, fixture maintenance.

**Validation** — Require clean runs and prove a deliberate fixture mismatch fails the gate.

## R13 · P3 · Playlist paths

Absolute file references may reach remote shares and introduce unexpected I/O. Evidence in Library/PlaylistFiles.cs:31–35.

Flag remote entries on import and make resolution cancellable. Expected result — Clearer source choice. Effort — 1–2 days. Dependency — Path policy. Regression risk — Low, network users.

**Validation** — Check local relative paths, offline shares and user cancellation.

## R14 · P2 · Downmix headroom

Fixed attenuation leaves coherent multi-channel peaks above unity with protection disabled. Evidence in Audio/Playback/Playback.cs:607–637 Mix and Audio/Dsp/Dsp.cs:166–174.

Expose overload and provide optional matrix headroom for processed output. Expected result — Reduced clipping risk. Effort — 2–3 days. Dependency — Calibrated fixtures. Regression risk — Medium, level changes.

**Validation** — Sum aligned 5.1 tones and compare peak, loudness and channel weights.
