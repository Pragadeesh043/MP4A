# FLAC and WAV

Media.ProbeAsync reads first audio stream, merges format then stream tags, prefers raw precision and falls back to sample precision. Empty streams fail explicitly. JSON replacement handles malformed UTF-8 at the FFprobe writer (Library/Library.cs:150–185). The player delegates FLAC frames and WAV chunks to the bundled FFmpeg. No application RIFF parser was found on this route.

Audio/Decoding/PcmDecoder.cs:15–45 seeks before input using invariant seconds including track start, bounds CUE duration, maps 0:a:0 and streams raw little-endian stdout. A short read is accumulated by Audio/Playback/AudioSource.cs:140–201. Zero bytes trigger process exit checking. A nonzero exit after partial data is deferred until the good block is delivered. Cancellation kills the process and disposal closes the pipe (PcmDecoder.cs:49–63). Recoverable corruption producing a successful exit can escape this check. R9.

DirectFormat.Match (Audio/Playback/OutputFormat.cs:8–36) accepts integer PCM and named lossless codecs at 8–32 bits, tests containers at least as wide, including 24 valid bits in 32. Float WAV requires a processed route. MinimumPhaseSource.Read (Audio/Decoding/MinimumPhaseSource.cs:67–107) wraps a decoder for rate changes.

AudioSource total and boundary are long, local block lengths are int. FFmpeg owns container offsets. Large FLAC, RF64, BW64, ds64, sample-accurate seeks, corrupt-frame recovery and 24-bit padding **Not verified**. Test offsets on both sides of 2 and 4 GiB against a reference PCM stream. Compare aligned samples before fades and after final packing separately.
