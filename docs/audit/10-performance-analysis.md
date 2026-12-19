# Performance evidence and profiling

Historical workspace fixtures in .verify/usb-worker-test/*.json:1 report the following. Each used 959 reported tracks and 46 failures. They predate the final WAV fix. The first field alone does not establish time to first newly playable track.

| File | Full seconds | Slow polls | Reported stalls |
|---|---:|---:|---:|
| one-a.json | 131.218 | 0 | 0 |
| one-b.json | 89.476 | 9 | 0 |
| two-a.json | 98.740 | 0 | 0 |
| two-b.json | 98.456 | 0 | 0 |

Both reported source/device maxima were zero throughout. Small samples and cache variance prevent attributing a consistent improvement to worker count. Retain the existing sequential scanner (UI/MusicSources.cs:300–367). Current 1,500-file throughput **Not verified**.

1. On a fixed USB image with 1,500 mixed files, isolate MP4A_DATA_DIRECTORY. Alternate cold and warm trials, at least five per condition. Record scan start, first newly playable batch, last commit, covers visible and unchanged reconnect.
2. Capture Windows Performance Recorder CPU sampling, context switches, disk/file I/O and audio glitches. In WPA isolate MP4A PCM output, Soundroom audio worker, FFmpeg, FFprobe and WebView2. Correlate empty padding and underruns with scheduling, process launches, reads and GC.
3. Use an available .NET allocation profiler for pinned objects, strings, waveform arrays and FFT storage. Compare Live Signal on/off, short/maximum impulses, Cavern, direct PCM and concurrent scan. Report p50/p95/p99/max block duration, peak private bytes and dropped frames.
4. Investigate R5, R6 and R10 in that order only when traces identify cost. Keep the same device and sample rates. Measure elapsed and CPU time separately.
