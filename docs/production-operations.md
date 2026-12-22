# Windows production operations

## Candidate promotion

The Windows source workflow builds the web and native projects and runs bridge, recovery, and catalog tests against disposable fixtures. Configure the `windows-source` job as a required check on `developement` before relying on it to block merges. A passing source job is only one input to release approval.

To run the recovery regression locally, build the desktop with `-p:MP4ADevBuild=true`, then build the regression harness into that same output using `-p:AppDir=<absolute-output> -o <absolute-output>`. Run `dotnet <output>/MP4A.Regression.dll <ffmpeg-directory> --library-recovery` for the database test and `--desktop-recovery <candidate-MP4A.exe>` for the desktop launch, recovery, and active-profile check. The latter creates temporary profiles and launches only the candidate executable. Testing an extracted payload does not exercise installer registration or upgrade behavior.

For the GitHub installer, record the signed installer SHA-256, verified publisher and timestamp, reviewed dependency inventory and advisory results, and the test profile and Windows version for each acceptance run. Run installer and rollback checks under a disposable Windows account or VM. Changing `MP4A_DATA_DIRECTORY` isolates library data but does not isolate installer registry entries or shortcuts.

| Gate | Evidence |
| --- | --- |
| Clean install and upgrade | Candidate hash, installed version, and results from a clean profile and an existing populated synthetic profile. |
| Recovery and rollback | A restored playlist/source/preset check; active-profile refusal; corrupt and interrupted restore tests; and a rehearsal reinstalling the last known-good build against a compatible backup. |
| Accessibility | Keyboard-only startup recovery and Narrator output for a matching search and a no-match search. |
| Playback and performance | Results for shared and exclusive devices, device disconnect, and catalog search during scan, artwork work, and playback. Keep underruns, latency percentiles, memory and queue data with the candidate. |
| Distribution integrity | Trusted timestamped signature, SHA-256, full native and managed component inventory, build provenance, and reviewed vulnerabilities and licenses. |

## Release health and escalation

Use supported Windows versions and device tiers when defining thresholds. Measure the fraction of successful launches and playback attempts, the fraction of successful restores and upgrades, and catalog search p95. Before a public rollout, the maintainer must record the approved targets, observation window, minimum sample size, and the person who can halt the rollout. Local synthetic results inform the initial baseline. Fleet rates require a separately approved collection plan.

The local log includes `Health` records with a fixed event name, a per-process session identifier, and app version. Those records omit media paths, titles, and exception text. Legacy diagnostic entries may still contain sensitive details, so share only reviewed excerpts. Keep release evidence separate from library snapshots and the user’s support logs.

Halt promotion on a reproducible startup failure, loss of user data, an invalid signature, or a critical security finding. For other regressions, pause rollout if the approved error budget is exceeded. Keep the last known-good signed installer and a compatible backup, rehearse recovery on an isolated account, and record which candidate and data version were used. After a rollback, re-run the recovery and playback gates before resuming rollout.

## Dependency ownership

The release owner maintains a version and support matrix for Windows, .NET, Windows App SDK, WebView2, FFmpeg, and optional native tools. Review advisories and license obligations before publishing each candidate and after a reported vulnerability. Record ownership, support end dates, and the applicable patch deadline in the release evidence before promotion.
