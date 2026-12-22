# MusicPlayer UI improvement playbook

## Purpose

Improve one MusicPlayer interaction at a time and verify it from the screen where the user starts.

## When to use it

Use this playbook when a common UI task takes extra clicks or scrolling, or the next action is hard to find.

## Inputs

- The user's starting screen, current steps, and intended destination.
- The agreed behavior for the new interaction, including how to return to the starting view if applicable.
- The current MusicPlayer UI and a browser demo fixture that exercises the flow.

## Steps

1. Ask the user to walk through the current flow and describe what they want to do faster.
2. Agree on where the control belongs, what input it accepts, and how the interface responds.
3. Write observable checks before editing. Cover a match, a near miss, opening a result, returning to results, and resetting from each reachable view when those states apply.
4. Reproduce the current flow in the browser demo and capture a before screenshot.
5. Reuse existing controls and navigation where they fit. If a feature changes what gets queried, keep the browser demo and desktop bridge aligned on what matches and what opens.
6. Run `npm.cmd run build` from `src/MP4A.Web` and repeat the flow in the demo from the user's starting screen.
7. Capture an after screenshot and report each check as pass, fail, or blocked. Explain any failure or blocker.

## Rules

- Match existing controls, spacing, and typography in MusicPlayer.
- Ask before installing anything, connecting an account, or sending anything on the user's behalf.
- If the change affects the desktop bridge, library, or playback, also verify the affected behavior in the desktop app with synthetic fixtures and an absolute `MP4A_DATA_DIRECTORY` pointing to an isolated profile. Redact paths and track names from logs.

## Toolbox

- **Existing MusicPlayer UI** for layout and styling decisions.
- **Browser demo** for replaying the flow with bundled fixtures. Run `npm.cmd run dev` from `src/MP4A.Web`. See [Development](development.md) for setup.
- **Before-and-after screenshots** for reviewing visible changes. Use comparable viewport sizes and capture the affected screen in both versions. Serve the demo at the local site's root so its artwork URLs resolve. If artwork still falls back to placeholders, record that with the screenshots.

## Proof

- The browser demo reproduces the flow from the user's original starting screen.
- Each agreed behavior passes with a representative fixture.
- The web production build succeeds.
- Verification notes identify any behavior changed after the last smoke test and whether it was rechecked.
- Before-and-after screenshots show the affected screen at comparable viewport sizes, and the new control matches the existing UI.

## Example — Find a known album by name

**Original workflow** — The user described opening Library from Now Playing, browsing albums, and scrolling for a known title. In the checkout, the expanded Now Playing view collapses to expose navigation, and Library opens to Songs with a generic search field. The change reuses that field for album title search in Library.

**Agreed flow** — Start in Now Playing, open Library, and type any remembered part of an album name into the search field. Results update as you type. Select a result to open that album. Clearing the field restores the normal Library view.

**Checks**

- [ ] Opening Library from Now Playing immediately shows the search field.
- [ ] Typing part of a fixture album's title shows the match without pressing Enter, even if the letter case differs. Changing the text updates the results as you type.
- [ ] Text found only in an artist or track name does not match an album. Use a fixture that shares text across those fields to catch overly broad matching.
- [ ] Selecting a result opens the correct album with its full track list, without switching views or scrolling the album grid first.
- [ ] Back to Library from an album keeps the query and restores its results.
- [ ] Clearing the field from either results or an opened album restores Library's normal Songs view.
- [ ] Before-and-after screenshots show that the field fits Library's existing styling and layout.

The browser demo verified live matching, direct opening, back navigation, and clearing from results. The desktop smoke test used synthetic tracks to verify case-insensitive matching on an accented title, exclusion of a track or artist name match, and the full album track list. Clearing from album detail was corrected after the smoke test. Both production builds passed with the correction, and the UI was not retested. The screenshots show fallback artwork because the preview was served from a nested URL.

## Changelog

- Added checks for title-only matching, returning from album details, and clearing search from both views. Recorded verification and screenshot limitations.
- First version with the album search example.
