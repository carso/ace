using Ace.Core.Graph;
using Ace.Core.Models;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// Tests for GraphQueryService: 8 operations, filtering, traversal caps, read-only
/// (REQ-DC001-30, 31, 32, 33).
/// </summary>
public sealed class GraphQueryServiceTests
{
    private readonly RelationshipGraph _snapshot;
    private readonly GraphQueryService _service;

    public GraphQueryServiceTests()
    {
        var graph = new InMemoryCodeGraph();
        // Nodes
        graph.AddNode(new GraphNode { Id = "N1", Type = NodeType.Class, Name = "Alpha", Project = "P1" });
        graph.AddNode(new GraphNode { Id = "N2", Type = NodeType.Interface, Name = "Beta", Project = "P1" });
        graph.AddNode(new GraphNode { Id = "N3", Type = NodeType.Method, Name = "Gamma", Project = "P2" });
        graph.AddNode(new GraphNode { Id = "N4", Type = NodeType.Class, Name = "Delta", Project = "P2" });
        graph.AddNode(new GraphNode { Id = "N5", Type = NodeType.Property, Name = "Epsilon", Project = "P1" });

        // Edges
        graph.AddEdge(new GraphEdge { SourceId = "N1", TargetId = "N2", Type = EdgeType.Implements, Confidence = Confidence.Calculated });
        graph.AddEdge(new GraphEdge { SourceId = "N1", TargetId = "N3", Type = EdgeType.Contains, Confidence = Confidence.Observed });
        graph.AddEdge(new GraphEdge { SourceId = "N2", TargetId = "N4", Type = EdgeType.References, Confidence = Confidence.Calculated });
        graph.AddEdge(new GraphEdge { SourceId = "N3", TargetId = "N5", Type = EdgeType.Calls, Confidence = Confidence.Inferred, ConfidenceScore = 0.6 });
        graph.AddEdge(new GraphEdge { SourceId = "N4", TargetId = "N1", Type = EdgeType.Uses, Confidence = Confidence.Calculated });

        _snapshot = RelationshipGraph.Create(graph,
            new GraphBuildRequest("/repo", "rev", "0.1.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        _service = new GraphQueryService(_snapshot);
    }

    // ─── GetGraph ────────────────────────────────────────────────────────────────

    [Fact]
    public void GetGraph_ReturnsAllNodesAndEdges()
    {
        var result = _service.GetGraph();
        Assert.Equal(5, result.Nodes.Count);
        Assert.Equal(5, result.Edges.Count);
        Assert.NotNull(result.Metadata);
    }

    [Fact]
    public void GetGraph_ProjectFilter_ReturnsSubset()
    {
        var filters = new GraphQueryFilters(null, null, "P1");
        var result = _service.GetGraph(filters);
        // P1 nodes: N1, N2, N5
        Assert.Equal(3, result.Nodes.Count);
        // Edges between P1 nodes only: N1→N2, N3→N5 won't be included (N3 is P2)
        // Actually: N1→N2 (both P1) ✓, N1→N3 (N3 is P2) ✗, N2→N4 (N4 is P2) ✗,
        // N3→N5 (N3 is P2) ✗, N4→N1 (N4 is P2) ✗
        Assert.Single(result.Edges);
        Assert.Equal("N1", result.Edges[0].SourceId);
        Assert.Equal("N2", result.Edges[0].TargetId);
    }

    [Fact]
    public void GetGraph_NodeTypeFilter()
    {
        var filters = new GraphQueryFilters([NodeType.Class], null, null);
        var result = _service.GetGraph(filters);
        Assert.Equal(2, result.Nodes.Count); // N1, N4
    }

    [Fact]
    public void GetGraph_RelationshipTypeFilter()
    {
        var filters = new GraphQueryFilters(null, [EdgeType.Implements], null);
        var result = _service.GetGraph(filters);
        Assert.Single(result.Edges);
        Assert.Equal(EdgeType.Implements, result.Edges[0].Relationship);
    }

    // ─── GetNode ─────────────────────────────────────────────────────────────────

    [Fact]
    public void GetNode_KnownId_ReturnsNode()
    {
        var result = _service.GetNode("N1");
        Assert.True(result.Found);
        Assert.Equal("N1", result.Node!.Id);
        Assert.Equal("Alpha", result.Node.Name);
    }

    [Fact]
    public void GetNode_UnknownId_ReturnsNotFound()
    {
        var result = _service.GetNode("ZZZ");
        Assert.False(result.Found);
        Assert.Null(result.Node);
    }

    // ─── GetIncomingRelationships ────────────────────────────────────────────────

    [Fact]
    public void GetIncomingRelationships_ReturnsEdgesWhereTargetMatches()
    {
        var result = _service.GetIncomingRelationships("N2");
        Assert.Single(result.Relationships);
        Assert.Equal("N1", result.Relationships[0].SourceId);
    }

    [Fact]
    public void GetIncomingRelationships_FilteredByRelType()
    {
        var filters = new GraphQueryFilters(null, [EdgeType.Calls], null);
        var result = _service.GetIncomingRelationships("N5", filters);
        Assert.Single(result.Relationships);
        Assert.Equal(EdgeType.Calls, result.Relationships[0].Relationship);
    }

    // ─── GetOutgoingRelationships ────────────────────────────────────────────────

    [Fact]
    public void GetOutgoingRelationships_ReturnsEdgesWhereSourceMatches()
    {
        var result = _service.GetOutgoingRelationships("N1");
        Assert.Equal(2, result.Relationships.Count); // N1→N2, N1→N3
    }

    // ─── GetDependencies ─────────────────────────────────────────────────────────

    [Fact]
    public void GetDependencies_DirectOnly_MatchesDependencyEdgeTypes()
    {
        // N1 outgoing: N2 (Implements), N3 (Contains). Only Implements is in DependencyEdgeTypes.
        var result = _service.GetDependencies("N1", maxDepth: 1);
        Assert.Single(result.Nodes);
        Assert.Equal("N2", result.Nodes[0].Id);
    }

    [Fact]
    public void GetDependencies_NodeTypeFilter()
    {
        // N4 outgoing: N1 (Uses). N1 is Class type.
        var filters = new GraphQueryFilters([NodeType.Interface], null, null);
        var result = _service.GetDependencies("N4", filters, maxDepth: 1);
        Assert.Empty(result.Nodes); // N1 is Class, not Interface
    }

    // ─── GetDependents ───────────────────────────────────────────────────────────

    [Fact]
    public void GetDependents_ReturnsIncomingDependencySources()
    {
        // Who depends on N2? N1→N2 is Implements (in DependencyEdgeTypes)
        var result = _service.GetDependents("N2", maxDepth: 1);
        Assert.Single(result.Nodes);
        Assert.Equal("N1", result.Nodes[0].Id);
    }

    // ─── ExpandNode ──────────────────────────────────────────────────────────────

    [Fact]
    public void ExpandNode_Depth2_ReturnsSubgraph()
    {
        var result = _service.ExpandNode("N1", depth: 2);
        Assert.True(result.Nodes.Count >= 3); // N1, N2, N3 at depth 1, then N4 at depth 2 via N2
        Assert.Equal(2, result.DepthReached);
    }

    [Fact]
    public void ExpandNode_UnknownNode_ReturnsEmpty()
    {
        var result = _service.ExpandNode("ZZZ", depth: 2);
        Assert.Empty(result.Nodes);
        Assert.Empty(result.Edges);
    }

    [Fact]
    public void ExpandNode_MaxVisitsTruncation()
    {
        var result = _service.ExpandNode("N1", depth: 3, maxVisits: 2);
        Assert.True(result.Truncated);
        // M-4 fix: result nodes must not exceed maxVisits (seed counts toward the budget)
        Assert.True(result.Nodes.Count <= 2, $"Expected <=2 nodes for maxVisits=2, got {result.Nodes.Count}");
    }

    [Fact]
    public void ExpandNode_RelationshipTypeFilter_OnlyFollowsSpecified()
    {
        // Only follow Contains edges from N1
        var filters = new GraphQueryFilters(null, [EdgeType.Contains], null);
        var result = _service.ExpandNode("N1", depth: 1, filters);
        // N1→N3 is Contains. N1→N2 is Implements (filtered out).
        Assert.Contains(result.Nodes, n => n.Id == "N3");
        Assert.DoesNotContain(result.Nodes, n => n.Id == "N2");
    }

    // ─── FindRelationshipPath ────────────────────────────────────────────────────

    [Fact]
    public void FindRelationshipPath_ShortestPath_Found()
    {
        // m-6: N1→N4 has a direct edge (N4→N1 Uses, undirected = 1 hop) — shortest path is exactly 1 edge
        var result = _service.FindRelationshipPath("N1", "N4");
        Assert.True(result.Found);
        Assert.Contains("N1", result.NodeIds);
        Assert.Contains("N4", result.NodeIds);
        Assert.Single(result.Relationships); // shortest = direct edge
    }

    [Fact]
    public void FindRelationshipPath_SameNode_ReturnsTrivial()
    {
        var result = _service.FindRelationshipPath("N1", "N1");
        Assert.True(result.Found);
        Assert.Single(result.NodeIds);
        Assert.Empty(result.Relationships);
    }

    [Fact]
    public void FindRelationshipPath_MaxDepth0_NotFound()
    {
        var result = _service.FindRelationshipPath("N1", "N4", maxDepth: 0);
        Assert.False(result.Found);
    }

    [Fact]
    public void FindRelationshipPath_UnknownNode_ReturnsNotFound()
    {
        var result = _service.FindRelationshipPath("N1", "ZZZ");
        Assert.False(result.Found);
    }

    [Fact]
    public void FindRelationshipPath_RelTypeFilter_RespectsConstraint()
    {
        // Filter: only Calls edges. N1→N4 doesn't have a Calls path directly.
        var filters = new GraphQueryFilters(null, [EdgeType.Calls], null);
        var result = _service.FindRelationshipPath("N1", "N4", filters);
        Assert.False(result.Found); // no Calls-only path from N1 to N4
    }

    [Fact]
    public void FindRelationshipPath_EveryEdgeCarriesRelationshipId()
    {
        var result = _service.FindRelationshipPath("N1", "N4");
        Assert.True(result.Found);
        Assert.All(result.Relationships, e =>
        {
            Assert.False(string.IsNullOrEmpty(e.RelationshipId));
            Assert.StartsWith("rel_", e.RelationshipId);
        });
    }

    // ─── Read-only (REQ-DC001-33) ───────────────────────────────────────────────

    [Fact]
    public void Queries_DoNotMutate_UnderlyingGraph()
    {
        var beforeNodes = _snapshot.Nodes.Count();
        var beforeEdges = _snapshot.Edges.Count();
        // m-7: REQ-DC001-33 AC3 — capture reference to first node for identity check
        var firstNodeBefore = _snapshot.Nodes.First();

        _service.GetGraph();
        _service.GetNode("N1");
        _service.GetIncomingRelationships("N2");
        _service.GetOutgoingRelationships("N1");
        _service.GetDependencies("N1");
        _service.GetDependents("N2");
        _service.ExpandNode("N1", depth: 2);
        _service.FindRelationshipPath("N1", "N4");

        Assert.Equal(beforeNodes, _snapshot.Nodes.Count());
        Assert.Equal(beforeEdges, _snapshot.Edges.Count());
        // m-7: reference-equality — node objects are the same instances
        Assert.Same(firstNodeBefore, _snapshot.Nodes.First());
    }
}
