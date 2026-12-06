---
artifact:        documentation
featureId:       ACE-DC-001
title:           API Contracts (Facade · MCP · CLI)
traceability:    [REQ-DC001-50, REQ-DC001-51, REQ-DC001-52, NFR-04, NFR-05, NFR-06]
status:          shipped-with-T8
---

# ACE-DC001 — API Contracts

ACE presents one seam (`AceEngineFacade`) and two adapters (MCP server, CLI). Every
relationship-graph operation defined here flows through that seam and is **identical** across
adapters (Engine-First, SRS §20).

## 1. Conventions inherited from ACE core

| Concern                  | Convention |
|--------------------------|------------|
| **JSON serializer**      | `AceJson.Options` (camelCase property names, enums as strings, nulls omitted). |
| **Error envelope (MCP)** | `ToolInvoker.ExecuteAsync` → `{"error":{"code":"<code>","message":"<msg>"}}`, never a thrown wire fault. |
| **Error codes (MCP)**    | `path_security` · `repository_not_found` · `invalid_argument` · `internal_error` (REQ-DC001-51). No new codes were added in this feature. |
| **Logging (facade)**     | `ACE {Operation} repository=... durationMs=... <op-specific kv>`. Each new method has a **unique operation label** (NFR-06). |
| **Path validation**      | `ToolInvoker.NormalizeRepositoryPath` requires an absolute, existing root; `PathGuard.EnsureWithinRoot` is applied to file-relative inputs (NFR-05). |
| **Return types**         | Always typed DTOs (`GraphSnapshot`, `NodeResult`, `RelationshipListResult`, `NodeSetResult`, `ExpandResult`, `PathResult`). Never anonymous objects, never report types (REQ-DC001-50). |
| **Renderer neutrality**  | DTOs are forbidden from exposing visual properties (REQ-DC001-52). See `docs/ACE-DC001-visualization-integration.md`. |

## 2. Facade — `src/Ace.Core/Services/AceEngineFacade.cs`

### 2.1 Existing operations (retained unchanged)

| Method                                       | Purpose                                            | Operation label    |
|----------------------------------------------|-----------------------------------------------------|--------------------|
| `AnalyzeRepositoryAsync`                     | Force re-discovery + re-index.                      | `repository_analyze` |
| `GetStatusAsync`                             | Index / graph / staleness status (now also reports `GraphId`, `RepositoryRevision`, `SchemaVersion`). | `status` |
| `BuildGraphAsync`                            | Re-scan + rebuild + persist the code graph.         | `graph_build`      |
| `QueryGraphAsync`                            | Neighbour query (legacy shape: `IReadOnlyList<GraphNode>`). | `graph_query` |
| `GetDependenciesAsync`                       | Outgoing dependencies of a symbol (legacy shape).   | `dependencies_get` |

`GetDependenciesAsync` continues to return `IReadOnlyList<GraphNode>` for compatibility.
A parity test (`FacadeGetDependencies_MatchesGraphQueryServiceParity`) verifies that the new
`GetOutgoingRelationshipsAsync(...)` filtered by `GraphQueryService.DependencyEdgeTypes`
yields the **same target id set** for the same node, so a future migration is mechanical.

### 2.2 New operations (T6)

Every method below: `await GetSessionAsync(repositoryPath)` → call `session.Query.<op>` →
emit a structured log line → return a typed DTO.

| Method | Operation label | Signature (abridged) |
|--------|-----------------|----------------------|
| `GetGraphAsync`             | `graph_get`           | `(string repo, GraphQueryFilters? filters, CancellationToken) → GraphSnapshot` |
| `GetNodeAsync`              | `node_get`            | `(string repo, string nodeId, CancellationToken) → NodeResult` |
| `GetIncomingRelationshipsAsync` | `relationships_in`  | `(string repo, string nodeId, GraphQueryFilters? filters, CancellationToken) → RelationshipListResult` |
| `GetOutgoingRelationshipsAsync` | `relationships_out` | `(string repo, string nodeId, GraphQueryFilters? filters, CancellationToken) → RelationshipListResult` |
| `GetDependentsAsync`        | `dependents_get`      | `(string repo, string symbolOrNodeId, CancellationToken) → NodeSetResult` |
| `ExpandNodeAsync`           | `graph_expand`        | `(string repo, string nodeId, int depth = 2, GraphQueryFilters? filters, CancellationToken) → ExpandResult` |
| `FindRelationshipPathAsync` | `path_find`           | `(string repo, string fromId, string toId, GraphQueryFilters? filters, int maxDepth = 3, CancellationToken) → PathResult` |
| `GetRelationshipEvidenceAsync` † | `relationship_evidence_get` | `(string repo, string relationshipId, CancellationToken) → GraphEvidence?` |

† Added in the ACE-DC-001 follow-up slice (review finding m-3) — see §2.4.

Argument rules:

- `repositoryPath` — required; whitespace and relative paths rejected with
  `ArgumentException` → MCP maps to `invalid_argument`, CLI to a clean `ace error: ...`.
- `nodeId` / `fromId` / `toId` — required for the relevant operation. **Exact-match** node
  ids. Unknown ids produce typed empties (`Found=false` / empty lists), never exceptions.
- `symbolOrNodeId` (`GetDependentsAsync`) — accepts either; resolution order: exact node id
  first, then `ICodeGraph.FindNodesByName(trimmed).FirstOrDefault()?.Id` (mirrors the
  existing `GetDependenciesAsync` ergonomics).
- `depth` / `maxDepth` — must be ≥ 0; out-of-range produces `ArgumentOutOfRangeException`.
- `filters` — `null` is equivalent to an empty `GraphQueryFilters` (no filter).
- `relationshipId` (`GetRelationshipEvidenceAsync`) — required; whitespace rejected with
  `ArgumentException`. An **unknown** id returns `null` (typed empty), never an exception.

### 2.3 `AceStatus` extensions (NFR-13)

The status DTO gained three additive fields:

```
string? GraphId              // "g_<hex16>", populated once the snapshot is constructed
string? RepositoryRevision   // git sha OR "ch:<hash>" OR "unknown" — never empty (ADR-006)
int     SchemaVersion        // GraphSchema.CurrentVersion
```

These are observable through `ace status --json` and `ace_status` (MCP).

### 2.4 Relationship-evidence read (additive, m-3 follow-up slice)

`GraphEvidence` (REQ-DC001-16) was specified as a read-model but not reachable from any
production path. It is now wired **purely additively** — no existing DTO shape, field name
or JSON payload is touched (ADR-001 wire-freeze honoured):

```csharp
Task<GraphEvidence?> GetRelationshipEvidenceAsync(
    string repositoryPath, string relationshipId, CancellationToken cancellationToken = default)
```

- Composition: `RelationshipVocabulary.ToEvidence(GraphEdge edge, GraphNode source, GraphNode target)`
  maps an edge + its endpoint nodes onto the record. `RelationshipId` prefers the annotated
  `edge.RelationshipId`, falling back to `RelationshipGraph.ComputeRelationshipId(source, type, target)`
  (ADR-003), so the projection is deterministic.
- Resolution: `GraphQueryService.GetRelationshipEvidence(relationshipId)` scans
  `RelationshipGraph.OutgoingIndex` (the deduplicated annotated edge index) for the matching
  `RelationshipId`, ordinal comparison; returns `null` when absent. Read-only — it does not
  mutate the snapshot.
- Facade behaviour: `await GetSessionAsync(repositoryPath)` → `session.Query.GetRelationshipEvidence(...)`
  → structured log `ACE relationship_evidence_get repository=… durationMs=… relationship=… found=…`
  → `GraphEvidence?`. Unknown ids yield `null` (typed empty, contract-consistent with
  `node_get`); blank ids raise `ArgumentException`.
- **Adapter exposure:** facade-only in this slice. No `ace_relationship_evidence_get` MCP tool
  and no CLI verb were added, so §3 and §4 are unchanged and the adapter tool lists
  (`plugin/**/repository-context/SKILL.md`) remain accurate.

## 3. MCP server — `src/Ace.Mcp.Server/Tools/GraphTools.cs`

### 3.1 Existing tools (retained unchanged)

`ace_dependencies_get` · `ace_graph_build` · `ace_graph_query`.

### 3.2 New tools (T6)

All new tools follow `[McpServerTool(Name = "ace_...")] [Description(...)]`, accept
`repositoryPath` first, and return a JSON string via `ToolInvoker.ExecuteAsync`.

#### `ace_graph_get`

| Parameter | Type | Required | Notes |
|-----------|------|----------|-------|
| `repositoryPath` | string | yes | Absolute path. |
| `project` | string | no | Project name filter. |
| `nodeTypes` | string[] | no | `NodeType` names (case-insensitive). |
| `relationshipTypes` | string[] | no | `EdgeType` names (case-insensitive). |

Returns: `GraphSnapshot` JSON — `{metadata, nodes[], edges[]}`.

#### `ace_node_get`

| Parameter | Type | Required |
|-----------|------|----------|
| `repositoryPath` | string | yes |
| `nodeId` | string | yes |

Returns: `NodeResult` — `{found, node|null}`. **NotFound is a typed empty**, not an error.

#### `ace_relationships_get`

| Parameter | Type | Required | Notes |
|-----------|------|----------|-------|
| `repositoryPath` | string | yes | |
| `nodeId` | string | yes | |
| `direction` | string | no | `Incoming` · `Outgoing` · `Both` (default `Both`). |
| `relationshipTypes` | string[] | no | |

Returns: `RelationshipListResult` — `{relationships[], truncated}`. For `Both`, the
relationships array is the concatenation of incoming (sorted by `RelationshipId`) then
outgoing (sorted by `RelationshipId`); `truncated` is the OR of both halves.

#### `ace_graph_expand`

| Parameter | Type | Required | Notes |
|-----------|------|----------|-------|
| `repositoryPath` | string | yes | |
| `nodeId` | string | yes | |
| `depth` | int? | no | Default 2. |
| `relationshipTypes` | string[] | no | |
| `project` | string | no | |

Returns: `ExpandResult` — `{nodes[], edges[], depthReached, truncated}`.

#### `ace_relationship_path_find`

| Parameter | Type | Required | Notes |
|-----------|------|----------|-------|
| `repositoryPath` | string | yes | |
| `fromId` | string | yes | |
| `toId` | string | yes | |
| `relationshipTypes` | string[] | no | |
| `maxDepth` | int? | no | Default 3. |

Returns: `PathResult` — `{found, nodeIds[], relationships[], truncated}`. Single shortest
path only (Q3 / ADR-007).

### 3.3 Validation and errors

- Unknown `nodeTypes` / `relationshipTypes` / `direction` values: the tool raises
  `ArgumentException` with the full set of valid names → serialised as
  `{"error":{"code":"invalid_argument","message":"Unknown ... 'foo'. Valid values: ..."}}`.
- A non-existent repository root: `DirectoryNotFoundException` → `repository_not_found`.
- An escaping `repositoryPath`: handled upstream by `ToolInvoker.NormalizeRepositoryPath`
  and `PathGuard` → `path_security`.

## 4. CLI — `src/Ace.Cli/Program.cs`

### 4.1 Existing verbs (retained)

`init` · `index` · `status` · `analyze` · `impact` · `graph query` · `context` ·
`tests` · `regression`.

### 4.2 New verbs (T6)

Every new verb supports `--json` (prints the raw camelCase DTO exactly as the MCP tool
returns it). Without `--json`, a human-friendly layout is printed.

#### `ace graph get <path> [--project] [--node-type …] [--relationship-type …] [--json]`

Calls `GetGraphAsync`. Human layout prints metadata + counts; `--json` prints
`GraphSnapshot`.

#### `ace graph expand <path> <nodeId> [--depth N] [--relationship-type …] [--project] [--json]`

Calls `ExpandNodeAsync` (parent `path` argument is inherited from the `graph` command).

#### `ace node get <path> <nodeId> [--json]`

Calls `GetNodeAsync`. Not-found renders as `Node not found: <id>` on stdout (exit 0;
this mirrors the typed-empty contract).

#### `ace relationship list <path> <nodeId> [--direction both|incoming|outgoing] [--relationship-type …] [--json]`

Calls `GetIncomingRelationshipsAsync` and/or `GetOutgoingRelationshipsAsync` per the
direction flag, concatenating results into a single `RelationshipListResult`.

#### `ace relationship path <path> <fromId> <toId> [--max-depth N] [--relationship-type …] [--json]`

Calls `FindRelationshipPathAsync`. When `Found=false`, prints
`No path found between '<from>' and '<to>' within depth <N>.` (exit 0).

### 4.3 Exit codes

- `0` — operation completed (including the typed-empty `Node not found` and
  `No path found` outcomes; this matches the MCP contract).
- `1` — `ace error: <message>` printed on stderr (invalid filter value, missing
  directory, path-escape, etc.). The CLI never produces a stack trace on stdout.

## 5. Filter and enum reference

| Dimension | Field name (CLI/MCP) | Type | Accepted values |
|-----------|----------------------|------|-----------------|
| Node type | `--node-type` / `nodeTypes[]` | enum | `Project`, `Namespace`, `Type`, `Method`, `Field`, `Property`, `Interface`, `Enum`, `File` |
| Relationship type | `--relationship-type` / `relationshipTypes[]` | enum | `Contains`, `References`, `Calls`, `Implements`, `Inherits`, `DependsOn`, `Uses`, `Tests`, `Exposes`, `Configures`, `Reads`, `Writes` |
| Direction | `--direction` / `direction` | enum | `both`, `incoming`, `outgoing` (CLI also accepts `in`, `out`) |
| Project | `--project` / `project` | string | Exact project name (case-insensitive match against `GraphNode.Project`). |

Enum parsing is case-insensitive; the resulting DTO/JSON always serialises in the
canonical PascalCase form via `AceJson.Options`.

## 6. Determinism and idempotency

- Repeated calls without changes to the repository produce **byte-equal** JSON output (only
  `builtAtUtc` may differ across rebuilds; per-snapshot fields like `graphId` are
  content-addressed and stable, ADR-003).
- The MCP layer does not introduce random ids, timestamps or ordering surprises: edges
  inside every list are sorted by `RelationshipId`; nodes are sorted by `Id`.
- **Follow-up slice (N-1):** when every freshness gate passes, `LoadSession` reuses the
  persisted aggregate instead of re-running `RelationshipGraph.Create`, so
  `metadata.builtAtUtc` on a cache-miss load now reports the **persisted build timestamp**
  rather than the load timestamp. This makes repeated loads byte-stable (strictly more
  deterministic); `graphId`, `repositoryRevision`, `schemaVersion`, node/edge sets and all
  query results are unchanged, and no additional `graph.json` write occurs. Rebuild paths
  (first build, schema/analyzer/revision mismatch, changed files) still stamp a fresh
  `builtAtUtc`.

## 7. Versioning

- **API contract version:** unchanged — `ACE v1` (facade), `ACE MCP v1` (server).
- **Follow-up slice (m-3):** `GetRelationshipEvidenceAsync` is an *additive* facade read — it
  introduces no new DTO, renames no wire field and adds no MCP tool/CLI verb, so both contract
  versions above are unchanged.
- **Graph schema version:** `GraphSchema.CurrentVersion = 1` (ADR-004). A breaking change to
  the persisted `graph.json` shape increments this value; loaders treat a major mismatch as
  absent → rebuild. See `docs/ACE-DC001-persistence-strategy.md`.
