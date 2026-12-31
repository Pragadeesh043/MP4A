# Repository Guidelines

## Project Playbooks

- For changes that affect what users see or how they interact with MusicPlayer, read and follow [the UI improvement playbook](docs/ui-improvement-playbook.md) before editing. This also applies when the UI change involves the desktop bridge or library.
- For other changes, follow the repository guidelines and any playbook listed here for the affected area.

## Project Structure & Module Organization

MP4A is a Windows x64 music player. Open `MP4A.slnx` for the C# WinUI desktop host in `src/MP4A.Desktop`. Its `UI` directory owns the WebView2 host and bridge, `Audio` handles decoding, DSP, and playback, and `Library` handles catalog and artwork storage. Desktop icons and bundled native dependencies live in `Assets` and `Native`.

The React and TypeScript UI lives in `src/MP4A.Web/src`, with static assets in `public` and browser demo data in `demo` under `src/MP4A.Web`. `examples/native-host` contains an optional C++ bridge example. Installer and Store packaging files live in `packaging`, and development and release instructions are in `docs`.

## Build, Test, and Development Commands

Use Windows x64 with the .NET 10 SDK, Node.js 22.12+ or a supported newer version, and the WebView2 Evergreen Runtime.

- `./build.ps1` builds the web UI and desktop app. Launch `./artifacts/Release/MP4A.exe` to run it locally. Add `-Configuration Debug` for a debug build.
- From `src/MP4A.Web`, run `npm.cmd ci` to install dependencies, `npm.cmd run dev` for the browser demo, and `npm.cmd run build` for TypeScript checking and a production Vite build.
- `./build-app.ps1` builds the NSIS installer. For MSIX packaging and required FFmpeg inputs, follow [docs/release.md](docs/release.md).

## Coding Style & Naming Conventions

Use four spaces and file-scoped namespaces in C#, with PascalCase types and methods. Use two spaces, single quotes, and semicolon-free statements in TypeScript. Name React component files in PascalCase (`NowPlaying.tsx`) and utility modules in camelCase (`artworkResource.ts`). Keep bridge payload changes aligned across both projects. Use the existing build checks and match nearby formatting.

## Testing Guidelines

The repository has no configured automated test suite or coverage threshold. Build the affected projects and smoke-test UI changes in the browser demo. Verify bridge, library, and playback changes in the desktop app with synthetic fixtures and an absolute `MP4A_DATA_DIRECTORY` pointing to an isolated profile. Redact paths and track names from logs. Mark live WebView2 DPI, scroll jank, and audio-device checks as `Verify at Runtime` when inspecting source files alone.

## WebView2 & Audit Guardrails

- Cite exact file paths, symbols/selectors, and line numbers for UI audit findings; do not require screenshots when source files are available.
- Keep local playback offline-safe (no external CDN dependencies) and preserve host-bridge error handling.
- Report exact build/check commands run; do not fabricate test results.

<!-- codebase-memory-mcp:start -->
For structural codebase exploration, use the installed `codebase-memory` skill for efficient lookups across the codebase on every task. Check index freshness first; verify graph findings against source whenever coverage is stale, partial, skipped, or unresolved.
See [the Codebase Memory workflow](docs/codebase-memory.md) for lookup and refresh guidance.
<!-- codebase-memory-mcp:end -->

## Commit & Pull Request Guidelines

Follow recent history with short, imperative subjects such as `Fix DSP apply and add EQ curve presets`. Keep pull requests focused, explain the change and verification performed, link related issues when available, and attach screenshots for visible UI changes.

## Learned Rules

- (Append 1-line rules here after repeated agent mistakes.)
