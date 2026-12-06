using Ace.Core.Graph;
using Ace.Core.Models;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// Tests for GraphMetadata completeness and RepositoryRevision stability
/// (REQ-DC001-12, ADR-006).
/// </summary>
public sealed class GraphMetadataTests
{
    [Fact]
    public void FreshlyBuiltGraph_AllFieldsNonNull()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "N1", Type = NodeType.Class, Name = "N1" });
        graph.AddNode(new GraphNode { Id = "N2", Type = NodeType.Class, Name = "N2" });
        graph.AddEdge(new GraphEdge { SourceId = "N1", TargetId = "N2", Type = EdgeType.Contains });

        var request = new GraphBuildRequest("/root", "sha123", "1.2.3", new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc));
        var snapshot = RelationshipGraph.Create(graph, request);

        var meta = snapshot.Metadata;
        Assert.False(string.IsNullOrEmpty(meta.GraphId));
        Assert.Equal("/root", meta.RepositoryRoot);
        Assert.Equal("sha123", meta.RepositoryRevision);
        Assert.Equal("1.2.3", meta.AnalyzerVersion);
        Assert.Equal(GraphSchema.CurrentVersion, meta.SchemaVersion);
        Assert.Equal(new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc), meta.BuiltAtUtc);
        Assert.Equal(2, meta.NodeCount);
        Assert.Equal(1, meta.EdgeCount);
    }

    [Fact]
    public void RepositoryRevision_NeverEmpty_GitFallback()
    {
        // ADR-006: never empty — use content hash "ch:<hash>" or "unknown" as last resort
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });

        // Content-hash revision
        var req = new GraphBuildRequest("/repo", "ch:abcdef1234567890", "0.1.0", DateTime.UtcNow);
        var snapshot = RelationshipGraph.Create(graph, req);
        Assert.False(string.IsNullOrEmpty(snapshot.Metadata.RepositoryRevision));
        Assert.StartsWith("ch:", snapshot.Metadata.RepositoryRevision);
    }

    [Fact]
    public void SchemaVersion_Defaults_CurrentVersion()
    {
        Assert.Equal(1, GraphSchema.CurrentVersion);
        var meta = new GraphMetadata
        {
            GraphId = "g_test",
            RepositoryRoot = "/r",
            RepositoryRevision = "rev",
            AnalyzerVersion = "0.1.0",
            BuiltAtUtc = DateTime.UtcNow
        };
        Assert.Equal(1, meta.SchemaVersion);
    }

    [Fact]
    public void GraphId_StartsWithG_Prefix_Has16Hex()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "Z", Type = NodeType.Class, Name = "Z" });
        var snapshot = RelationshipGraph.Create(graph, new GraphBuildRequest("/r", "r", "1", DateTime.UtcNow));

        Assert.StartsWith("g_", snapshot.GraphId);
        Assert.Equal(18, snapshot.GraphId.Length); // "g_" + 16 hex
        var hex = snapshot.GraphId[2..];
        Assert.Matches("^[0-9a-f]{16}$", hex);
    }

    // ─── M-6: ADR-006 self-validation negative tests ─────────────────────────────────

    [Fact]
    public void Create_EmptyRepositoryRevision_Throws()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });

        var req = new GraphBuildRequest("/repo", "", "0.1.0", DateTime.UtcNow);
        Assert.Throws<ArgumentException>(() => RelationshipGraph.Create(graph, req));
    }

    [Fact]
    public void Create_EmptyAnalyzerVersion_Throws()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });

        var req = new GraphBuildRequest("/repo", "rev1", "", DateTime.UtcNow);
        Assert.Throws<ArgumentException>(() => RelationshipGraph.Create(graph, req));
    }

    [Fact]
    public void Create_EmptyRepositoryRoot_Throws()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });

        var req = new GraphBuildRequest("", "rev1", "0.1.0", DateTime.UtcNow);
        Assert.Throws<ArgumentException>(() => RelationshipGraph.Create(graph, req));
    }
}
