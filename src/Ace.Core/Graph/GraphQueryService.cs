using Ace.Core.Models;

namespace Ace.Core.Graph;

/// <summary>
/// Stateless query service operating on one RelationshipGraph (T4, REQ-DC001-30..33).
/// Provides 9 read operations with filtering, traversal caps and deterministic ordering.
/// </summary>
public sealed class GraphQueryService
{
    public const int DefaultMaxDepth = 3;
    public const int DefaultMaxVisits = 10_000;

    /// <summary>Dependency edge types used by GetDependencies/GetDependents (Q4/A6 verbatim reuse).</summary>
    public static readonly IReadOnlyList<EdgeType> DependencyEdgeTypes =
        [EdgeType.References, EdgeType.Calls, EdgeType.Implements, EdgeType.Inherits, EdgeType.DependsOn, EdgeType.Uses];

    private readonly RelationshipGraph _snapshot;

    public GraphQueryService(RelationshipGraph snapshot)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
    }

    // ─── 1. GetGraph ────────────────────────────────────────────────────────────

    public GraphSnapshot GetGraph(GraphQueryFilters? filters = null)
    {
        var nodes = _snapshot.Nodes.AsEnumerable();
        var edges = _snapshot.Edges.AsEnumerable();

        if (filters?.Project is not null)
        {
            var projectNodeIds = new HashSet<string>(
                nodes.Where(n => string.Equals(n.Project, filters.Project, StringComparison.OrdinalIgnoreCase))
                     .Select(n => n.Id),
                StringComparer.Ordinal);

            nodes = nodes.Where(n => projectNodeIds.Contains(n.Id));
            edges = edges.Where(e => projectNodeIds.Contains(e.SourceId) && projectNodeIds.Contains(e.TargetId));
        }

        if (filters?.NodeTypes is { Count: > 0 })
        {
            var typeSet = new HashSet<NodeType>(filters.NodeTypes);
            nodes = nodes.Where(n => typeSet.Contains(n.Type));
        }

        if (filters?.RelationshipTypes is { Count: > 0 })
        {
            var relSet = new HashSet<EdgeType>(filters.RelationshipTypes);
            edges = edges.Where(e => relSet.Contains(e.Type));
        }

        // Maintain deterministic ordering by node id
        var nodeList = nodes.OrderBy(n => n.Id, StringComparer.Ordinal)
            .Select(ToNodeView).ToList();
        var nodeIdSet = new HashSet<string>(nodeList.Select(n => n.Id), StringComparer.Ordinal);

        // Only include edges between retained nodes
        var edgeList = edges
            .Where(e => nodeIdSet.Contains(e.SourceId) && nodeIdSet.Contains(e.TargetId))
            .OrderBy(e => e.RelationshipId ?? RelationshipGraph.ComputeRelationshipId(e.SourceId, e.Type, e.TargetId),
                     StringComparer.Ordinal)
            .Select(ToEdgeView).ToList();

        return new GraphSnapshot(_snapshot.Metadata, nodeList, edgeList);
    }

    // ─── 2. GetNode ─────────────────────────────────────────────────────────────

    public NodeResult GetNode(string nodeId)
    {
        if (_snapshot.UnderlyingGraph.TryGetNode(nodeId, out var node) && node is not null)
        {
            return new NodeResult(true, ToNodeView(node));
        }
        return new NodeResult(false, null);
    }

    // ─── 3. GetIncomingRelationships ────────────────────────────────────────────

    public RelationshipListResult GetIncomingRelationships(string nodeId, GraphQueryFilters? f = null)
    {
        var edges = _snapshot.IncomingOf(nodeId).AsEnumerable();
        edges = ApplyEdgeTypeFilter(edges, f);
        var list = edges
            .OrderBy(e => e.RelationshipId, StringComparer.Ordinal)
            .Select(ToEdgeView)
            .ToList();
        return new RelationshipListResult(list, Truncated: false);
    }

    // ─── 4. GetOutgoingRelationships ────────────────────────────────────────────

    public RelationshipListResult GetOutgoingRelationships(string nodeId, GraphQueryFilters? f = null)
    {
        var edges = _snapshot.OutgoingOf(nodeId).AsEnumerable();
        edges = ApplyEdgeTypeFilter(edges, f);
        var list = edges
            .OrderBy(e => e.RelationshipId, StringComparer.Ordinal)
            .Select(ToEdgeView)
            .ToList();
        return new RelationshipListResult(list, Truncated: false);
    }

    // ─── 5. GetDependencies ─────────────────────────────────────────────────────

    public NodeSetResult GetDependencies(string nodeId, GraphQueryFilters? f = null,
        int maxDepth = 1, int maxVisits = DefaultMaxVisits)
    {
        return TraverseDirection(nodeId, f, maxDepth, maxVisits, outgoing: true);
    }

    // ─── 6. GetDependents ───────────────────────────────────────────────────────

    public NodeSetResult GetDependents(string nodeId, GraphQueryFilters? f = null,
        int maxDepth = 1, int maxVisits = DefaultMaxVisits)
    {
        return TraverseDirection(nodeId, f, maxDepth, maxVisits, outgoing: false);
    }

    // ─── 7. ExpandNode ──────────────────────────────────────────────────────────

    public ExpandResult ExpandNode(string nodeId, int depth = 2,
        GraphQueryFilters? f = null, int maxVisits = DefaultMaxVisits)
    {
        if (!_snapshot.UnderlyingGraph.TryGetNode(nodeId, out _))
        {
            return new ExpandResult([], [], 0, Truncated: false);
        }

        var edgeTypeFilter = f?.RelationshipTypes is { Count: > 0 }
            ? new HashSet<EdgeType>(f.RelationshipTypes)
            : null;

        var visited = new HashSet<string>(StringComparer.Ordinal) { nodeId };
        var frontier = new List<string> { nodeId };
        var truncated = false;
        var depthReached = 0;

        for (var d = 1; d <= depth && frontier.Count > 0; d++)
        {
            depthReached = d;
            var next = new List<string>();
            foreach (var current in frontier)
            {
                // Outgoing neighbors
                foreach (var edge in _snapshot.OutgoingOf(current))
                {
                    if (edgeTypeFilter is not null && !edgeTypeFilter.Contains(edge.Type))
                        continue;
                    if (!visited.Contains(edge.TargetId))
                    {
                        if (visited.Count >= maxVisits) { truncated = true; goto expandDone; }
                        visited.Add(edge.TargetId);
                        next.Add(edge.TargetId);
                    }
                }
                // Incoming neighbors
                foreach (var edge in _snapshot.IncomingOf(current))
                {
                    if (edgeTypeFilter is not null && !edgeTypeFilter.Contains(edge.Type))
                        continue;
                    if (!visited.Contains(edge.SourceId))
                    {
                        if (visited.Count >= maxVisits) { truncated = true; goto expandDone; }
                        visited.Add(edge.SourceId);
                        next.Add(edge.SourceId);
                    }
                }
            }
            frontier = next;
        }
    expandDone:

        // Apply node-type and project filters to the result set
        var resultNodeIds = visited.Where(id => _snapshot.UnderlyingGraph.TryGetNode(id, out var n) && n is not null)
            .Select(id => _snapshot.UnderlyingGraph.GetNode(id))
            .Where(n => PassesNodeTypeFilter(n, f) && PassesProjectFilter(n, f))
            .OrderBy(n => n.Id, StringComparer.Ordinal)
            .ToList();

        var resultNodeIdSet = new HashSet<string>(resultNodeIds.Select(n => n.Id), StringComparer.Ordinal);

        // Induced edge set
        var inducedEdges = CollectInducedEdges(resultNodeIdSet, edgeTypeFilter)
            .OrderBy(e => e.RelationshipId, StringComparer.Ordinal)
            .Select(ToEdgeView)
            .ToList();

        var nodeViews = resultNodeIds.Select(ToNodeView).ToList();
        return new ExpandResult(nodeViews, inducedEdges, depthReached, truncated);
    }

    // ─── 8. FindRelationshipPath ────────────────────────────────────────────────

    public PathResult FindRelationshipPath(string fromId, string toId,
        GraphQueryFilters? f = null, int maxDepth = DefaultMaxDepth, int maxVisits = DefaultMaxVisits)
    {
        if (fromId == toId)
        {
            if (!_snapshot.UnderlyingGraph.TryGetNode(fromId, out _))
                return new PathResult(false, [], [], false);
            return new PathResult(true, [fromId], [], false);
        }

        if (maxDepth == 0)
            return new PathResult(false, [], [], false);

        if (!_snapshot.UnderlyingGraph.TryGetNode(fromId, out _) ||
            !_snapshot.UnderlyingGraph.TryGetNode(toId, out _))
            return new PathResult(false, [], [], false);

        var edgeTypeFilter = f?.RelationshipTypes is { Count: > 0 }
            ? new HashSet<EdgeType>(f.RelationshipTypes)
            : null;

        // Parent-tracking BFS (undirected)
        var parent = new Dictionary<string, (string From, GraphEdge Via)>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal) { fromId };
        var frontier = new List<string> { fromId };
        var truncated = false;
        var found = false;

        for (var d = 1; d <= maxDepth && frontier.Count > 0; d++)
        {
            var next = new List<string>();
            foreach (var current in frontier)
            {
                // Outgoing edges
                foreach (var edge in _snapshot.OutgoingOf(current))
                {
                    if (edgeTypeFilter is not null && !edgeTypeFilter.Contains(edge.Type))
                        continue;
                    var neighbor = edge.TargetId;
                    if (visited.Contains(neighbor))
                        continue;
                    if (visited.Count >= maxVisits) { truncated = true; goto pathDone; }
                    visited.Add(neighbor);
                    parent[neighbor] = (current, edge);
                    if (neighbor == toId) { found = true; goto pathDone; }
                    next.Add(neighbor);
                }
                // Incoming edges
                foreach (var edge in _snapshot.IncomingOf(current))
                {
                    if (edgeTypeFilter is not null && !edgeTypeFilter.Contains(edge.Type))
                        continue;
                    var neighbor = edge.SourceId;
                    if (visited.Contains(neighbor))
                        continue;
                    if (visited.Count >= maxVisits) { truncated = true; goto pathDone; }
                    visited.Add(neighbor);
                    parent[neighbor] = (current, edge);
                    if (neighbor == toId) { found = true; goto pathDone; }
                    next.Add(neighbor);
                }
            }
            frontier = next;
        }
    pathDone:

        if (!found)
            return new PathResult(false, [], [], truncated);

        // Reconstruct path
        var pathNodes = new List<string> { toId };
        var pathEdges = new List<GraphEdgeView>();
        var cursor = toId;
        while (cursor != fromId)
        {
            var (from, via) = parent[cursor];
            pathEdges.Insert(0, ToEdgeView(via));
            pathNodes.Insert(0, from);
            cursor = from;
        }

        return new PathResult(true, pathNodes, pathEdges, truncated);
    }

    // ─── 9. GetRelationshipEvidence (m-3: GraphEvidence read-model projection) ──────────

    /// <summary>
    /// Evidence projection for a single relationship id (REQ-DC001-16). Unknown id yields
    /// <c>null</c> — a typed empty, never an exception (mirrors <see cref="GetNode"/>).
    /// Scans the aggregate's deduplicated annotated edge indexes, so the id matched is always
    /// the ADR-003 identity and the result is independent of index enumeration order (one
    /// match maximum).
    /// </summary>
    public GraphEvidence? GetRelationshipEvidence(string relationshipId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relationshipId);

        foreach (var entry in _snapshot.OutgoingIndex)
        {
            foreach (var edge in entry.Value)
            {
                if (!string.Equals(edge.RelationshipId, relationshipId, StringComparison.Ordinal))
                {
                    continue;
                }

                // Referential integrity was validated by RelationshipGraph.Create, so both
                // endpoints resolve.
                var source = _snapshot.UnderlyingGraph.GetNode(edge.SourceId);
                var target = _snapshot.UnderlyingGraph.GetNode(edge.TargetId);
                return RelationshipVocabulary.ToEvidence(edge, source, target);
            }
        }

        return null;
    }

    // ─── Private helpers ────────────────────────────────────────────────────────

    private NodeSetResult TraverseDirection(string nodeId, GraphQueryFilters? f,
        int maxDepth, int maxVisits, bool outgoing)
    {
        if (!_snapshot.UnderlyingGraph.TryGetNode(nodeId, out _))
            return new NodeSetResult([], false);

        var edgeTypeSet = new HashSet<EdgeType>(f?.RelationshipTypes is { Count: > 0 }
            ? f.RelationshipTypes
            : DependencyEdgeTypes);

        var visited = new HashSet<string>(StringComparer.Ordinal) { nodeId };
        var frontier = new List<string> { nodeId };
        var truncated = false;
        var resultIds = new List<string>();

        for (var d = 1; d <= maxDepth && frontier.Count > 0; d++)
        {
            var next = new List<string>();
            foreach (var current in frontier)
            {
                var neighbors = outgoing
                    ? _snapshot.OutgoingOf(current)
                    : _snapshot.IncomingOf(current);

                foreach (var edge in neighbors)
                {
                    if (!edgeTypeSet.Contains(edge.Type))
                        continue;
                    var neighborId = outgoing ? edge.TargetId : edge.SourceId;
                    if (visited.Contains(neighborId))
                        continue;
                    if (visited.Count >= maxVisits) { truncated = true; goto travDone; }
                    visited.Add(neighborId);
                    resultIds.Add(neighborId);
                    next.Add(neighborId);
                }
            }
            frontier = next;
        }
    travDone:

        var nodes = resultIds
            .Select(id => _snapshot.UnderlyingGraph.TryGetNode(id, out var n) ? n : null)
            .Where(n => n is not null && PassesNodeTypeFilter(n!, f) && PassesProjectFilter(n!, f))
            .OrderBy(n => n!.Id, StringComparer.Ordinal)
            .Select(n => ToNodeView(n!))
            .ToList();

        return new NodeSetResult(nodes, truncated);
    }

    private IEnumerable<GraphEdge> CollectInducedEdges(HashSet<string> nodeIdSet, HashSet<EdgeType>? edgeTypeFilter)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in nodeIdSet)
        {
            foreach (var edge in _snapshot.OutgoingOf(id))
            {
                if (!nodeIdSet.Contains(edge.TargetId))
                    continue;
                if (edgeTypeFilter is not null && !edgeTypeFilter.Contains(edge.Type))
                    continue;
                var rid = edge.RelationshipId ?? "";
                if (seen.Add(rid))
                    yield return edge;
            }
        }
    }

    private static IEnumerable<GraphEdge> ApplyEdgeTypeFilter(IEnumerable<GraphEdge> edges, GraphQueryFilters? f)
    {
        if (f?.RelationshipTypes is { Count: > 0 })
        {
            var set = new HashSet<EdgeType>(f.RelationshipTypes);
            edges = edges.Where(e => set.Contains(e.Type));
        }
        return edges;
    }

    private static bool PassesNodeTypeFilter(GraphNode node, GraphQueryFilters? f)
        => f?.NodeTypes is not { Count: > 0 } || f.NodeTypes.Contains(node.Type);

    private static bool PassesProjectFilter(GraphNode node, GraphQueryFilters? f)
        => f?.Project is null || string.Equals(node.Project, f.Project, StringComparison.OrdinalIgnoreCase);

    internal static GraphNodeView ToNodeView(GraphNode n)
        => new(n.Id, n.Type, n.Name, n.Project, n.FilePath);

    internal static GraphEdgeView ToEdgeView(GraphEdge e)
        => new(
            e.RelationshipId ?? RelationshipGraph.ComputeRelationshipId(e.SourceId, e.Type, e.TargetId),
            e.SourceId, e.TargetId, e.Type, e.Confidence, e.ConfidenceScore, e.Evidence, e.Location);
}
