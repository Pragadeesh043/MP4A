# Output negotiation and latency

Playback.Devices (Audio/Playback/Playback.cs:207–239) and UI/OutputSettings.cs:23–66 drive selection and three-second refresh. Detection latency can include a polling interval. Device changes during initialization and recovery after driver reset **Not verified**.

| Route | Requested stream and transport |
|---|---|
| Shared stereo | Endpoint rate, float32 stereo, Windows mixer |
| Cable | Endpoint rate, eight float32 channels, mask 0x63f. Requires eight channels. |
| Binaural | 48 kHz stereo float32. Shared engine may convert again. |
| Exclusive PCM | Source rate, supported integer container, exact speaker mask where extensible. Device rejection surfaced. |
| Exclusive DSP | Target or source rate, stereo integer negotiation, volume and quantization. |
| DoP | DsdReader carrier with alternating 05/FA markers. NAudio format comparison before playback. DAC lock **Not verified**. |
| Native ASIO | DSD only. Requests DSD format, validates bit clock, channel type and buffer divisibility. Converts packet byte order, fills idle patterns. Driver support **Not verified**. |

See Playback.cs:90–150,240–268, Audio/Playback/AudioSource.cs:166–174, OutputFormat.cs:8–69 and AsioDsdOut.cs:31–118. No separate ASIO PCM backend identified. Matching a PCM carrier cannot establish DoP support. Exclusive startup samples change under R1. Report 04 distinguishes queue reserve, device padding and response time. Measure round trip with an isolated impulse and synchronized capture, including cold open, resume and seek. For direct PCM compare valid bits after removing transport padding.
