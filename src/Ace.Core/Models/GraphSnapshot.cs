namespace Ace.Core.Models;

// ─── Renderer-neutral snapshot DTOs (REQ-DC001-52/53, ADR-005) ───────────────

/// <summary>Node projection for snapshot/API consumption (no visual properties allowed).</summary>
public sealed record GraphNodeView(
    string Id,
    NodeType Type,
    string Name,
    string? Project,
    string? FilePath);

/// <summary>Edge projection for snapshot/API consumption (no visual properties allowed).</summary>
public sealed record GraphEdgeView(
    string RelationshipId,
    string SourceId,
    string TargetId,
    EdgeType Relationship,
    Confidence DiscoveryMethod,
    double ConfidenceScore,
    string? Evidence,
    string? Location);

/// <summary>Full or filtered snapshot of the relationship graph (§1.7).</summary>
public sealed record GraphSnapshot(
    GraphMetadata Metadata,
    IReadOnlyList<GraphNodeView> Nodes,
    IReadOnlyList<GraphEdgeView> Edges);

// ─── Query result DTOs (§1.7) ───────────────────────────────────────────────

/// <summary>GetNode result following NotFound pattern (REQ-DC001-30 AC1).</summary>
public sealed record NodeResult(bool Found, GraphNodeView? Node);

/// <summary>List of relationships with truncation flag.</summary>
public sealed record RelationshipListResult(
    IReadOnlyList<GraphEdgeView> Relationships,
    bool Truncated);

/// <summary>Set of nodes with truncation flag.</summary>
public sealed record NodeSetResult(
    IReadOnlyList<GraphNodeView> Nodes,
    bool Truncated);

/// <summary>Expand-node result: sub-graph nodes + edges with depth and truncation info.</summary>
public sealed record ExpandResult(
    IReadOnlyList<GraphNodeView> Nodes,
    IReadOnlyList<GraphEdgeView> Edges,
    int DepthReached,
    bool Truncated);

/// <summary>Path-finding result: shortest path or typed empty (Q3/ADR-007).</summary>
public sealed record PathResult(
    bool Found,
    IReadOnlyList<string> NodeIds,
    IReadOnlyList<GraphEdgeView> Relationships,
    bool Truncated);

// ─── Filters (REQ-DC001-31) ─────────────────────────────────────────────────

/// <summary>
/// Optional query filters. Null or empty list means "no filter" for that dimension.
/// Filters combine with AND semantics.
/// </summary>
public sealed record GraphQueryFilters(
    IReadOnlyList<NodeType>? NodeTypes,
    IReadOnlyList<EdgeType>? RelationshipTypes,
    string? Project);
