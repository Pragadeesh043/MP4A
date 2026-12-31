# Codebase Memory workflow

Codebase Memory provides a searchable map of MP4A symbols and their relationships. Use it to find definitions, callers, callees, and likely change impact without scanning the whole repository. It is a navigation aid; source code and build results remain authoritative.

## Before a structural lookup

1. Select the indexed project whose root contains this checkout. The current project is usually `D-Project-MusicPlayer` at `D:/Project/MusicPlayer`.
2. Check `index_status` and note the indexed generation, branch/HEAD, freshness, and any partial or unresolved coverage.
3. Search for a symbol by name, then pass its exact qualified name to `trace_path` or `get_code_snippet`.
4. After candidate files are known, check coverage for those exact paths. Read the source for any flagged, stale, partial, skipped, or unresolved areas before relying on the graph.
5. For impact work, use `detect_changes` and review the affected symbols and files against the diff.

## Live sync and refresh

The MCP session can watch the checkout and refresh the index after changes. A successful refresh call alone does not prove the visible snapshot updated: check `index_status` again and confirm its indexed generation and checkout freshness. If it still reports stale, keep source review as the fallback and retry indexing through the connected Codebase Memory MCP session.

To run an explicit local CLI index when needed, start or confirm the daemon is running, then use:

```powershell
codebase-memory-mcp daemon start --open --port=9749
codebase-memory-mcp cli index_repository --repo-path "D:\Project\MusicPlayer"
```

The CLI index command may take a while. After it completes, verify the project and freshness in Codebase Memory before using its results. Do not treat a partial parse as proof that the source is invalid, and do not treat unresolved calls as confirmed application bugs; framework, platform, and library APIs may not be represented in the graph.

## Choosing a lookup

| Need | Codebase Memory operation |
| --- | --- |
| Find a class or method | `search_graph` |
| Find who calls a method or what it calls | `trace_path` with inbound or outbound direction |
| Read the indexed source for a symbol | `get_code_snippet` |
| See broad project structure | `get_architecture` |
| Check whether a cited file is fully represented | `check_index_coverage` |
| Map local changes to likely affected code | `detect_changes` |

Use `rg` or direct file reads for literal text, configuration, comments, and cases where graph coverage is incomplete.

## Current known limitations

The index has previously reported a partial parse in `examples/native-host/native/Main.cpp` around valid C++/COM macro and callback syntax, and unresolved calls across TypeScript and C++ files. These are indexer coverage signals, not proof of source defects. Recheck current status because coverage can change as the indexer and repository evolve.
