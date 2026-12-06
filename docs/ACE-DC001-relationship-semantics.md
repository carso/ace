---
artifact:        documentation
featureId:       ACE-DC-001
title:           Relationship Semantics
traceability:    [REQ-DC001-13, REQ-DC001-15, REQ-DC001-16, REQ-DC001-30, REQ-DC001-31, ADR-001, ADR-007]
status:          shipped-with-T8
---

# ACE-DC001 — Relationship Semantics

Every edge in a `RelationshipGraph` is a typed **relationship** between two nodes.
This document is the normative dictionary of relationship meanings, direction, evidence and
filter rules. It supersedes any ad-hoc reading of `EdgeType` member names.

> **Terminology note (ADR-001):** *RelationshipType* is a code-level alias of the existing
> `EdgeType` enum. No new enum was introduced and the wire/JSON values are unchanged; only
> the human-facing documentation and MCP/CLI parameter names adopt the term
> "relationship". See `src/Ace.Core/Graph/RelationshipVocabulary.cs`.

## 1. `EdgeType` (relationship type) vocabulary

| Value        | Meaning (source → target)                                                              | Forms a dependency? | Typical `Confidence` |
|--------------|------------------------------------------------------------------------------------------|----------------------|-----------------------|
| `Contains`   | Structural containment (project→namespace, namespace→type, type→member).                | No                   | `Observed`            |
| `References` | A type/member refers to another type by name (field type, parameter, return, using).    | **Yes**              | `Observed` / `Calculated` |
| `Calls`      | A method invokes another method.                                                          | **Yes**              | `Observed`            |
| `Implements` | A type implements an interface.                                                           | **Yes**              | `Observed`            |
| `Inherits`   | A type derives from a base type.                                                          | **Yes**              | `Observed`            |
| `DependsOn`  | A project depends on another project (project-reference).                                 | **Yes**              | `Calculated`          |
| `Uses`       | A generic use relation not captured by `Calls`/`References` (e.g. attribute usage).       | **Yes**              | `Calculated` / `Inferred` |
| `Tests`      | A test type/method exercises a production target.                                         | No                   | `Observed`            |
| `Exposes`    | A surface (controller/endpoint/public API) exposes a type/method.                         | No                   | `Calculated`          |
| `Configures` | A configuration artefact (json, options graph) configures a type.                         | No                   | `Calculated`          |
| `Reads`      | Data-flow read access to a member/field.                                                  | No                   | `Inferred`            |
| `Writes`     | Data-flow write access to a member/field.                                                 | No                   | `Inferred`            |

The six bold-flagged rows (`References`, `Calls`, `Implements`, `Inherits`, `DependsOn`,
`Uses`) form `GraphQueryService.DependencyEdgeTypes` — the **canonical dependency set** used
by `GetDependencies` and `GetDependents` (Q4 / ADR-007). The set is reused verbatim from the
pre-existing `AceEngineFacade.GetDependenciesAsync` implementation so the new query path
and the legacy one agree.

## 2. Direction semantics

Every relationship is **directed** from `SourceId` → `TargetId`. Query semantics:

| Operation                  | Direction walked | Notes |
|----------------------------|------------------|-------|
| `GetOutgoingRelationships` | matches edges where `SourceId == nodeId` | "what this node points to" |
| `GetIncomingRelationships` | matches edges where `TargetId == nodeId` | "what points at this node" |
| `GetDependencies(nodeId)`  | outgoing, filtered by §1 dependency set  | direct dependencies at depth 1; transitive at depth N |
| `GetDependents(nodeId)`    | incoming, filtered by §1 dependency set  | dual of dependencies |
| `ExpandNode(nodeId, depth)`| **undirected** within the depth budget   | returns the induced sub-graph (nodes + edges between them) |
| `FindRelationshipPath(a,b)`| **undirected**                         | shortest simple path (Q3 / ADR-007) |

> `ExpandNode` and `FindRelationshipPath` deliberately traverse **both directions** so users
> can navigate the graph without first reasoning about edge polarity. Dependency queries
> remain directional because "this depends on X" and "X depends on this" are different
> answers.

## 3. Discovery method (confidence) — REQ-DC001-15

The domain concept **DiscoveryMethod** is satisfied by the existing
`Confidence` enum on `GraphEdge`:

| Value         | Meaning                                                       |
|---------------|---------------------------------------------------------------|
| `Observed`    | Directly present in source (e.g. a call site was parsed).     |
| `Calculated`  | Derived deterministically from observed facts (e.g. project reference from csproj). |
| `Inferred`    | Heuristically imputed (e.g. data-flow reads/writes).          |

`RelationshipVocabulary.DiscoveryMethodOf(edge)` exposes the alias. **No `Manual` member was
added** in this feature (design §9 deferral). A future hand-authored-edge capability would
require a superseding ADR.

`ConfidenceScore` (a `double` in `[0,1]`) is retained for renderer-independent ranking
("how sure are we"). It is **never interpreted as a numeric edge weight**; see ADR-005.

## 4. Evidence — REQ-DC001-16

`GraphEvidence` is a **read-model** composed of existing `GraphEdge` fields:

```
record GraphEvidence(
    string RelationshipId,
    string SourceId,
    string TargetId,
    EdgeType Relationship,
    Confidence DiscoveryMethod,
    double ConfidenceScore,
    string? Evidence,
    string? Location,
    string? Analyzer);
```

| Field             | Source on `GraphEdge` | Notes |
|--------------------|------------------------|-------|
| `RelationshipId`   | computed/annotated     | see `docs/ACE-DC001-node-edge-conventions.md` §4 |
| `Evidence`         | `edge.Evidence`        | Human-readable explanation (e.g. `"call in src/Order/OrderService.cs:42"`). Nullable on inferred edges. |
| `Location`         | `edge.Location`        | **File path** the relationship was observed at — not a coordinate. Nullable. |
| `Analyzer`         | (composed)             | The analyzer that produced the edge; equals `RepositoryIndex.CurrentAnalyzerVersion` for analyser-emitted edges. |

`ImpactEngine.TraceEvidence` continues to read `GraphEdge` directly (unchanged, REQ-DC001-16
AC). Every operation in the new query surface emits `GraphEdgeView` records that carry the
same `RelationshipId` + `Evidence` + `Location` triple, so an MCP/CLI consumer can always
trace a returned relationship back to its source.

## 5. Filtering rules (REQ-DC001-31)

Every list-returning query operation accepts an optional
`GraphQueryFilters(NodeTypes?, RelationshipTypes?, Project?)`:

- **Null or empty means "no filter"** for that dimension.
- Filters combine with **AND** semantics: a relationship is included only when **all**
  supplied dimensions match.
- `RelationshipTypes` is matched against `GraphEdge.Type` (the alias `EdgeType`).
- `NodeTypes` is matched against `GraphNode.Type` for *returned nodes*; edges are then
  further narrowed to the **induced set** (only edges whose endpoints survived).
- `Project` is matched case-insensitively against `GraphNode.Project` for *returned nodes*;
  edges are then narrowed to the induced set between them.
- A filter that names an unknown enum value is rejected at the adapter edge with
  `invalid_argument` (CLI: `CliException`; MCP: structured error envelope). See
  `docs/ACE-DC001-api-contracts.md` §5.

## 6. Traversal caps and truncation (REQ-DC001-32)

The query service is **bounded** and signals bounds explicitly. There is no silent
"partial result that looks complete":

| Cap         | Default | Effect when hit |
|-------------|---------|------------------|
| `maxDepth`  | per-op (`ExpandNode` default 2; `FindRelationshipPath` default 3) | BFS stops at the boundary; `DepthReached` reflects actual depth walked. |
| `maxVisits` | 10 000  | BFS terminates immediately on the budget; result sets are returned and **`Truncated=true`** is set. |

`Truncated` is a first-class field on every list-shaped result DTO
(`RelationshipListResult`, `NodeSetResult`, `ExpandResult`, `PathResult`). Adapters **must**
surface it (CLI prints ` [truncated]`; MCP returns it in the JSON body). A caller seeing
`Truncated=true` cannot conclude the traversal found everything reachable within depth.

## 7. Path-finding semantics (Q3 / ADR-007)

`FindRelationshipPath(fromId, toId, filters?, maxDepth?, maxVisits?)` returns the
**single shortest path** by parent-tracking BFS over the snapshot's edge index:

- **Undirected**: every edge is traversed in either direction.
- **Simple**: a node is visited at most once; the returned chain has no repeats.
- **Shortest in hop count**: BFS guarantees the first time `toId` is reached it is via a
  minimum-hop path. Ties are broken by the order edges are encountered (sorted by
  `RelationshipId`), which makes the result deterministic across runs (REQ-DC001-21).
- **Empty edge chain when `fromId == toId`**: returned as `PathResult(Found=true, [nodeId],
  [], Truncated=false)`.
- **`maxDepth == 0`** with distinct endpoints: returns `PathResult(Found=false, [], [],
  false)`. There is no special "self-distance 0" exception beyond the same-node case.
- **Unreachable within caps**: returns `PathResult(Found=false, [], [], Truncated)`
  (typed empty, REQ-DC001-30 AC7). The caller distinguishes "no path" from "path beyond
  depth" via the `Truncated` flag.
- **k-shortest paths / all-pairs**: out of scope (deferred to a superseding ADR).

## 8. Read-only guarantee (REQ-DC001-33)

`GraphQueryService` is stateless with respect to the graph. It holds no mutable references
to the snapshot beyond its constructor-injected `RelationshipGraph`, and every result DTO is
composed of read-only collections or value-typed records. Node and edge objects returned
inside views are **structurally equal but referentially projected** (`GraphNodeView` /
`GraphEdgeView`) so the snapshot cannot be mutated through the result.

`GraphQueryServiceTests` asserts node/edge counts and reference equality of the underlying
graph collections before and after every operation.

## 9. Backward-compatibility notes

- No existing wire value, enum ordinal or serialized string was modified.
- The legacy MCP tools (`ace_graph_query`, `ace_graph_build`, `ace_dependencies_get`) and the
  legacy CLI verbs (`graph query`, `status`, `index`) continue to use the pre-DC-001 code
  paths. The new tools (`ace_graph_get`, `ace_node_get`, `ace_relationships_get`,
  `ace_graph_expand`, `ace_relationship_path_find`) and new CLI verbs
  (`graph get|expand`, `node get`, `relationship list|path`) sit alongside them. See
  `docs/ACE-DC001-api-contracts.md` for the full surface.
