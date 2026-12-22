# Synthetic FLAC identity fixture

These files are test-only and are never bundled with MP4A. `flac-source.wav` is a deterministic 48 kHz stereo PCM stream containing a constant 0.25 sample value for 8192 frames. `flac-identity.flac` is the lossless encoding generated from that WAV with an independently available development FFmpeg encoder. The regression copies the reviewed fixture into its isolated profile and uses the production FFmpeg only to decode it.

Regenerate outside the production bundle with:

```powershell
.tools/ffmpeg/ffmpeg.exe -y -v error -f lavfi -i "aevalsrc=0.25:d=0.170666667:s=48000" -ac 2 -c:a pcm_s16le tests/fixtures/flac-source.wav
.tools/ffmpeg/ffmpeg.exe -y -v error -i tests/fixtures/flac-source.wav -c:a flac tests/fixtures/flac-identity.flac
.tools/ffmpeg/ffmpeg.exe -y -v error -f lavfi -i "anullsrc=r=48000:cl=stereo" -t 1 -c:a eac3 -b:a 192k -f mp4 tests/fixtures/stereo-eac3.m4a
.tools/ffmpeg/ffmpeg.exe -y -v error -f lavfi -i "anullsrc=r=48000:cl=5.1" -t 1 -c:a eac3 -b:a 384k -f mp4 tests/fixtures/surround-eac3.m4a
Get-FileHash tests/fixtures/flac-source.wav,tests/fixtures/flac-identity.flac -Algorithm SHA256
```

Current SHA-256 values:

- `flac-source.wav`: `E4D9C6A196A551127A37C513D828DDE54D3FCC8587A7A03F799B80CE489C43B9`
- `flac-identity.flac`: `4A6C4691E4CD2F4D419061BC93AB96BC4AA6160A5B6E1BE98D395C4CE194C432`
- `stereo-eac3.m4a`: `174FA1DD44209C0524CDEB272F82075748369AFC5B8124166CDAE7995B1D958A`
- `surround-eac3.m4a`: `70C696946811F7DB1C5465D92AF901BAECB0BEB1F3462545C569FF73EF741C5B`
