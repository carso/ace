using System.Text.Json;
using Ace.Core.Graph;
using Ace.Core.Models;
using Ace.Core.Platform;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// Tests for JsonGraphStore persistence with metadata, schema gates, legacy loading,
/// determinism and round-trip (REQ-DC001-40, 41, 42, NFR-11).
/// </summary>
public sealed class GraphPersistenceMetadataTests : IDisposable
{
    private readonly string _tempDir;
    private readonly JsonGraphStore _store;
    private readonly FileSystemService _fs;

    public GraphPersistenceMetadataTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ace-graph-test-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempDir);
        _fs = new FileSystemService();
        _store = new JsonGraphStore(_fs);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }

    private RelationshipGraph BuildTestGraph(DateTime? builtAtUtc = null)
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "P1:N.A", Type = NodeType.Class, Name = "A", Project = "P1" });
        graph.AddNode(new GraphNode { Id = "P1:N.B", Type = NodeType.Interface, Name = "B", Project = "P1" });
        graph.AddEdge(new GraphEdge { SourceId = "P1:N.A", TargetId = "P1:N.B", Type = EdgeType.Implements, Confidence = Confidence.Calculated });
        return RelationshipGraph.Create(graph, new GraphBuildRequest(_tempDir, "abc", "0.1.0", builtAtUtc ?? new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void Save_WithMetadata_RoundTripsCorrectly()
    {
        var snapshot = BuildTestGraph();
        _store.Save(snapshot, _tempDir);

        var policy = new GraphLoadPolicy(GraphSchema.CurrentVersion, "0.1.0", _tempDir);
        var loaded = _store.LoadGraph(_tempDir, policy);

        Assert.NotNull(loaded);
        Assert.Equal(snapshot.GraphId, loaded!.GraphId);
        Assert.Equal(snapshot.Metadata.RepositoryRevision, loaded.Metadata.RepositoryRevision);
        Assert.Equal(2, loaded.Metadata.NodeCount);
        Assert.Equal(1, loaded.Metadata.EdgeCount);
    }

    [Fact]
    public void Save_LegacyFile_NoMetadataBlock_LoadsWithDefaults()
    {
        // Write a legacy-style graph.json without metadata block
        var legacy = new
        {
            repository = _tempDir,
            nodes = new[]
            {
                new { id = "X", type = "Class", name = "X", filePath = (string?)null, @project = (string?)null, @namespace = (string?)null, metadata = new { } }
            },
            edges = new[]
            {
                new { sourceId = "X", targetId = "X", type = "Contains", confidence = "Observed", confidenceScore = 1.0, evidence = (string?)null, location = (string?)null, analyzer = (string?)null, createdAt = (DateTime?)null, relationshipId = (string?)null }
            }
        };

        var json = JsonSerializer.Serialize(legacy, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        var aceDir = Path.Combine(_tempDir, ".ace");
        Directory.CreateDirectory(aceDir);
        File.WriteAllText(Path.Combine(aceDir, "graph.json"), json);

        var policy = new GraphLoadPolicy(GraphSchema.CurrentVersion, "0.1.0", _tempDir);
        var loaded = _store.LoadGraph(_tempDir, policy);

        // Legacy file loads but is effectively stale (metadata has "unknown" analyzer)
        Assert.NotNull(loaded);
    }

    [Fact]
    public void LoadGraph_SchemaVersionMismatch_ReturnsNull()
    {
        var snapshot = BuildTestGraph();
        _store.Save(snapshot, _tempDir);

        // Load with different schema version
        var policy = new GraphLoadPolicy(999, "0.1.0", _tempDir);
        var loaded = _store.LoadGraph(_tempDir, policy);
        Assert.Null(loaded);
    }

    [Fact]
    public void LoadGraph_AnalyzerVersionMismatch_ReturnsNull()
    {
        var snapshot = BuildTestGraph();
        _store.Save(snapshot, _tempDir);

        var policy = new GraphLoadPolicy(GraphSchema.CurrentVersion, "99.0.0", _tempDir);
        var loaded = _store.LoadGraph(_tempDir, policy);
        Assert.Null(loaded);
    }

    [Fact]
    public void LoadGraph_ForeignRepository_ReturnsNull()
    {
        var snapshot = BuildTestGraph();
        _store.Save(snapshot, _tempDir);

        var policy = new GraphLoadPolicy(GraphSchema.CurrentVersion, "0.1.0", "/some/other/path");
        var loaded = _store.LoadGraph("/some/other/path", policy);
        Assert.Null(loaded);
    }

    [Fact]
    public void Save_EdgesSortedByRelationshipId()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "A", Type = NodeType.Class, Name = "A" });
        graph.AddNode(new GraphNode { Id = "B", Type = NodeType.Class, Name = "B" });
        graph.AddNode(new GraphNode { Id = "C", Type = NodeType.Class, Name = "C" });
        graph.AddEdge(new GraphEdge { SourceId = "C", TargetId = "A", Type = EdgeType.References });
        graph.AddEdge(new GraphEdge { SourceId = "A", TargetId = "B", Type = EdgeType.Calls });
        graph.AddEdge(new GraphEdge { SourceId = "B", TargetId = "C", Type = EdgeType.Uses });

        var snapshot = RelationshipGraph.Create(graph, new GraphBuildRequest(_tempDir, "r", "0.1.0", DateTime.UtcNow));
        _store.Save(snapshot, _tempDir);

        // Read raw JSON and verify edges are sorted by relationshipId
        var rawJson = File.ReadAllText(Path.Combine(_tempDir, ".ace", "graph.json"));
        using var doc = JsonDocument.Parse(rawJson);
        var edgesEl = doc.RootElement.GetProperty("edges");
        var relIds = edgesEl.EnumerateArray()
            .Select(e => e.GetProperty("relationshipId").GetString()!)
            .ToList();

        var sorted = relIds.OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal(sorted, relIds);
    }

    [Fact]
    public void Save_Existing_ICodeGraph_Overload_StillWorks()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(new GraphNode { Id = "N", Type = NodeType.Class, Name = "N" });
        _store.Save(graph, _tempDir);

        var loaded = _store.Load(_tempDir);
        Assert.NotNull(loaded);
        Assert.Single(loaded!.GetNodes());
    }

    // ─── B-1: Previously-fabricated tests, now genuine ─────────────────────────────────

    [Fact]
    public void TwoBuilds_UnchangedRepo_ByteEqualModuloBuiltAt()
    {
        // REQ-DC001-21 AC1 / NFR-01: byte-equal determinism (excluding builtAtUtc)
        var snapshot1 = BuildTestGraph();
        _store.Save(snapshot1, _tempDir);
        var json1 = File.ReadAllText(Path.Combine(_tempDir, ".ace", "graph.json"));

        // Rebuild with same graph content but different timestamp
        var snapshot2 = BuildTestGraph(builtAtUtc: new DateTime(2026, 7, 15, 10, 30, 0, DateTimeKind.Utc));
        _store.Save(snapshot2, _tempDir);
        var json2 = File.ReadAllText(Path.Combine(_tempDir, ".ace", "graph.json"));

        // Normalize builtAtUtc for comparison
        static string StripTimestamp(string j) =>
            System.Text.RegularExpressions.Regex.Replace(j, @"""builtAtUtc"":\s*""[^""]+""", @"""builtAtUtc"":""X""");

        Assert.Equal(StripTimestamp(json1), StripTimestamp(json2));
    }

    [Fact]
    public void TwoBuilds_SingleGraphFile()
    {
        // REQ-DC001-42: no *.tmp.* / graph-*.json side files after two builds
        var snapshot = BuildTestGraph();
        _store.Save(snapshot, _tempDir);
        _store.Save(snapshot, _tempDir); // second build

        var aceDir = Path.Combine(_tempDir, ".ace");
        var files = Directory.GetFiles(aceDir);
        // Only graph.json should exist (no temp files, no side files)
        foreach (var f in files)
        {
            var name = Path.GetFileName(f);
            Assert.False(name.Contains(".tmp."), $"Temp file '{name}' found after builds");
            Assert.False(name != "graph.json" && name.StartsWith("graph"), $"Side file '{name}' found after builds");
        }
        Assert.Contains(files, f => Path.GetFileName(f) == "graph.json");
    }

    [Fact]
    public void Save_EdgeCount_MatchesPersistedArrayLength()
    {
        // M-3 + M-8: metadata.edgeCount must equal the actual persisted edges array length
        var snapshot = BuildTestGraph();
        _store.Save(snapshot, _tempDir);

        var rawJson = File.ReadAllText(Path.Combine(_tempDir, ".ace", "graph.json"));
        using var doc = JsonDocument.Parse(rawJson);
        var edgesArray = doc.RootElement.GetProperty("edges");
        var edgeCountInMetadata = doc.RootElement.GetProperty("metadata").GetProperty("edgeCount").GetInt32();

        var actualEdgeCount = 0;
        foreach (var _ in edgesArray.EnumerateArray()) actualEdgeCount++;

        Assert.Equal(edgeCountInMetadata, actualEdgeCount);
    }
}
