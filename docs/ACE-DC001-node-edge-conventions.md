---
artifact:        documentation
featureId:       ACE-DC-001
title:           Node and Edge Conventions
traceability:    [REQ-DC001-13, REQ-DC001-14, REQ-DC001-17, REQ-DC001-20, REQ-DC001-21, ADR-003]
status:          shipped-with-T8
---

# ACE-DC001 — Node and Edge Conventions

This document is the normative reference for the **shape** and **identity** of every node and
edge that enters a `RelationshipGraph`. It is derived directly from the implementation in
`src/Ace.Core/Graph/GraphBuilder.cs` and `src/Ace.Core/Graph/RelationshipGraph.cs`.

## 1. Node identifier (`GraphNode.Id`)

The node-id grammar is **unchanged by ACE-DC-001** (REQ-DC001-14). Every node id produced by
`GraphBuilder` (and therefore persisted in `.ace/graph.json`) follows this scheme:

```
{Project}:{Namespace.Type}[#Member][#n]
```

| Component       | Rule |
|-----------------|------|
| `Project`       | The owning csproj's `ProjectName`, or `unassigned` if no project covers the file. |
| `Namespace`     | The C# namespace, or `global` when none is declared. |
| `Type`          | The simple type name as authored in source. |
| `#Member`       | For member nodes (methods, fields, properties), the member name as authored. |
| `#n`            | A disambiguating integer suffix appended when two members share a name (e.g. overloads), starting at `2`. The first occurrence carries no suffix. |

Examples:

```
Customer.Services                                     # project node
Customer.Services:Customer.Services                   # namespace node
Customer.Services:Customer.Services.CustomerService   # type node
Customer.Services:Customer.Services.CustomerService#AddOrder         # member node (first)
Customer.Services:Customer.Services.CustomerService#AddOrder#2       # overload
unassigned                                            # synthetic root for orphaned files
```

### Stability properties

- **Uniqueness** — `GraphBuilder` maintains a node-id `HashSet` and uses
  `InMemoryCodeGraph.AddNode` (which `TryAdd`s). A duplicate id is a **no-op**: the first
  registration wins (REQ-DC001-20a).
- **Case sensitivity** — ids are **ordinal case-sensitive** throughout
  (`StringComparer.Ordinal`). The repository-root comparison used in path validation is
  case-insensitive on Windows; node ids are not.
- **Reproducibility** — two builds of an unchanged repository produce byte-identical node-id
  sets. Inputs to `GraphBuilder.Build` are sorted by relative path (`StringComparer.Ordinal`),
  so the iteration order — and therefore the `#n` disambiguation — is stable.

## 2. Node type vocabulary (`NodeType`)

`NodeType` is the enum declared in `src/Ace.Core/Models/GraphModel.cs`. The feature **does
not change its members, ordinals or serialized strings** (REQ-DC001-14). Values currently
emitted by `GraphBuilder`:

| Value       | Meaning                                          | Produced from |
|-------------|---------------------------------------------------|---------------|
| `Project`   | A csproj / package identity                       | `CsprojInfo.ProjectName` |
| `Namespace` | A C# namespace inside a project                   | `AnalyzedFile.Analysis.Types[*].Namespace` |
| `Type`      | A class / struct / interface / enum declaration   | `TypeAnalysis` |
| `Method`    | A method or constructor                           | `MethodAnalysis` |
| `Field`     | A field                                           | `FieldAnalysis` |
| `Property`  | A property                                        | `PropertyAnalysis` |
| `Interface` | A type whose kind is interface                    | `TypeAnalysis` |
| `Enum`      | A type whose kind is enum                         | `TypeAnalysis` |
| `File`      | A source file node (when referenced directly)     | `AnalyzedFile.RelativePath` |

The persisted `nodes[].type` field carries these strings verbatim (camelCase enum converter
via `AceJson.Options`).

## 3. Edge shape (`GraphEdge`)

```
record GraphEdge {
    string SourceId
    string TargetId
    EdgeType Type
    Confidence Confidence        // aliased to DiscoveryMethod (RelationshipVocabulary)
    double   ConfidenceScore     // 0..1
    string?  Evidence            // human-readable explanation, nullable on inferred edges
    string?  Location            // file path the relationship was observed at; nullable
    string?  RelationshipId      // NEW (additive, REQ-DC001-17): see §4
}
```

`RelationshipId` is an `init`-only nullable property. Every existing `new GraphEdge { … }`
construction site continues to compile unchanged. When the field is absent or null at
`RelationshipGraph.Create` time, the aggregate computes it from the triple (see §4) and
stores the annotated copy in its internal indexes — **the underlying `ICodeGraph` edges are
never mutated**, preserving engine reads byte-for-byte (ADR-002).

## 4. Relationship identifier (`RelationshipId`)

```
rel_ + Hex(sha256(sourceId + "\u001f" + (int)EdgeType + "\u001f" + targetId))[0..16]
```

- 16 hex characters ≈ 64 bits. The unit separator `\u001f` is unambiguous inside C# ids
  (`\u001f` cannot appear in any source-derived identifier).
- **Deterministic** (REQ-DC001-17, -21): same triple → same id; different triple → different
  id (collision probability under 2⁻³² per pair for typical repositories).
- **Reproducible across runs**: building the same repository twice yields the same set of
  `RelationshipId`s. Two differing repositories yield differing `GraphId`s (ADR-003).
- Stable across rebuilds **as long as the (source, type, target) triple is unchanged**. A
  renamed node breaks the id; this is expected (the id is a function of identity, not of
  history).

## 5. Edge type vocabulary (`EdgeType`)

`EdgeType` is **unchanged by this feature** (REQ-DC001-13). The twelve values, their
direction semantics and confidence conventions are documented in
`docs/ACE-DC001-relationship-semantics.md`. Summary:

```
Contains · References · Calls · Implements · Inherits · DependsOn · Uses
Tests · Exposes · Configures · Reads · Writes
```

The six **dependency-forming** edge types (`References`, `Calls`, `Implements`, `Inherits`,
`DependsOn`, `Uses`) are reused verbatim by `GraphQueryService.DependencyEdgeTypes` (Q4 /
ADR-007) so that the new query surface and the pre-existing `GetDependenciesAsync` agree on
the dependency set.

## 6. Deduplication and integrity (REQ-DC001-20)

| Property                       | Mechanism | Where |
|--------------------------------|-----------|-------|
| **Node dedup** (20a)            | `InMemoryCodeGraph.AddNode` uses `TryAdd`; a duplicate id is a silent no-op. | Graph builder pipeline |
| **Edge dedup** (20b)            | `GraphBuilder._edgeKeys` dedup at build time; `RelationshipGraph` aggregate further de-duplicates by `RelationshipId` when populating its indexes — a caller that bypasses the builder still cannot produce duplicate edges in a snapshot. | Builder + aggregate |
| **Referential integrity** (20c) | `RelationshipGraph.Create` rejects any edge whose `SourceId` or `TargetId` is not in the node set, throwing `GraphIntegrityException` with the offending ids. | Aggregate constructor |

A graph that violates RI cannot be constructed; a graph that contains duplicates collapses
to a single representative. Both behaviours are covered by `RelationshipGraphTests`.

## 7. Determinism of persisted output (REQ-DC001-21, NFR-01)

`JsonGraphStore.Save` (and its snapshot-aware overload) emits arrays in a stable order:

- **Nodes** are sorted by `Id` (`StringComparer.Ordinal`).
- **Edges** are sorted by `RelationshipId` (null-safe fallback to
  `ComputeRelationshipId(SourceId, Type, TargetId)`), which itself is a function of
  `(SourceId, Type, TargetId)`, giving a deterministic total order.

`builtAtUtc` is the only field that changes between two builds of an unchanged repository.
Every other byte of `.ace/graph.json` is identical.

## 8. What is **not** in node/edge conventions

- **No visualization hints.** `Location` on a `GraphEdge` is the **file path** where the
  relationship was observed — *not* an x/y coordinate. The token grep guard
  (`NoVisualizationDependencyTests`) forbids `position`, `layout`, `colour`, `style`, etc.
  in any name within `Graph/**` and `Models/GraphModel.cs`.
- **No numeric edge weight.** Per REQ-DC001-52 / ADR-005 the property name `weight` is
  banned outright.
- **No source-order assumptions.** Callers must treat the persisted node and edge arrays as
  **sets** with stable ids; the implementation sorts them, but consumers should not rely on
  positional indices.
