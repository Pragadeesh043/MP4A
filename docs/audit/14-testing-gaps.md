# Test coverage and acceptance

Root AGENTS.md testing guidance and src/MP4A.Web/package.json:6–10 identify build checks and manual smoke testing. No production solution test suite identified. Historical .verify USB measurements and artifacts/MP4A-v1.0.9-Store/Validation.md:12–42 give limited integration evidence. No new tests introduced.

| Layer | Proposed cases and acceptance |
|---|---|
| Unit | Ring full/empty and wrap, arbitrary byte reads, cancellation during transitions. Compare frame sequence and guard regions. |
| Decoder | Known FLAC and WAV PCM vectors at 16/24/32 bits, float WAV, missing/invalid tags, truncated payloads, corrupt blocks and RF64/BW64 beyond 4 GiB. Compare counts, normalized valid bits, exact seek landmarks and EOF. |
| DSP | Impulse and swept sine per channel, correlated multichannel peaks, extreme filters, near silence, gain-changing gapless cuts. Check finite samples, response, peaks and monotonic sample positions. |
| Spatial | Known JOC object motion and reference bed, seeks around metadata updates, stereo fallback, missing packets, latency alignment. Compare directions and timing against independent reference renders. |
| Integration | Fresh Windows profile, installed cold and warm Explorer activation, missing tools, reset during scan, source reconnect, rapid device changes. Verify state, queue and process cleanup. |
| Stress | 24-hour mixed playlist with USB imports and device churn. Track working-set slope, pinned bytes, handles, underruns, driver drain and callback deadlines. |
| Native boundaries | Instrument rebuildable native components with supported ASan toolchains. Use UBSan/TSan on compatible portable harnesses. Managed concurrency needs .NET traces and controlled scheduling. |

All proposed cases are **Not verified** unless independently documented. Use isolated test profiles, dispose test endpoints and redact media identifiers. R12 prioritizes repeatable release gates.
