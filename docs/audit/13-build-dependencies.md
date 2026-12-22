# Build and dependencies

| Location | Configuration |
|---|---|
| MP4A.Desktop.csproj:6–17,23–46 | v1.0.9 net10.0-windows10.0.19041.0, win-x64, unsafe enabled. WindowsAppSDK 1.8.260804001, Microsoft.Data.Sqlite.Core 10.0.9, SQLitePCLRaw.provider.winsqlite3 2.1.11, NAudio 2.2.1. Cavern DLL references conditional on CavernDirectory. |
| src/MP4A.Web/package.json:6–27 | React 19, TypeScript 5.9, Vite 7, Motion 12, TanStack Virtual 3, Inter and Tailwind tooling. Ranges indicate requested versions. |
| build.ps1:14–49,87–90 | Local SDK or PATH, npm ci/build, .NET restore/build, NSIS. Debug and Release configuration. |
| build-store.ps1:17–53,126 | Web and desktop builds, Windows SDK MakePri/MakeAppx. Desktop full trust and file associations in packaging/AppxManifest.xml:19–55. |
| examples/native-host/native/CMakeLists.txt:1–15,38 | Optional CMake 3.25, C++20 demo, WebView2 headers and optional JSON headers. |

External runtime inputs include WebView2, Steam Audio, OS SQLite, FFmpeg/FFprobe and optional Cavern. See THIRD-PARTY-NOTICES.md:8–11 and packaging/Test-FFmpeg.ps1. Exact native revisions, current vulnerabilities, warning-free compilation, analyzer coverage and bit-reproducible builds **Not verified**. R11 recommends hashing external inputs and checking tool capabilities. Historical Store validation at artifacts/MP4A-v1.0.9-Store/Validation.md:24–42 reports two optional failures and a DPI warning. Review independently from functional playback.
