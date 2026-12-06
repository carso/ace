---
artifact:        documentation
featureId:       ACE-DC-001
title:           Visualization Integration Contract
traceability:    [REQ-DC001-52, REQ-DC001-53, REQ-DC001-62, NFR-02, NFR-22, ADR-005]
status:          shipped-with-T8
---

# ACE-DC001 — Visualization Integration Contract

ACE-DC-001 ships a **data-only** relationship-graph engine. It does not depend on, bundle,
recommend or produce any visualization package (REQ-DC001-22, -62, NFR-02). This document
defines the **consumption contract** between the ACE snapshot API and a future renderer so a
downstream team can build one without changing ACE.

## 1. Principles

1. **Renderer-neutral.** ACE exposes structural facts (identity, topology, types, evidence,
   confidence) — never visual concerns. All layout, position, colour, styling, animation,
   zoom, hit-testing and selection are the renderer's responsibility.
2. **Cache-friendly.** The stable identifiers (`GraphId`, `RelationshipId`, node `Id`) let a
   renderer diff two snapshots and cache layout work across rebuilds.
3. **Additive evolution.** New renderer requirements are met by adding fields to the DTOs,
   never by changing or removing existing ones. Visual properties are *never* added to ACE
   DTOs; the renderer composes them from the data present.

## 2. Renderer-neutrality guarantees (enforced)

Two test classes enforce this contract at the engine layer:

- `VisualizationNeutralityTests` (reflection over every new DTO type) — asserts that **no
  public property** of any snapshot/result DTO is named (case-insensitive) one of:

  ```
  x · y · position · layout · colour · color · fill · stroke · size · weight ·
  renderer · visual · glyph · shape · style · theme
  ```

- `NoVisualizationDependencyTests` (grep over `*.csproj`, `Directory.Packages.props`,
  `Graph/**.cs`, `Models/GraphModel.cs`) — asserts that **no** visualization package or
  token is referenced inside the ACE build graph.

A future PR that adds such a property, package or token **will fail the test suite**.

## 3. Public consumption surface

The renderer must consume only the DTOs declared in
`src/Ace.Core/Models/GraphSnapshot.cs` and `src/Ace.Core/Models/GraphMetadata.cs`. They are
serialised via `AceJson.Options` (camelCase, enums as strings, nulls omitted):

```
record GraphMetadata(
    string GraphId,
    string RepositoryRoot,
    string RepositoryRevision,
    string AnalyzerVersion,
    int    SchemaVersion,
    DateTime BuiltAtUtc,
    int    NodeCount,
    int    EdgeCount);

record GraphNodeView(string Id, NodeType Type, string Name, string? Project, string? FilePath);

record GraphEdgeView(
    string     RelationshipId,   // stable id, see §5
    string     SourceId,
    string     TargetId,
    EdgeType   Relationship,     // alias of EdgeType (ADR-001)
    Confidence DiscoveryMethod,  // Observed | Calculated | Inferred
    double     ConfidenceScore,  // 0..1
    string?    Evidence,
    string?    Location);        // file path, NOT a coordinate

record GraphSnapshot(GraphMetadata Metadata, IReadOnlyList<GraphNodeView> Nodes, IReadOnlyList<GraphEdgeView> Edges);
```

### How to fetch a snapshot

| Surface          | Call                                                                 |
|------------------|----------------------------------------------------------------------|
| In-process (.NET)| `await facade.GetGraphAsync(repositoryPath, filters)`                |
| MCP              | tool `ace_graph_get` with `repositoryPath`, optional `project`, `nodeTypes[]`, `relationshipTypes[]` |
| CLI              | `ace graph get <path> [--project] [--node-type ...] [--relationship-type ...] --json` |

All three return the **same** `GraphSnapshot` JSON.

### Sub-graph delivery

Large repositories should not be re-rendered whole every frame. Use the scoped endpoints:

- `ace_graph_expand` / `ace graph expand <path> <nodeId> --depth N` → returns an
  `ExpandResult` (induced sub-graph around a seed node).
- `ace_relationship_path_find` / `ace relationship path <path> <fromId> <toId>` → returns a
  `PathResult` (a minimal edge chain between two nodes).
- `ace_relationships_get` / `ace relationship list <path> <nodeId> --direction …` → returns
  the incident-edge list for a single node.

These bounded operations let a renderer implement progressive disclosure (start small,
expand on demand) without ever fetching the full graph.

## 4. Mapping guidance (Cytoscape.js — first renderer, illustrative only)

> **Note.** This section is *consumer* guidance, not an ACE dependency. Cytoscape.js is used
> as the reference example named in the requirements; the same mapping applies to any other
> renderer that takes a node/edge model. **No renderer package is referenced, imported,
> versioned or shipped by ACE.**

Suggested mapping from an ACE snapshot to a Cytoscape `elements` array:

```
// Node mapping
GraphNodeView → {
  data: {
    id:    view.Id,           // stable across rebuilds (see §5)
    type:  view.Type,         // becomes a selector class (renderer's choice)
    name:  view.Name,
    project: view.Project,
    file:  view.FilePath,
  },
  classes: view.Type.toLowerCase(),
  // renderer computes `position`, `style`, `selected`, etc. — ACE supplies none
}

// Edge mapping
GraphEdgeView → {
  data: {
    id:     view.RelationshipId,   // stable across rebuilds
    source: view.SourceId,
    target: view.TargetId,
    type:   view.Relationship,     // selector class / edge style key
    confidence: view.ConfidenceScore,
    discovery:  view.DiscoveryMethod,
    evidence:   view.Evidence,
  },
  // renderer computes width/colour/curve from `type` / `confidence`
}
```

Rules the renderer must observe:

- **Do not** expect ACE to supply `position`, `layout`, or `style` — compute them client-side.
- **Do not** rely on JSON array ordering. Nodes are sorted by `Id`, edges by
  `RelationshipId`; any reordering across rebuilds is a legitimate ACE implementation
  change (see §5).
- **Do not** invent synthetic ids. Every node and edge already carries one.
- **Do** treat `Location` as a file path (may be `null` on synthetic or aggregated edges).

## 5. Caching and diff across rebuilds

The renderer's cache key is `GraphMetadata.GraphId` (content-addressed per ADR-003):

| Situation                                       | Expected renderer action |
|--------------------------------------------------|--------------------------|
| Same `GraphId` between two fetches                | Reuse cached layout; no re-render needed. |
| Same `GraphId`, new metadata timestamp only       | Same as above. `BuiltAtUtc` does not affect topology. |
| Different `GraphId`                               | Diff `RelationshipId` sets and `Id` sets to identify added/removed/changed elements; re-layout only the affected region. |
| Different `RepositoryRevision`                    | Treat the underlying graph as the same repository state (revision reflects the source tree, not the graph topology). Use only for provenance display, e.g. "Graph built at commit `7d8feb8`". |

Because `RelationshipId` is `rel_+Hex(sha256(source|type|target))[0..16]`
(see `docs/ACE-DC001-node-edge-conventions.md` §4), the **same edge triple receives the same
id across rebuilds**. Renaming a node breaks the id (correct — it is now a different
triple).

## 6. Future 3-D renderer (Three.js) consumption contract

The 3-D case is named in the requirements as a *future* extension (Q5). The contract is
**identical** to §4 — Three.js consumes the same `GraphSnapshot` JSON and derives its own
positions, materials and camera state. Specific notes:

- Node id → `Mesh.userData.id`. Edge id → line/curve `userData.relationshipId`.
- `NodeType` → material / geometry group; renderer's choice.
- `GraphMetadata.GraphId` → the renderer's scene cache key (same rule as Cytoscape).
- ACE supplies **no** `Vector3`, no `position`, no `scale` field. A reflection / grep guard
  test fails the build if a future PR introduces one.

If a 3-D renderer needs a semantic coordinate seed (e.g. initial positions from a prior
2-D layout), it should **persist those on the renderer side** keyed by `GraphId` — not ask
ACE to add visual fields.

## 7. Extensibility rules (what a future renderer change may add to ACE)

Allowed:

- **New DTO fields** carrying data semantics (e.g. `Owner`, `Deprecation`, `Visibility`).
- **New `EdgeType` members** for genuinely new relationship kinds (with an ADR).
- **New query operations** on `GraphQueryService` returning typed DTOs.

**Not** allowed:

- Any property named `x`, `y`, `position`, `layout`, `colour`, `color`, `fill`, `stroke`,
  `size`, `weight`, `renderer`, `visual`, `glyph`, `shape`, `style`, `theme` on a public
  DTO (REQ-DC001-52).
- Any reference from `Ace.Core`, `Ace.Mcp.Server`, `Ace.Cli` to a visualization package
  (Cytoscape.js, Three.js, D3, Graphviz, vis.js, etc.). The guard
  `NoVisualizationDependencyTests` blocks this at the build graph.
- Producing binary artefacts (images, GLB/GLTF, SVG) from ACE — visualization is always a
  separate consumer.

## 8. Contract location and versioning

- This document is versioned **with the engine** under `docs/` (Q5).
- A renderer is expected to pin against `GraphSchema.CurrentVersion` (persisted schema) and
  `AceStatus.ApiVersion` ("ACE v1"). Both are additive: minor field additions do not bump
  either value; a breaking change to the snapshot shape does.
