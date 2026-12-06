using Ace.Core.Graph;
using Ace.Core.Models;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// Tests for deterministic RelationshipId generation and GraphId stability
/// (REQ-DC001-17, 21, ADR-003).
/// </summary>
public sealed class RelationshipIdTests
{
    [Fact]
    public void ComputeRelationshipId_SameInput_ProducesSameId()
    {
        var id1 = RelationshipGraph.ComputeRelationshipId("src", EdgeType.Calls, "tgt");
        var id2 = RelationshipGraph.ComputeRelationshipId("src", EdgeType.Calls, "tgt");
        Assert.Equal(id1, id2);
    }

    [Fact]
    public void ComputeRelationshipId_DifferentSource_ProducesDifferentId()
    {
        var id1 = RelationshipGraph.ComputeRelationshipId("A", EdgeType.Calls, "B");
        var id2 = RelationshipGraph.ComputeRelationshipId("C", EdgeType.Calls, "B");
        Assert.NotEqual(id1, id2);
    }

    [Fact]
    public void ComputeRelationshipId_DifferentTarget_ProducesDifferentId()
    {
        var id1 = RelationshipGraph.ComputeRelationshipId("A", EdgeType.Calls, "B");
        var id2 = RelationshipGraph.ComputeRelationshipId("A", EdgeType.Calls, "C");
        Assert.NotEqual(id1, id2);
    }

    [Fact]
    public void ComputeRelationshipId_DifferentType_ProducesDifferentId()
    {
        var id1 = RelationshipGraph.ComputeRelationshipId("A", EdgeType.Calls, "B");
        var id2 = RelationshipGraph.ComputeRelationshipId("A", EdgeType.References, "B");
        Assert.NotEqual(id1, id2);
    }

    [Fact]
    public void ComputeRelationshipId_Format_HasCorrectPrefixAndLength()
    {
        var id = RelationshipGraph.ComputeRelationshipId("nodeA", EdgeType.Contains, "nodeB");
        Assert.StartsWith("rel_", id);
        Assert.Equal(20, id.Length); // "rel_" (4) + 16 hex chars
    }

    [Fact]
    public void ComputeRelationshipId_IsValidHex()
    {
        var id = RelationshipGraph.ComputeRelationshipId("x", EdgeType.Uses, "y");
        var hex = id[4..]; // strip "rel_"
        Assert.Matches("^[0-9a-f]{16}$", hex);
    }

    [Fact]
    public void TwoBuilds_SameRepo_IdenticalRelationshipIdSet()
    {
        var graph1 = BuildGraph();
        var graph2 = BuildGraph();
        var req = new GraphBuildRequest("/repo", "rev1", "0.1.0", DateTime.UtcNow);

        var s1 = RelationshipGraph.Create(graph1, req);
        var s2 = RelationshipGraph.Create(graph2, req);

        var ids1 = s1.OutgoingIndex.Values.SelectMany(l => l).Select(e => e.RelationshipId).OrderBy(x => x);
        var ids2 = s2.OutgoingIndex.Values.SelectMany(l => l).Select(e => e.RelationshipId).OrderBy(x => x);

        Assert.Equal(ids1, ids2);
    }

    [Fact]
    public void GraphId_ChangesWhenStructureChanges()
    {
        var req = new GraphBuildRequest("/repo", "rev1", "0.1.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var graph1 = new InMemoryCodeGraph();
        graph1.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });
        graph1.AddNode(new GraphNode { Id = "B", Type = NodeType.Class, Name = "B" });
        graph1.AddEdge(new GraphEdge { SourceId = "A", TargetId = "B", Type = EdgeType.References });

        var graph2 = new InMemoryCodeGraph();
        graph2.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });
        graph2.AddNode(new GraphNode { Id = "B", Type = NodeType.Class, Name = "B" });
        graph2.AddNode(new GraphNode { Id = "C", Type = NodeType.Class, Name = "C" }); // extra node
        graph2.AddEdge(new GraphEdge { SourceId = "A", TargetId = "B", Type = EdgeType.References });

        var s1 = RelationshipGraph.Create(graph1, req);
        var s2 = RelationshipGraph.Create(graph2, req);

        Assert.NotEqual(s1.GraphId, s2.GraphId);
    }

    [Fact]
    public void NodeIds_RemainStable()
    {
        // B-1/REQ-DC001-14: node IDs must remain stable across rebuilds of the same repo
        var graph1 = BuildGraph();
        var graph2 = BuildGraph();
        var req = new GraphBuildRequest("/repo", "rev1", "0.1.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var s1 = RelationshipGraph.Create(graph1, req);
        var s2 = RelationshipGraph.Create(graph2, req);

        var ids1 = s1.Nodes.Select(n => n.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var ids2 = s2.Nodes.Select(n => n.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();

        Assert.Equal(ids1, ids2);
    }

    private static ICodeGraph BuildGraph()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "N1", Type = NodeType.Class, Name = "One" });
        graph.AddNode(new GraphNode { Id = "N2", Type = NodeType.Method, Name = "Two" });
        graph.AddNode(new GraphNode { Id = "N3", Type = NodeType.Interface, Name = "Three" });
        graph.AddEdge(new GraphEdge { SourceId = "N1", TargetId = "N2", Type = EdgeType.Contains });
        graph.AddEdge(new GraphEdge { SourceId = "N1", TargetId = "N3", Type = EdgeType.Implements });
        return graph;
    }
}
