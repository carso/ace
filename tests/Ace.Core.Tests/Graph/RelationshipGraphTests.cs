using Ace.Core.Graph;
using Ace.Core.Models;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// Tests for RelationshipGraph aggregate: identity, metadata, dedup, referential integrity,
/// read-only guarantee (REQ-DC001-10, 11, 17, 20, 33).
/// </summary>
public sealed class RelationshipGraphTests
{
    private static ICodeGraph BuildSimpleGraph()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "Alpha", Project = "P1" });
        graph.AddNode(new GraphNode { Id = "B", Type = NodeType.Interface, Name = "Beta", Project = "P1" });
        graph.AddNode(new GraphNode { Id = "C", Type = NodeType.Method, Name = "Gamma", Project = "P2" });
        graph.AddEdge(new GraphEdge { SourceId = "A", TargetId = "B", Type = EdgeType.Implements, Confidence = Confidence.Calculated });
        graph.AddEdge(new GraphEdge { SourceId = "B", TargetId = "C", Type = EdgeType.Contains, Confidence = Confidence.Observed });
        return graph;
    }

    private static GraphBuildRequest DefaultRequest() => new(
        RepositoryRoot: "/test/repo",
        RepositoryRevision: "abc123",
        AnalyzerVersion: "0.1.0",
        BuiltAtUtc: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Create_ExposesGraphId_Metadata_Nodes_Edges()
    {
        var graph = BuildSimpleGraph();
        var snapshot = RelationshipGraph.Create(graph, DefaultRequest());

        Assert.False(string.IsNullOrEmpty(snapshot.GraphId));
        Assert.StartsWith("g_", snapshot.GraphId);
        Assert.NotNull(snapshot.Metadata);
        Assert.Equal("/test/repo", snapshot.Metadata.RepositoryRoot);
        Assert.Equal("abc123", snapshot.Metadata.RepositoryRevision);
        Assert.Equal(3, snapshot.Metadata.NodeCount);
        Assert.Equal(2, snapshot.Metadata.EdgeCount);
        Assert.Equal(3, snapshot.Nodes.Count());
        Assert.Equal(2, snapshot.Edges.Count());
    }

    [Fact]
    public void Create_TwoIdenticalBuilds_ProduceSameGraphId()
    {
        var graph1 = BuildSimpleGraph();
        var graph2 = BuildSimpleGraph();
        var req = DefaultRequest();

        var s1 = RelationshipGraph.Create(graph1, req);
        var s2 = RelationshipGraph.Create(graph2, req);

        Assert.Equal(s1.GraphId, s2.GraphId);
    }

    [Fact]
    public void Create_AddDuplicateNode_NoOp()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "X", Type = NodeType.Class, Name = "First" });
        graph.AddNode(new GraphNode { Id = "X", Type = NodeType.Class, Name = "Second" }); // dup id

        var snapshot = RelationshipGraph.Create(graph, DefaultRequest());
        Assert.Single(snapshot.Nodes);
        Assert.Equal("First", snapshot.Nodes.First().Name);
    }

    [Fact]
    public void Create_AddDuplicateEdge_DedupByIdentity()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });
        graph.AddNode(new GraphNode { Id = "B", Type = NodeType.Class, Name = "B" });
        graph.AddEdge(new GraphEdge { SourceId = "A", TargetId = "B", Type = EdgeType.References });
        graph.AddEdge(new GraphEdge { SourceId = "A", TargetId = "B", Type = EdgeType.References }); // same triple

        var snapshot = RelationshipGraph.Create(graph, DefaultRequest());
        // M-3: Aggregate deduplicates by RelationshipId in indexes and metadata.
        Assert.Equal(1, snapshot.Metadata.EdgeCount);
        var outgoing = snapshot.OutgoingOf("A");
        Assert.Single(outgoing);
        Assert.NotNull(outgoing[0].RelationshipId);
    }

    [Fact]
    public void Create_UnknownEdgeEndpoint_ThrowsGraphIntegrityException()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });
        graph.AddEdge(new GraphEdge { SourceId = "A", TargetId = "MISSING", Type = EdgeType.References });

        var ex = Assert.Throws<GraphIntegrityException>(() => RelationshipGraph.Create(graph, DefaultRequest()));
        Assert.NotEmpty(ex.OffendingRelationships);
    }

    [Fact]
    public void Create_UnknownSourceEndpoint_Throws()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "B", Type = NodeType.Class, Name = "B" });
        graph.AddEdge(new GraphEdge { SourceId = "GHOST", TargetId = "B", Type = EdgeType.Calls });

        Assert.Throws<GraphIntegrityException>(() => RelationshipGraph.Create(graph, DefaultRequest()));
    }

    [Fact]
    public void UnderlyingGraph_ReturnsSameReference()
    {
        var graph = BuildSimpleGraph();
        var snapshot = RelationshipGraph.Create(graph, DefaultRequest());
        Assert.Same(graph, snapshot.UnderlyingGraph);
    }

    [Fact]
    public void Queries_DoNotMutate_Snapshot()
    {
        var graph = BuildSimpleGraph();
        var snapshot = RelationshipGraph.Create(graph, DefaultRequest());

        var nodeCountBefore = snapshot.Nodes.Count();
        var edgeCountBefore = snapshot.Edges.Count();

        // Perform read operations
        _ = snapshot.OutgoingOf("A");
        _ = snapshot.IncomingOf("B");
        _ = snapshot.UnderlyingGraph.TryGetNode("A", out _);

        Assert.Equal(nodeCountBefore, snapshot.Nodes.Count());
        Assert.Equal(edgeCountBefore, snapshot.Edges.Count());
    }

    [Fact]
    public void OutgoingOf_ReturnsAnnotatedEdges()
    {
        var graph = BuildSimpleGraph();
        var snapshot = RelationshipGraph.Create(graph, DefaultRequest());

        var outgoing = snapshot.OutgoingOf("A");
        Assert.Single(outgoing);
        Assert.NotNull(outgoing[0].RelationshipId);
        Assert.StartsWith("rel_", outgoing[0].RelationshipId!);
    }

    [Fact]
    public void IncomingOf_ReturnsAnnotatedEdges()
    {
        var graph = BuildSimpleGraph();
        var snapshot = RelationshipGraph.Create(graph, DefaultRequest());

        var incoming = snapshot.IncomingOf("B");
        Assert.Single(incoming);
        Assert.NotNull(incoming[0].RelationshipId);
    }
}
