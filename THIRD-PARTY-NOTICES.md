# Third-party notices

MP4A's original code is available under the [MIT license](LICENSE). The dependencies below retain their own terms.

- The desktop app uses .NET, the Windows App SDK, WebView2, NAudio, and Microsoft.Data.Sqlite with SQLitePCLRaw. See the package references in [MP4A.Desktop.csproj](src/MP4A.Desktop/MP4A.Desktop.csproj).
- The web interface uses React, Motion, TanStack Virtual, Tailwind CSS, and Lucide. See [package-lock.json](src/MP4A.Web/package-lock.json) for exact versions.
- The interface bundles Inter Variable via Fontsource under the SIL Open Font License 1.1.
- The offline headphone and IEM EQ catalog is adapted from [OPRA](https://github.com/opra-project/OPRA) at commit `0b88ecd4e2bef7cf69fd5d50f1d06fb586c10865`. OPRA data is CC BY-SA 4.0. MP4A converts the source database to a compact catalog and omits filters outside its supported ranges. The bundled `Glassroom/opra` folder contains the OPRA license and third-party notices; each correction retains its creator and measurement source.
- The app bundles Steam Audio. See its [license](src/MP4A.Desktop/Native/SteamAudio-LICENSE.md) and [third-party notices](src/MP4A.Desktop/Native/SteamAudio-THIRDPARTY.md). The installer includes copies under `Native`.
- Cavern-enabled builds use [Cavern](https://github.com/VoidXH/Cavern) by [Bence Sgánetz](https://en.sbence.hu/) for binaural playback of Dolby Digital Plus Atmos. The build includes the [Cavern license](https://github.com/VoidXH/Cavern/blob/master/LICENSE.md) under `licenses/Cavern`. Permission was explicitly granted to use Cavern in the bounds of this application.
- The optional C++ example uses the WebView2 SDK and nlohmann/json. See [the example build](examples/native-host/native/CMakeLists.txt).
- The installer bundles the FFmpeg and ffprobe command-line programs supplied at build time. Their terms depend on the selected build. Run `ffmpeg.exe -version` and `ffmpeg.exe -L` in the installed `Tools/FFmpeg` folder for build information and license details. [FFmpeg licensing guidance](https://ffmpeg.org/legal.html)
- SACD ISO support uses a separately downloaded sacd_extract helper. See the [installation guide](README.md).

The installer includes license files from the restored npm and NuGet packages under `licenses`.
