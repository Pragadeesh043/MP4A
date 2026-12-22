# MP4A development build hardware validation

The x64 development build is in `artifacts/Hardware-Dev`. Launch `MP4A.exe` from that folder with its companion files. This build uses the current 1.0.9 version metadata. The desktop and regression harness built with zero warnings and errors. Raw test rows with music anonymized are in `artifacts/Hardware-Evidence`.

## Changes verified

- WASAPI PCM play and pause requests now reach the render thread without holding the request lock during native driver calls. Requests coalesce to the latest intent. The decoder also allows a terminated FFmpeg child a bounded interval to exit before closing its handle.
- Playback tracks startup empty-buffer observations separately inside the existing total. Source underruns and missing frames remain available. A raw WASAPI test on Realtek reproduced an initial zero-padding observation before refill using a silent source and no MP4A pipeline.
- The Cavern packet parser reuses a bounded character buffer and formats its packet marker without allocating a new string. Four Atmos tracks at four start/seek offsets produced identical stereo PCM hashes in all 16 before/after comparisons. Total measured managed allocation fell from 411,643,624 to 294,483,720 bytes, about 28%. Timing varied and some excerpts rendered slower than real time. The packet transport and timestamp interpretation are unchanged.

## Windows endpoint matrix

Each exclusive route tested all six rates (44.1, 48, 88.2, 96, 176.4 and 192 kHz) at 16, 24 and 32 valid bits. Shared used a 48 kHz fixture. The harness verified negotiated format, advancing position, pause stability, resume, output meter channel count and observed source underruns using synthetic silence. Each case disposed its endpoint.

| Endpoint | Shared | Exclusive direct PCM | Exclusive DSP | Total |
| --- | --- | --- | --- | --- |
| USB-C headset | Stereo and binaural passed | 18 passed | 18 passed | 38 passed |
| Realtek speakers | Stereo and binaural passed | 12 passed, 6 unsupported | 12 passed, 6 unsupported | 26 passed, 12 unsupported |
| Hi-Fi Cable input | Stereo, binaural and 7.1 passed | 12 passed, 6 unsupported | 12 passed, 6 unsupported | 27 passed, 12 unsupported |
| **Total** | **7 passed** | **42 passed, 12 unsupported** | **42 passed, 12 unsupported** | **91 passed, 24 unsupported** |

The 24 unsupported rows are 32-valid-bit requests on Realtek and Hi-Fi Cable. The engine rejected them with `The device cannot accept 2 channels at [rate] Hz with 32-bit precision in exclusive mode.` All their 16- and 24-bit requests passed in the uncontended run. Use 24-bit for these endpoints if desired. Shared mixer width, exclusive container width and valid PCM precision are recorded separately in the CSVs. The 26 Realtek empty-buffer observations in that run were all during startup. The USB-C and Cable runs recorded zero. All 91 passing rows recorded zero source underruns.

A later Realtek run hit Windows error `0x8889000A` on 22 previously supported requests. Windows reported the endpoint in use. MP4A already maps that code to `Another app is using this output. Close its audio stream or choose a different output.` The contention run is preserved separately. No other audio application's stream was stopped for the test.

Synthetic routing checks covered front, center, LFE, rear and side slots, including both 5.1 layouts in the 7.1 route. The installed Equalizer APO XT benchmark separately processed all 192,000 input frames of the synthetic 8-channel fixture with the existing configuration that includes HeSuVi. That is an offline check. Live output after Equalizer APO and acoustic channel perception remain unverified.

## USB library and playback

- The pendrive contained 1,010 audio files during the test. MP4A indexed exactly 1,010 tracks across 585 albums using one indexing FFprobe worker. This covered 572 FLAC, 424 WAV, 8 MP3, 4 E-AC-3 in M4A, 1 ALAC and 1 AAC. All 424 WAV files appeared. The catalog sample had no replacement characters in titles.
- The isolated cold scan on the preceding audit build made the first track available in 4.3 seconds and began playback in 4.9 seconds. Scan completion took 6 minutes 17 seconds. Muted playback advanced through a track transition. All 445 playback polls showed zero source underruns and empty-device-buffer events. The last visible Browse window showed 14 of 15 covers. The remaining tile's source artwork was inconclusive.
- The final build opened the same catalog from an isolated copy of the database in 4.7 seconds. Muted USB playback ran for 65.6 seconds across 81 polls with zero underruns and empty device buffers. The Browse check used a fresh artwork cache. Up to nine covers appeared in a visible window during the run, and newly scrolled rows still showed placeholders at the last poll. This confirms progressive loading but leaves cold-cache scrolling latency open.
- The preceding build sustained at least 14 minutes 46 seconds of captured USB playback with three transitions and zero source underruns, empty-device-buffer events or missing frames. The 60-minute log did not finish in the prior session.
- On the final build, all 16 live Cavern start/seek excerpts played on the USB-C endpoint with advancing position and valid telemetry. No source underruns or empty-device-buffer events were observed in those short excerpts.
- Bundled FFmpeg and FFprobe identified as 8.0 essentials. The dev executable opened a synthetic WAV by file argument and advanced past one second. The regression harness also checked WAV/FLAC PCM, gain at a track boundary, 5.1 headroom, pause/resume, metadata limits and non-object E-AC-3 fallback. Bundled FFmpeg decoded synthetic DSF and DFF to PCM offline.
- The pendrive was accessed read-only. The before/after inventory digest of file paths, sizes and UTC modification times matched. That check did not read and hash every file's contents. All generated audio, reports and application state were written to the workspace or temporary test profiles.

## Still open

- No confirmed DoP or native ASIO DSD DAC. The two ASIO registrations belong to the Hi-Fi Cable/Equalizer APO XT configuration. No DSD carrier was sent to a PCM-only output.
- Electrical bit-identity, live post-APO loopback, reference Atmos object timing/height, physical device or pendrive hot-unplug, and an uninterrupted hour on the final build remain unverified.
- The matrix covers PCM rates and route negotiation with synthetic fixtures, selected actual tracks, and a full metadata scan. It does not claim to play each of the 1,010 tracks in every mode. The Store MSIX and Store certification were outside this development build check.
