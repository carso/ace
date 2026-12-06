---
artifact:        documentation
featureId:       ACE-DC-001
title:           Persistence Strategy
traceability:    [REQ-DC001-40, REQ-DC001-41, REQ-DC001-42, NFR-01, NFR-11, ADR-004, ADR-006]
status:          shipped-with-T8
---

# ACE-DC001 — Persistence Strategy

ACE persists one graph file per repository: **`<repo>/.ace/graph.json`** (SRS §9, §11).
The file is rewritten atomically on every rebuild and read on every session load. No other
graph artefacts are written (no `graph-<rev>.json`, no `.bak`, no historical archive —
REQ-DC001-42).

## 1. Schema (ADR-004)

```jsonc
{
  "repository": "D:/code2/ace/ace",              // canonical absolute path (validated on load)
  "metadata": {                                   // NEW additive block (absent on legacy files)
    "graphId": "g_<hex16>",                       // content-addressed (ADR-003)
    "repositoryRevision": "7d8feb8...|ch:<hex16>|unknown",   // never empty (ADR-006)
    "analyzerVersion": "0.1.0",                   // matches RepositoryIndex.CurrentAnalyzerVersion
    "schemaVersion": 1,                           // GraphSchema.CurrentVersion
    "builtAtUtc": "2026-12-06T12:34:56.7890123Z", // the ONLY volatile field
    "nodeCount": 123,
    "edgeCount": 456
  },
  "nodes": [ /* GraphNode[] — shape unchanged */ ],
  "edges": [ /* GraphEdge[] — each now carries an optional "relationshipId" */ ]
}
```

- The `metadata` block is emitted whenever a `RelationshipGraph` snapshot is saved via
  `JsonGraphStore.Save(RelationshipGraph, ...)`. The legacy `Save(ICodeGraph, ...)` overload
  still writes a document without the block — kept for compatibility with any caller that
  constructs and persists a bare `ICodeGraph`.
- `GraphEdge.relationshipId` is `null`-tolerant on read. Missing values are recomputed by
  `RelationshipGraph.ComputeRelationshipId(source, type, target)` — same result as the
  annotated copy.
- Property names are camelCase via `AceJson.Options`.

### Schema versioning

`GraphSchema.CurrentVersion` (in `Models/GraphMetadata.cs`) is the single integer gate. The
loader compares `metadata.schemaVersion` against `GraphLoadPolicy.CurrentSchemaVersion`:

| Condition                                                | Result |
|-----------------------------------------------------------|---------|
| Equal                                                     | Proceed. |
| Not equal (major mismatch — e.g. hand-edited `999`)       | Return `null` → caller rebuilds. Logged. (REQ-DC001-41 AC1) |
| Absent (`metadata` block missing — legacy graph.json)     | Proceed with defaults; caller treats as **stale** and rebuilds. (REQ-DC001-40 AC2, -12 AC3) |

## 2. Atomic write protocol (SRS §17)

`JsonGraphStore.SaveDocument` performs:

1. `CreateDirectory(<repo>/.ace)` if needed.
2. Serialise to `<graph.json>.tmp.<guid8>`.
3. `ReplaceFile(tmp, graph.json)` — a single atomic rename on Windows and POSIX-equivalent.
4. Best-effort delete of the temp file on failure (a leftover `.tmp.*` is harmless and is
   ignored by `Load`).

A crashed or interrupted write therefore **never leaves a half-written `graph.json`**; the
previous valid file survives.

## 3. Determinism (REQ-DC001-21, NFR-01)

To make two consecutive rebuilds byte-identical except `builtAtUtc`:

- **Nodes** are sorted by `Id` (`StringComparer.Ordinal`).
- **Edges** are sorted by `RelationshipId` (null-safe fallback to the computed id).
- `RelationshipId` itself is a pure function of `(sourceId, edgeType, targetId)` — see
  `docs/ACE-DC001-node-edge-conventions.md` §4.

This guarantees a stable diff surface: a file-mode `git diff .ace/graph.json` between two
unchanged builds differs only in the `builtAtUtc` field (and is otherwise empty).

## 4. Load policy and staleness (REQ-DC001-41)

```
record GraphLoadPolicy(
    int    CurrentSchemaVersion,
    string CurrentAnalyzerVersion,
    string RepositoryRoot);
```

`JsonGraphStore.LoadGraph(repositoryRoot, policy, ".ace")` returns `null` (→ caller
rebuilds) when:

| Signal                                              | Outcome |
|------------------------------------------------------|---------|
| File missing or empty                                | `null`. |
| JSON corrupt                                         | `null`. |
| `repository` stamp mismatches the requesting root    | `null` (foreign graph). |
| `metadata.schemaVersion != policy.CurrentSchemaVersion` | `null` (ADR-004). |
| `metadata.analyzerVersion != policy.CurrentAnalyzerVersion` | `null`. |
| No `metadata` block at all (legacy graph.json)       | **Loads** with default metadata (`analyzerVersion="unknown"`, `repositoryRevision="unknown"`), flagged stale → caller rebuilds. |
| `metadata.repositoryRevision != current revision`    | **Loads** but flagged stale → caller rebuilds (informational; the in-memory graph is returned for the current session). |

`AceStatus.Stale=true` is set whenever a prior artefact existed and any staleness rule fired
(mirrors the existing `LoadSession` `wasStale` computation and is extended per REQ-DC001-41
AC2). A first-time build (no prior artefact) is *not* considered stale.

## 5. `RepositoryRevision` resolution (ADR-006)

The `metadata.repositoryRevision` field is **never empty**. Resolution order at the facade
seam (`AceEngineFacade.ResolveRepositoryRevision`, called from `AttachSnapshot`):

1. **Git HEAD sha** — `IGitService.GetHeadCommitAsync(root)` runs `git rev-parse HEAD`
   locally. Used only when `AceOptions.EnableGitAnalysis` is true and git is available.
   Any exception or `Available=false` falls through to (2).
2. **Content hash** — `ch:` + `Hex(sha256(sorted "relPath:fileHash" pairs from
   RepositoryIndex))[0..16]`. Files are sorted by repository-relative path
   (`StringComparer.Ordinal`), so the hash is a stable function of the *set* of indexed
   file hashes.
3. **`unknown`** — when the index is empty (first-load, no files yet).

This resolution is wired at the facade layer per ADR-006 ("content-hash fallback wiring is
the developer's to complete at the facade layer").

### Local-first guarantee (NFR-04)

`GetHeadCommitAsync` invokes `git rev-parse HEAD` via `ProcessService` (already used for
`git status` / `git diff`). It performs **no network I/O** and is further gated behind the
`EnableGitAnalysis` opt-in switch. When disabled, the content-hash path is used exclusively,
preserving the local-first contract.

## 6. Single-file invariant (REQ-DC001-42)

- ACE never writes a `graph-<rev>.json`, `graph.json.bak`, `graph.json.old` or any other
  historical variant. `JsonGraphStore` exposes exactly one destination path per repository.
- Rebuilds that produce the **same `GraphId`** as the persisted graph may skip the disk
  write entirely (content-addressed equality is the optimisation seam for §4.6 in the design).
  The current implementation always writes on rebuild; the optimisation is a follow-up
  candidate, not a requirement of this feature.

## 7. Legacy compatibility

| Scenario                                       | Behaviour |
|------------------------------------------------|-----------|
| graph.json written before ACE-DC-001           | `JsonGraphStore.Load(...)` (returning `ICodeGraph`) is byte-compatible; `LoadGraph(...)` synthesises a default metadata block and flags the snapshot stale → next call rebuilds with the metadata block populated. |
| graph.json written *by* ACE-DC-001             | Read by both `Load` (ignores `metadata`) and `LoadGraph` (parses it). The new `relationshipId` field on each edge is tolerated by the legacy reader (extra JSON properties are skipped). |
| graph.json hand-edited with `"schemaVersion": 999` | `LoadGraph` returns `null`; caller rebuilds. Existing `Load` (ICodeGraph) still works because it does not consult metadata. This is intentional — engines can continue running on a hand-edited graph, but the snapshot layer refuses it. |

## 8. Round-trip test surface

`GraphPersistenceMetadataTests.cs` covers:

- Full round-trip: build snapshot → save → load → compare metadata fields (graphId,
  revision, analyzerVersion, schemaVersion).
- Two consecutive rebuilds of an unchanged repository produce byte-identical JSON **except**
  for `builtAtUtc`.
- A legacy graph.json with no metadata block loads + defaults populate + `Stale=true` fires.
- A hand-edited `schemaVersion: 999` causes `LoadGraph` to return `null`.
- An analyzer mismatch causes `LoadGraph` to return `null`.
- A foreign `repository` stamp causes `null`.

## 9. Path conventions

- Index directory: `<repo>/.ace` (default, configurable via `AceOptions.IndexPath`).
- Graph file:    `<repo>/.ace/graph.json`.
- Index file:    `<repo>/.ace/index.json` (unchanged).
- Temp files:    `<graph.json>.tmp.<guid8>` (cleaned on success; tolerated as orphans on
  failure).

`PathGuard.EnsureWithinRoot(root, options.IndexPath)` is invoked at session load; a hostile
`ace.json` that tries to escape the repository is rejected and ACE falls back to `.ace`
(SR-005).

## 10. What is **not** persisted

- **Visualization state.** No node positions, layouts, colours or styles are written.
- **Historical snapshots.** No `graph-<rev>.json` archive.
- **Diff metadata.** No prior-vs-current node/edge diffs.
- **Free-text user annotations.** No hand-authored nodes/edges; the file is regenerated
  deterministically from analysis, never merged.
