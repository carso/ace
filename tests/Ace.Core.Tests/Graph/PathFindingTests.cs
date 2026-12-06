using Ace.Core.Graph;
using Ace.Core.Models;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// Dedicated path-finding tests: BFS shortest path, directed/undirected, evidence,
/// truncation (REQ-DC001-30/32, Q3/ADR-007).
/// </summary>
public sealed class PathFindingTests
{
    private readonly GraphQueryService _service;

    public PathFindingTests()
    {
        var graph = new InMemoryCodeGraph();
        // A → B → C → D (chain)
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A", Project = "X" });
        graph.AddNode(new GraphNode { Id = "B", Type = NodeType.Class, Name = "B", Project = "X" });
        graph.AddNode(new GraphNode { Id = "C", Type = NodeType.Class, Name = "C", Project = "X" });
        graph.AddNode(new GraphNode { Id = "D", Type = NodeType.Class, Name = "D", Project = "Y" });
        // Also: A → D (shortcut)
        graph.AddEdge(new GraphEdge { SourceId = "A", TargetId = "B", Type = EdgeType.References, Evidence = "A-B" });
        graph.AddEdge(new GraphEdge { SourceId = "B", TargetId = "C", Type = EdgeType.Calls, Evidence = "B-C" });
        graph.AddEdge(new GraphEdge { SourceId = "C", TargetId = "D", Type = EdgeType.Uses, Evidence = "C-D" });
        graph.AddEdge(new GraphEdge { SourceId = "A", TargetId = "D", Type = EdgeType.Implements, Evidence = "A-D" });

        var snapshot = RelationshipGraph.Create(graph,
            new GraphBuildRequest("/repo", "rev", "0.1.0", DateTime.UtcNow));
        _service = new GraphQueryService(snapshot);
    }

    [Fact]
    public void FindPath_AdjacentNodes_SingleHop()
    {
        var result = _service.FindRelationshipPath("A", "D", maxDepth: 3);
        Assert.True(result.Found);
        Assert.Equal(2, result.NodeIds.Count); // direct path A→D (shortest)
        Assert.Equal("A", result.NodeIds[0]);
        Assert.Equal("D", result.NodeIds[1]);
        Assert.Single(result.Relationships);
    }

    [Fact]
    public void FindPath_ThreeHopChain()
    {
        // Filter to only allow References, Calls, Uses (exclude Implements = blocks A→D shortcut)
        var filters = new GraphQueryFilters(null, [EdgeType.References, EdgeType.Calls, EdgeType.Uses], null);
        var result = _service.FindRelationshipPath("A", "D", filters, maxDepth: 3);
        Assert.True(result.Found);
        Assert.Equal(4, result.NodeIds.Count); // A→B→C→D
        Assert.Equal(3, result.Relationships.Count);
    }

    [Fact]
    public void FindPath_Unreachable_ReturnsNotFound()
    {
        var graph2 = new InMemoryCodeGraph();
        graph2.AddNode(new GraphNode { Id = "X", Type = NodeType.Class, Name = "X" });
        graph2.AddNode(new GraphNode { Id = "Y", Type = NodeType.Class, Name = "Y" });
        // No edges → unreachable

        var snapshot = RelationshipGraph.Create(graph2, new GraphBuildRequest("/r", "r", "0.1.0", DateTime.UtcNow));
        var svc = new GraphQueryService(snapshot);

        var result = svc.FindRelationshipPath("X", "Y");
        Assert.False(result.Found);
    }

    [Fact]
    public void FindPath_EveryEdgeCarriesEvidence()
    {
        var filters = new GraphQueryFilters(null, [EdgeType.References, EdgeType.Calls, EdgeType.Uses], null);
        var result = _service.FindRelationshipPath("A", "D", filters, maxDepth: 3);
        Assert.True(result.Found);
        Assert.All(result.Relationships, e => Assert.False(string.IsNullOrEmpty(e.Evidence)));
    }

    [Fact]
    public void FindPath_EveryEdgeCarriesRelationshipId()
    {
        var result = _service.FindRelationshipPath("A", "D");
        Assert.True(result.Found);
        Assert.All(result.Relationships, e =>
        {
            Assert.StartsWith("rel_", e.RelationshipId);
        });
    }

    [Fact]
    public void FindPath_MaxVisitsTruncation()
    {
        // m-5: Use tight maxVisits so BFS truncates before finding path
        var filters = new GraphQueryFilters(null, [EdgeType.References, EdgeType.Calls, EdgeType.Uses], null);
        var result = _service.FindRelationshipPath("A", "D", filters, maxDepth: 3, maxVisits: 1);
        // maxVisits=1: only seed "A" is visited (budget exhausted), can't reach D
        Assert.True(result.Truncated);
        Assert.False(result.Found);
    }

    [Fact]
    public void FindPath_DirectedReverse()
    {
        // D→A path: D is connected to A via A→D (reverse undirected BFS should find it)
        var result = _service.FindRelationshipPath("D", "A", maxDepth: 3);
        Assert.True(result.Found);
        Assert.Equal("D", result.NodeIds[0]);
        Assert.Equal("A", result.NodeIds[^1]);
    }
}
