---
artifact:        documentation
featureId:       ACE-DC-001
title:           Graph Domain Model
traceability:    [REQ-DC001-10, REQ-DC001-11, REQ-DC001-12, REQ-DC001-13, REQ-DC001-14, REQ-DC001-17, REQ-DC001-20, ADR-001, ADR-002, ADR-003]
status:          shipped-with-T8
---

# ACE-DC001 — Graph Domain Model

This document describes the domain model introduced by **ACE-DC-001 Relationship Graph
Engine Foundation**. The model is additive: every existing type
(`GraphNode`, `GraphEdge`, `NodeType`, `EdgeType`, `ICodeGraph`, `InMemoryCodeGraph`,
`GraphBuilder`) keeps its wire shape, member names and behaviour. See `docs/ACE-DC001-node-edge-conventions.md`
for identifier rules and `docs/ACE-DC001-persistence-strategy.md` for the persisted schema.

## 1. Aggregate — `RelationshipGraph`

`src/Ace.Core/Graph/RelationshipGraph.cs` introduces a **named, immutable snapshot
aggregate** that *wraps* (does not replace) an `ICodeGraph` (ADR-002). The aggregate owns:

| Concern                | Field / property                | Notes |
|------------------------|----------------------------------|-------|
| Identity               | `GraphId` (`g_<hex16>`)          | Content-addressed over the sorted node-id set and relationship-id set (ADR-003). Reproducible across two builds of an unchanged repository; changes the moment structure changes. |
| Provenance             | `Metadata : GraphMetadata`       | Repository root, revision, analyzer, schema, build timestamp, node/edge counts. See §3. |
| Underlying graph       | `UnderlyingGraph : ICodeGraph`   | Handed unchanged to `ImpactEngine`, `RiskEngine`, `RegressionEngine`, `ArchitectureEngine`, `ContextEngine` (ADR-002, REQ-DC001-02). Engines never see `RelationshipGraph`. |
| Indexed edges          | `OutgoingOf(nodeId)`, `IncomingOf(nodeId)` | Built once in the constructor; every read is `O(deg(nodeId))`. Each `GraphEdge` in the index carries a stable `RelationshipId` (see §4). |

### Construction and the referential-integrity gate

```
RelationshipGraph.Create(ICodeGraph graph, GraphMetadata metadata)
```

The factory:

1. Collects the set of node ids present in `graph`.
2. For every edge, computes its `RelationshipId` (if missing) and **rejects** edges whose
   `SourceId` or `TargetId` is not in the node set. Offenders are aggregated and surfaced
   as `GraphIntegrityException` with the offending ids in `OffendingRelationships`
   (REQ-DC001-20c).
3. Builds the by-source / by-target indexes of **id-annotated copies** of the edges
   (`edge with { RelationshipId = rid }`). The original `ICodeGraph` edges are not mutated,
   so engine reads remain byte-identical to the pre-feature behaviour.
4. Computes `GraphId` and recomposes `Metadata` with the final counts.

`GraphIntegrityException : InvalidOperationException` is the only new exception type in the
domain. At the seam, `ToolInvoker.ExecuteAsync` converts it into the standard
`{"error":{"code":"internal_error","message":...}}` envelope — there is **no new wire error
type** (REQ-DC001-51).

## 2. Vocabulary

The relationship-graph feature **does not introduce new enums** (ADR-001). The wire
vocabularies `NodeType` and `EdgeType` (in `Models/GraphModel.cs`) are unchanged; serialized
strings, ordinal values and round-trip behaviour are identical.

**Spec-vocabulary mapping (ACE-DC-001 Task 2 → implementation, ADR-001 alias policy):**

| Spec name           | Implementation type                                  | Kind |
|---------------------|------------------------------------------------------|------|
| `GraphNode`         | `Models/GraphModel.cs::GraphNode` (extended with stable ids) | existing type, reused |
| `GraphEdge`         | `Models/GraphModel.cs::GraphEdge` (additive `RelationshipId?`) | existing type, extended |
| `RelationshipGraph` | `Graph/RelationshipGraph.cs`                          | new aggregate wrapping `ICodeGraph` (ADR-002) |
| `GraphMetadata`     | `Models/GraphMetadata.cs`                             | new record |
| `GraphNodeType`     | `Models/GraphModel.cs::NodeType` — intentional name mapping: the pre-existing `NodeType` enum is kept as the single source of truth; no second node-type enum is created (ADR-001, reuse constraint REQ-DC001-02). `RelationshipVocabulary.GraphNodeTypeAliasNote` records the alias. | alias of existing enum |
| `RelationshipType`  | `Models/GraphModel.cs::EdgeType` — alias only; MCP/CLI surfaces adopt the term (`relationshipTypes`, `--relationship-type`). `RelationshipVocabulary.RelationshipTypeAliasNote` records it. | alias of existing enum |
| `DiscoveryMethod`   | `Models/GraphModel.cs::Confidence` (`Observed`, `Calculated`, `Inferred`) via `RelationshipVocabulary.DiscoveryMethodOf(edge)`. | alias of existing enum |
| `GraphEvidence`     | `Graph/RelationshipVocabulary.cs::GraphEvidence` — composed by `RelationshipVocabulary.ToEvidence(edge, source, target)`, served by `GraphQueryService.GetRelationshipEvidence(relationshipId)` and `AceEngineFacade.GetRelationshipEvidenceAsync(repo, relationshipId)` (m-3 follow-up slice) | new read-model DTO, wired |

Two code-level aliases are
provided in `Graph/RelationshipVocabulary.cs` for terminology clarity:

- **RelationshipType** ≡ `EdgeType` (same enum, same serialized strings; alias only — see
  `RelationshipVocabulary.RelationshipTypeAliasNote`).
- **DiscoveryMethod** ≡ `Confidence` enum already carried by `GraphEdge`
  (`Observed`, `Calculated`, `Inferred`). `RelationshipVocabulary.DiscoveryMethodOf(edge)`
  returns it; no new field is persisted. A future `Confidence.Manual` member is **deferred**
  (no hand-authored edges are introduced in this feature — see design §9).

`GraphEvidence` is a read-model DTO composed of existing `GraphEdge` fields; the
`ImpactEngine.TraceEvidence` path continues to read `GraphEdge` directly (REQ-DC001-16 AC).

> **Follow-up slice (review finding m-3).** `GraphEvidence` was declared but had no production
> consumer — a dead type against a spec requirement. It is now reachable through exactly one
> additive path: `RelationshipVocabulary.ToEvidence(GraphEdge, GraphNode, GraphNode)` is the
> single composition point (pure projection: `RelationshipId` = annotated `edge.RelationshipId`
> when present, else `RelationshipGraph.ComputeRelationshipId(source, type, target)`; every other
> field copied from the edge), consumed by `GraphQueryService.GetRelationshipEvidence` (operation
> 9) and surfaced by `AceEngineFacade.GetRelationshipEvidenceAsync`. No persisted field, model
> type or wire name was added or renamed (ADR-001, ADR-003 unchanged); the projection is
> deterministic and read-only.

## 3. `GraphMetadata` (REQ-DC001-12)

```
record GraphMetadata {
    string GraphId              // content-addressed (ADR-003), never empty after Create
    string RepositoryRoot       // canonical full path
    string RepositoryRevision   // git HEAD sha OR "ch:<hash>" OR "unknown" — never empty (ADR-006)
    string AnalyzerVersion      // matches RepositoryIndex.CurrentAnalyzerVersion
    int    SchemaVersion        // GraphSchema.CurrentVersion (= 1 at the time of writing)
    DateTime BuiltAtUtc
    int    NodeCount
    int    EdgeCount
}
```

`GraphSchema.CurrentVersion` is the persisted-schema compatibility gate (ADR-004). A future
breaking change to the persisted `graph.json` shape increments this value; loaders compare
`metadata.schemaVersion` against it and treat a mismatching graph as absent → rebuild.

`RepositoryRevision` is computed once per session load and is the linchpin of ADR-006
("never-empty revision"). Resolution order at the facade seam:

1. **git HEAD sha** — `IGitService.GetHeadCommitAsync(root)`, used only when
   `AceOptions.EnableGitAnalysis` is true and git is available.
2. **Content hash** — `ch:` + `Hex(sha256(sorted "relPath:fileHash" pairs from
   RepositoryIndex))[0..16]`. Deterministic for an unchanged file set; changes the moment a
   file's content hash changes.
3. **`unknown`** — last resort when no indexed files exist yet.

## 4. `RelationshipId` (REQ-DC001-17, ADR-003)

Every edge in a `RelationshipGraph` carries a deterministic, reproducible identifier:

```
rel_ + Hex(sha256(sourceId + "\u001f" + (int)type + "\u001f" + targetId))[0..16]
```

- 16 hex characters ≈ 64 bits of SHA-256 — sufficient for collision-free local-repo identity.
- The unit-separator `\u001f` between fields prevents boundary collisions (e.g. `ab | c` vs
  `a | bc`).
- Same `(source, type, target)` triple → same id across builds; different triple → different
  id. Ids are pure functions of inputs, so persisted output is byte-stable modulo
  `BuiltAtUtc` (REQ-DC001-21, NFR-01).

`GraphEdge.RelationshipId` is an `init` property in the underlying record (additive — every
existing `new GraphEdge{ … }` site still compiles). When it is `null` (legacy/in-memory edges
constructed before this feature), `RelationshipGraph` recomputes it on demand and persists
the annotated copy.

## 5. Snapshot DTOs (renderer-neutral, ADR-005)

`Models/GraphSnapshot.cs` defines the **public read shapes** for every query response:

```
GraphNodeView(Id, Type, Name, Project, FilePath)
GraphEdgeView(RelationshipId, SourceId, TargetId, Relationship, DiscoveryMethod,
              ConfidenceScore, Evidence, Location)
GraphSnapshot(Metadata, Nodes, Edges)
NodeResult(Found, Node?)
RelationshipListResult(Relationships, Truncated)
NodeSetResult(Nodes, Truncated)
ExpandResult(Nodes, Edges, DepthReached, Truncated)
PathResult(Found, NodeIds, Relationships, Truncated)
GraphQueryFilters(NodeTypes?, RelationshipTypes?, Project?)
```

**Renderer neutrality is contract-guaranteed** (REQ-DC001-52). No DTO above may carry a
property named `x`, `y`, `position`, `layout`, `colour`, `color`, `fill`, `stroke`, `size`,
`weight`, `renderer`, `visual`, `glyph`, `shape`, `style`, or `theme` (case-insensitive).
`VisualizationNeutralityTests.cs` enforces this via reflection over every new DTO type. See
`docs/ACE-DC001-visualization-integration.md` for the consumption contract a renderer must
satisfy.

## 6. Query service

`Graph/GraphQueryService.cs` is the single seam through which every T6 API operation flows.
It is **stateless** and read-only; queries never mutate the underlying graph or the indexes
(REQ-DC001-33). See `docs/ACE-DC001-api-contracts.md` for the eight operations, their
filters, traversal caps and truncation semantics.

## 7. What is *not* in the domain model

The following are explicitly out of scope for ACE-DC-001 (design §2.2, §9):

- **Visualization concerns.** No layout, position, style, colour, glyph, renderer or theme
  concept exists anywhere in `RelationshipGraph`, the snapshot DTOs or the persisted schema.
- **Numeric edge weight.** `weight` is a banned property name in every DTO; no per-edge
  importance number is produced this feature.
- **All-paths / k-shortest path.** `FindRelationshipPath` returns the **single** shortest
  path (Q3 / ADR-007). Enumerations beyond that are deferred to a superseding ADR.
- **Historical graph archives.** Only one `graph.json` is kept per repository; no
  `graph-<rev>.json`, no `.bak`, no temporal queries.
- **Hand-authored edges.** No `Confidence.Manual` member is added; `RelationshipGraph` is
  always derived from analysis, never edited in place.

## 8. File inventory (Phase A + T6)

| Path                                                  | Role |
|--------------------------------------------------------|------|
| `src/Ace.Core/Models/GraphMetadata.cs`                  | Identity + provenance record + `GraphSchema` holder. |
| `src/Ace.Core/Models/GraphSnapshot.cs`                  | Renderer-neutral DTOs + filter/result records. |
| `src/Ace.Core/Graph/RelationshipGraph.cs`               | Aggregate + `GraphBuildRequest` + RI gate + id computation. |
| `src/Ace.Core/Graph/GraphIntegrityException.cs`         | RI-gate exception. |
| `src/Ace.Core/Graph/RelationshipVocabulary.cs`          | Alias helpers (RelationshipType, DiscoveryMethod) + `ToEvidence` composition of the `GraphEvidence` read-model. |
| `src/Ace.Core/Graph/GraphQueryService.cs`               | Nine read operations (incl. `GetRelationshipEvidence`). |
| `src/Ace.Core/Graph/GraphBuilder.cs` (`BuildSnapshot`)  | Snapshot factory; existing `Build` untouched. |
| `src/Ace.Core/Graph/JsonGraphStore.cs`                  | Additive `metadata` block, snapshot overloads, staleness gates. |
| `src/Ace.Core/Services/AceEngineFacade.cs`              | Seven new graph operations + `GetRelationshipEvidenceAsync` + content-hash fallback wiring. |
