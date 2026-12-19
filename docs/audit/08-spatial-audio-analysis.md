# Spatial capability matrix

| Capability | Evidence and limits |
|---|---|
| E-AC-3 JOC objects | Conditional Cavern build, binaural selected, Cavern enabled, 48 kHz E-AC-3, no CUE. Audio/Decoding/CavernSource.cs:16–50,89–118 and Audio/Playback/Playback.cs:100–150. HasObjects gates attachment. Codec alone is insufficient. |
| Motion and beds | EnhancedAC3Decoder → EnhancedAC3Renderer → Listener.AttachSources(renderer.Objects). Object coordinates, gain, movement, interpolation, bed reconstruction and object IDs are delegated. Correctness against reference trajectories **Not verified**. |
| Channel surround | Playback.Mix:607–637 maps speaker names into eight channels or weighted stereo. This carries channel samples. |
| Stereo and surround headphones | Audio/Dsp/Spatial.cs:40–90,167–213 creates Steam Audio HRTF responses and applies filters by speaker. Ordinary stereo follows that binaural path when selected. No authored height information inferred. |
| Other formats | No production Windows Spatial Sound object API, authorable scene interface, ADM/BWF object mapping, TrueHD Atmos renderer or Dolby SDK integration identified. Dolby certification **Not verified**. |

LiveSource uses FFprobe compact packet dumps, first PTS for seek compensation, 64-frame updates in batches up to 32, listener virtualization and two float samples per frame promoted to doubles. HeadphoneGain 0.49881558 is approximately −6.04 dB relative to unity at that setting. Subsequent packet timestamps are discarded by the callback (CavernSource.cs:69–73,89–116,174–201). Continuous timeline is assumed. Seek preroll retries up to eight seconds. No objects or packets can fall back to the channel path. Exceptions rethrow. Stereo source meters after rendering are expected. Renderer cleanup and packet cost are covered by R5 and R7.

THIRD-PARTY-NOTICES.md:8–11 records Cavern permission. Functional verification requires known JOC material, a matched non-JOC bed, timestamp discontinuities, isolated moving sources and comparisons after seeking. Verify both object detection and rendered left/right trajectories.
