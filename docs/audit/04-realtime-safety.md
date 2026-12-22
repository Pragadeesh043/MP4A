# Real-time safety

Audio/Dsp/Spatial.cs:167 sets 512 frames. Audio/Playback/Playback.cs:367–405 uses 0.5 s normal and 1.5 s live Cavern startup targets, minimum 16 blocks and a 16 MiB data ceiling. Shared PCM can queue about a second. These are reserves, not callback periods.

| Rate | Producer budget per 512 frames | Normal startup blocks before cap |
|---|---:|---:|
| 44.1 kHz | 11.610 ms | 44 |
| 48 kHz | 10.667 ms | 47 |
| 96 kHz | 5.333 ms | 94 |
| 192 kHz | 2.667 ms | 188 |

At 48 kHz Cavern primes 141 blocks. PcmWasapiOut.cs:10–11,124–129,144–210 requests 100 ms and polls every 5 ms. For 48 kHz that corresponds to 4,800 requested frames and about 240 consumed per poll. Actual capacity is client.BufferSize. After reading padding P, the margin is P / rate seconds including scheduling jitter. ASIO bufferSamples / bitClock is the callback period (AsioDsdOut.cs:50–68). Actual hardware period and worst-case execution time **Not verified**.

Producer work can allocate, wait for decoder pipes and sleep when full. Output consumption uses preallocated blocks. PCM holds gate during driver calls and copying. ASIO catches provider exceptions but native copies and completion posting sit outside that catch. Captured completion state may allocate, verify generated code and allocation traces. No network, explicit file access or console logging identified in normal buffered consumption. Third-party callbacks remain opaque. R2, R5, R8. No proven deadlock or guaranteed deadlines.
