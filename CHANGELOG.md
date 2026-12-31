# Changelog

## Unreleased

## v1.0.16

### Added

- Include the licensed Cavern runtime in the Windows release so supported local E-AC-3 Atmos object streams can be rendered live for headphones when enabled in Output settings.

### Changed

- Move audio output opening and teardown, plus non-WASAPI transport calls, off the player UI thread; keep ASIO lifecycle calls on one stable thread.
- Cache channel-matrix weights outside the per-frame mixing loop and reduce temporary allocations when loading FIR impulse responses.

### Fixed

- Bound Cavern packet-process shutdown waits and include packet parsing, shared-lock wait, and render times in spatial playback diagnostics.

## v1.0.15

### Added

- Add a Reset bands button to clear all parametric EQ bands at once.
- Add confirmed deletion for saved listening profiles and custom DSP presets, preserving live audio and other saved settings. Remove old experimental custom presets through Manual DSP without resetting the library.

### Fixed

- Preserve the latest pause or resume command while a replacement track is being prepared, and ignore completion callbacks from an outgoing session after a newer selection has started.
- Block network-backed CUE `FILE` references unless an explicit consent flag is supplied; automatic imports and scans remain offline-safe.
- Keep listening-profile Active state tied to the live device, route, volume, and DSP settings, and persist it only after a successful profile switch.

### Changed

- Narrow metadata peer queries and measure audio analysis performance.
- Keep Windows source CI independent of release-bundle configuration; the EXE candidate gate validates the approved FFmpeg inventory before offline audio regression and installer checks.

## v1.0.14

- Finish AutoEQ safety with bounded imports, modeled response preview, conservative headroom guidance, peak-protection recommendation, and explicit confirmation before applying.
- Keep deterministic FLAC and E-AC-3 regression fixtures separate from the reduced production FFmpeg bundle; production FFmpeg is used only for probing and decoding.
- Preserve playback intent during replacement-track handoff and keep listening-profile activation recoverable after failed output changes.
- Reject network-backed CUE references before filesystem or decoder access and keep source CI independent of release-bundle configuration.

## v1.0.13

### Fixed

- Saving over an active listening profile clears its active marker without changing playback, allowing the updated profile to be explicitly applied. Finish EQ comparison before saving.

### Added

- Add named listening profiles for headphones, IEMs, DACs, and speakers. Profiles save the output route, volume, EQ, crossfeed, loudness settings, and FIR choice, with confirmation before applying and an undo action.
- Add an offline headphone and IEM catalog based on attributed OPRA corrections. Search for an exact model, choose a published correction, preview the modeled software EQ response, and save it as a profile.
- Add approximate level-matched EQ comparison on processed routes and a guided Room EQ Wizard PCM WAV import with validation and a separate apply step.

### Changed

- Put listening profiles in the DSP window beside Manual DSP, with clearer search results, preview, profile cards, and in-window confirmation.
- Prepare changed DSP filters away from the audio render thread. Reserve conservative preamp headroom and enable the limiter when applying a guided FIR import.

### Notes

- Passive headphones cannot be detected automatically. OPRA's bundled correction catalog does not contain raw measured response or target samples; its graph shows a simulated software response, not a measurement of your headphones.
- Direct PCM and native DSD keep their DSP bypass. EQ comparison requires an explicitly selected processed route. Automatic room measurement and filter generation are not included.

## v1.0.12

### Changed

- Bundle the reviewed shared LGPL FFmpeg 8.0.3 build with its corresponding source and notices.
- Improve FIR comparison, DSP apply behavior, processing-state reporting, and decoder diagnostics.

## v1.0.11

### Audio and playback

- Add an experimental stereo ASIO PCM route and an output format probe for supported exclusive PCM rates and depths.
- Add an optional 20 Hz subsonic filter, validate FIR impulse files before use, and show processing load in Live Signal.
- Reserve proportional headroom when stereo width exceeds 100%, preventing width-only clipping. The popping heard during testing was no longer present in the user's follow-up test.
- Document resampler behavior and a reproducible tone measurement.

### Player interface

- Add a scrolling spectrogram to Now Playing and Signal Inspector with a blue, cyan, green, yellow, and red intensity scale.
- Show only the album name beneath the Discover carousel.
- Keep the desktop Now Playing page within the window while allowing the signal panel to scroll internally.
- Add short, accessible explanations to Live Signal and a plain-language audio guide in Settings.

### Verification notes

- Web and desktop builds, desktop bridge checks, and the DSP width regression check passed during development.
- ASIO PCM, device switching, FIR import, and the final Now Playing layout still require hands-on checks on representative hardware before Store submission.


## v1.0.10 — release candidate

Changes since the v1.0.9 release source (`19db924`). Installed upgrade and rollback must pass before release.

### Library, playlists, and recovery

- Library searches album titles as you type, with case-insensitive partial matches. Search opens an album directly, Back restores results, and Clear returns to the normal Songs view even from album detail. The browser demo and desktop bridge use the same title-only behavior.
- Narrator announces the match count and the no-match result. The status region remains mounted while Library switches between result views.
- MP4A creates complete SQLite snapshots before resetting the library and before a different app version initializes an existing library. Snapshots include committed WAL changes, playlists, sources, output settings, and DSP presets. A failed snapshot blocks the operation.
- Restore a snapshot with `--restore-library-backup`. MP4A validates the selected backup, preserves healthy live data before replacing it, quarantines a corrupt database and its sidecars, and blocks normal startup after an interrupted recovery until restore is retried. A second instance cannot restore a profile that is open.
- M3U/M3U8 import asks before opening explicit UNC network entries and reports skipped network entries. Path checks and probing support cancellation. Playlist and CUE parsing now bound file size and line length, with BOM handling retained for CUE files.

### Windows and player interface

- Use Logo V2 for the desktop executable, window icon, and web branding.
- Keep the player dark regardless of the Windows theme. Retain the original font sizes and hidden scrollbars, and improve contrast for artwork-derived text and controls.
- When the web player fails to start, Windows exposes **Reload Glassroom**. Recover with Tab then Enter or Alt+R. Browser demo failures have a Retry button. The Windows caption controls leave the tab order while recovery is available.
- Now Playing traps focus inside the open queue, restores focus when it closes, and makes the background inactive while the queue is modal. Playback controls respect focused buttons and scrollable areas when handling keyboard shortcuts.
- The seek bar previews the time under the pointer. Next track and the taskbar widget use the actual availability of a next track.
- Refresh the README screenshot gallery with current player, library, and signal views.

### Playback and audio processing

- Add opt-in **Strict direct PCM** per exclusive endpoint. It bypasses startup and pause envelopes and drains pending audio on pause. Abrupt pauses can click.
- Add opt-in **Matrix headroom** for stereo downmix to reduce coherent multichannel peaks. The existing attenuation remains the default.
- Apply track gain at the decoded frame boundary during gapless playback, while keeping the DSP processing chain continuous.
- Move PCM startup and cleanup off the UI thread, serialize device close and reopen, and bound driver waits. WASAPI coalesces pending play/pause requests and avoids holding the request lock across driver calls.
- Skip direct PCM analysis conversion when meters are off. Report source underruns, unfilled frames, and empty device buffers, with startup observations tracked separately.
- Validate native ASIO DSD packet alignment and channel pointers. Managed playback errors schedule a single completion. Hardware ASIO DSD and DoP remain separate release checks.
- Bound FFprobe metadata and subprocess diagnostics, add a PCM read watchdog, report decoder errors and partial frames, and allow terminated FFmpeg children time to exit. Stream unknown-duration sources and reserve preload memory against both the user limit and a shared cap.
- Bound and reuse Cavern packet parser buffers. Track timestamp gaps and reversals, add optional `MP4A_TRACE_CAVERN` diagnostics, and safely fall back when Cavern cannot render the stream. Keep decoder and renderer cleanup safe for non-object E-AC-3.

### Delivery, verification, and operations

- Installer builds record the installer and staged file hashes, executable signature status, tool versions, FFmpeg decoder/build details, and resolved npm and NuGet inputs. Trusted signing remains a release gate.
- Validate desktop bridge request IDs and protocol before dispatch, ignore replayed request IDs, cap outstanding browser requests, and explain when a timeout leaves the operation’s outcome unconfirmed.
- Record local startup, reset, and restore health events with session IDs and app versions. The new events omit file paths, track names, and exception text.
- Add a Windows source workflow and regression checks for decoder correctness, gain and headroom, playback, media limits, USB and device validation, bridge admission, library recovery, and catalog load. Add isolated-profile and release-evidence procedures.
- Document the UI improvement playbook with the album search example, WebView2 audit guardrails, architecture and audio findings, hardware validation, production readiness, and the rollback and escalation runbook.

## v1.0.9

### Artwork

- Browse loads separate 256px thumbnails and encodes directly to PNG. Now Playing keeps its higher-resolution artwork.
- Cached covers load immediately. Visible tiles retry when playback or an offline source temporarily delays artwork. Album cards can use a cover embedded in another track from the same edition.

### Library and playback

- Settings shows import results and offline music sources. Retry failed files without rescanning the entire folder.
- When a music source disconnects, MP4A preserves the track, position, and queue. Resume the interrupted track after reconnecting.
- Edit titles, artists, album grouping, and covers inside MP4A. Edits survive rescans, can be reverted, and leave the source files untouched.
- Signal Inspector shows timestamped playback buffer events, output route changes, and source disconnects.
- Folder indexing keeps a single FFprobe worker.

## v1.0.8

- **Faster folder indexing.** Start playing tracks while the folder is still scanning. MP4A shows progress, saves tracks in batches, and loads artwork as it comes into view. The library updates in place while you browse.
- **Removable drives.** Indexing uses one FFprobe worker, backs off when playback needs more buffered audio, and stops when the source disconnects or the library is reset.
- **WAV metadata fix.** Files with invalid UTF-8 in their tags now appear in the library. MP4A substitutes unreadable characters when reading tags and leaves the original audio files untouched.

## v1.0.7

### Library and playback

- **Reset library** replaces Reindex library in Settings. After confirmation, it clears the catalog, cached artwork, listening history, playback queue, playlists, and remembered music folders. Audio files, output preferences, and custom EQ presets are preserved.
- **Up Next** lets you play a track directly from the Shuffle preview when the manual queue is empty. Selecting a preview entry skips the entries before it and continues in the existing shuffle order.

### Windows 11 taskbar widget

- Added an optional controller under **Settings → Show taskbar widget**. It displays album art and previous, play/pause, and next controls in a small rounded black panel.
- The widget uses an available slot on the left half of the taskbar. It renders above the taskbar surface and clips the artwork to its own tile. Availability depends on the taskbar layout and available space.

### Packaging

- The Store packaging script generates and validates a package-level resource index with the startup XAML resources.
- The desktop executable declares per-monitor DPI awareness in its manifest.

## v1.0.6

### Interface

- Discover reshuffles the album order on entry, keeps the four-second slideshow, and gives the featured artwork a brighter glow with soft edges and continuous drift.
- The app uses Inter and charcoal surfaces. While a song plays, its artwork tints the interface. Title initials take on an artwork accent, and Now Playing uses a dithered gradient to reduce visible banding.
- Wheel scrolling uses eased motion, and the window has top-right traffic-light controls with a separate drag area and double-click maximize or restore.

### Playback and playlists

- Added **Repeat One** to the mini player and Now Playing. It loops the current track and preserves the manual queue for explicit skips.
- Shuffle shows a clear active state. Up Next prioritizes manually queued tracks, then previews up to five tracks from the actual shuffle sequence when the manual queue is empty.
- Add the current track to a new or existing playlist from either player view. Duplicate entries are prevented. Delete a playlist after confirmation while keeping its audio files.

### Audio

- Added more buffering headroom and multimedia scheduling for shared PCM playback.
- Smoothed FIR convolution and limiter bypass transitions, and cleared stale convolution history on bypass.

## v1.0.5

- Discover now uses Cover Flow with a four-second slideshow and a softly animated album-colored backdrop. Click a cover to open the album.
- Scrollbars are hidden throughout the interface. Scrolling remains available.

- Replaced built-in smart playlist shortcuts with named user playlists. Create a playlist, add or remove tracks, open it from Discover, or import and export UTF-8 M3U and M3U8 files.

- Added optional live Cavern rendering for local 48 kHz Dolby Digital Plus Atmos tracks in Binaural headphones mode. Playback prebuffers 1.5 seconds at start and after seeking. The +6 dB render boost includes true-peak protection, and the app explains when it falls back to the regular surround mix.
- Opening an audio file with MP4A starts playback in the current instance or launches the app.
- Clicking outside a tool dialog or the Now Playing queue drawer dismisses it.
- Settings now groups library actions and keyboard shortcuts and includes Cavern credits and licensing information in Cavern-enabled builds.

## v1.0.4

### Added

- **Settings** shows the desktop build version and links to the GitHub repository, releases, and issues. It also provides access to output settings, DSP, and the keyboard reference.

- **Keyboard controls** for play and pause, five- and 30-second seeks, volume, mute, and shuffle. Text fields and keyboard-operated controls keep their own shortcuts. The sidebar includes a keyboard reference, and Windows media controls now handle Stop.
- **12 graphic EQ presets** alongside V, M, W, and U, including Flat, Mid-Hump, Warm and Bright Tilt, Telephone, bass and treble curves, Vocal Booster, Warm / Full, and Scooped. Preview the response and use **Apply DSP** to commit the curve, its trim, and peak protection. Flat resets the graphic bands and their preset effects.
- **E-AC-3 playback** in M4A with the bundled FFmpeg 8.0.3 decoder.

### Fixed

- **Now Playing** shares its album-art backdrop with the top bar. Keyboard focus uses a softer accent, and the sidebar keeps long device names within its width.

- **Playback errors** identify the failed track and keep FFmpeg details in the diagnostic log. A decoder failure clears stale signal readouts and leaves the remaining queue available through **Next**.
- **Shared 7.1** applies 3 dB of headroom before sample-rate conversion to reduce overs. The tested 44.1 kHz WAV stayed below full scale with both resampling phases and both filter widths.
- **DSD readouts** show the source rate separately from the PCM output rate. The Native ASIO DSD format rejection names the correct mode.

### Packaging

- NSIS and MSIX builds check for the E-AC-3 decoder and the MOV/M4A demuxer. MP4A selects FFmpeg and FFprobe together from the first complete tool directory.

## v1.0.3

### What's changed

- **Playback** — PCM fades out before pausing and fades back in on resume. Pressing Play during the fade reverses it. Adjust the fade from 250 to 600 ms in **Output settings → PCM processing**. This applies to shared and exclusive PCM, including PCM with DSP enabled.
- **Discover** — Each launch samples up to five featured albums from the full library and avoids repeating the same set when more albums are available. The slideshow advances about every 6.5 seconds, pauses on hover or keyboard focus, and resets its timer after manual navigation.
- **Metadata** — Corrected UTF-8 handling for FLAC and ID3 tags with accented characters. Existing garbled entries need to be re-read from the original files.
- **Lyrics** — Added soft fades at the edges of the lyrics panel, smoother scrolling, and clearer emphasis on the current line.
- **Live Signal** — Added translucent plots, album-colored spectrum and level meters, and smooth peak-hold markers.
- **Album view and transport** — Replaced repeated artwork and album names with track numbers, added an animated playing indicator and an artwork glow, and aligned the track title and format badge in the playback bar.
