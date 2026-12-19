# Production hardening audit

Release target: Windows x64 GitHub NSIS installer. This audit covers the local worktree, including pending user changes. All library test cases used synthetic fixtures or disposable profiles. This audit grants no approval to publish.

## Phase exit checks

| Phase | Verified | Open |
| --- | --- | --- |
| 1. Library integrity | Reproduced the corrupt-destination failure before fixing it. Regression passes for WAL snapshots, reset and version-change restore, playlist/settings/preset recovery, invalid snapshot rejection, corrupt-database quarantine, orphaned WAL preservation, interrupted-restore retry, and upgrade refusal when the backup directory is unavailable. The executable extracted from the candidate restored a damaged synthetic profile, reached WebView startup, and refused restore from a second instance. | Installed upgrade and rollback from a previous signed installer, disk-full and permission-specific fault tests, and approved RTO/RPO. The desktop test can leave its isolated WebView profile behind when a child holds the lock. |
| 2. Release integrity | An unsigned NSIS candidate built with the existing compiler. The evidence script inventories the staged payload and dependencies, records installer and file hashes, and rejects an unsigned executable in strict signature mode. | Trusted signing identity, post-signing verification, full component-to-file SBOM, reviewed advisory and security-scan results, and attestations. |
| 3. Runtime | Bridge admission and ID tests, catalog consistency under concurrent writes, and silent WASAPI pause and resume passed. Native recovery passed on a one-shot startup fault using Tab then Enter and using Alt+R. Narrator Speech Recap recorded “1 album found.” and “No matches found.” from a synthetic Library search. | Installed accessibility acceptance in a disposable Windows VM, native bridge replay, representative device disconnect, and combined scan/artwork/playback load require further testing. |
| 4. CI and operations | Added a Windows source workflow, candidate gates, local fixed-field health events, and rollback and escalation instructions. Web, desktop, bridge, and recovery commands used for local source verification ran successfully. | Hosted workflow run, required branch check configuration, approved targets and owners, pilot monitoring, and rollback drill. Raw diagnostic entries still require review before sharing. |
| 5. Release audit | The candidate installer SHA-256 matched its report, and all 894 staged payload files matched their hashes after extracting the installer. The exact extracted app passed the desktop recovery check. The current scope preserves the development branch’s overlapping edits. | Signed candidate with acceptance results from an isolated Windows install environment and explicit approval to promote. |

Unsigned test candidate: `artifacts/ProductionCandidateFinal/MP4A-Setup-x64.exe`. SHA-256: `4416CAD6D664DA50C763DE2AF306EBCADA9BCE69C9D2AE5416E9D0564D8CFE96`. Candidate evidence sits beside the installer in `release-evidence`. The extraction check did not run NSIS or write installer registry keys.

The synthetic catalog probe recorded p95 of 7.86, 19.03, and 56.60 ms at 1,000, 3,000, and 10,000 tracks respectively. Each run returned 60 correct pages while a writer updated the catalog. These are local SQLite measurements without live artwork or playback load.

## Checklist disposition

| Domain | Partial evidence | Still unverified | Not applicable |
| --- | --- | --- | --- |
| Design | Module boundaries, versioned bridge, bounded browser pending requests, artwork coalescing and caps | Enforced layer rules, version-pair tests, native replay/overload and cache invalidation tests | Hosted tenancy, durable dead-letter processing |
| Reliability | Timeouts, local startup fallback, validated backups, corrupt-profile and retry tests | Installed upgrade and rollback, keyboard recovery, device disconnect, SLOs and error budgets, off-volume disaster recovery | Multi-region, distributed outbox, zero-downtime service migration |
| Security | Source checks, CSP, SQLite parameterization, payload signatures and hashes reported, no sensitive values in new health event fields | Signed candidate, complete SBOM and provenance, scans, capability review, profile protection, raw-log redaction, backup retention policy | Hosted MFA/RBAC and CSRF for the desktop flow |
| Performance | Library paging and indexed queries, concurrent-write catalog baseline at three scales | Combined catalog/scan/artwork/playback load, memory and queue high-water marks, release thresholds and outgoing bridge payload limits | CDN and read replicas for the local catalog |
| Operability | Recovery runbook, existing per-device opt-in for experimental Cavern, structured health fields | Staged rollout evidence, monitoring and escalation ownership, rollback drill | Distributed tracing for the local flow |
| Delivery | Source workflow, lockfile, isolated fixtures and installer evidence | Hosted pipeline enforcement, clean reproducible candidate, installed acceptance, support/EOL inventory | Hosted IaC drift |

**Verdict: NO-SHIP.** No P0 was established. The open P1 gates are installed recovery and accessibility, release provenance and signing, and verification that the exact candidate passes mandatory checks. See the [operations runbook](../production-operations.md) for promotion criteria.
