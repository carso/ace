using Ace.Core.Graph;
using Ace.Core.Models;
using Ace.Core.Services;
using Microsoft.Extensions.Logging;

namespace Ace.Core.Tests.Services;

/// <summary>
/// N-2: the defensive <c>GraphIntegrityException</c> path of snapshot attachment
/// (<see cref="AceEngineFacade.BuildSnapshotSafely"/>, used by the private
/// <c>AttachSnapshot</c>) is exercised with a fake <see cref="ICodeGraph"/> that emits a
/// dangling edge — a shape no analyzer produces, so it can only be driven through the seam.
/// A regression that removes the absorption fails loudly here.
/// </summary>
public sealed class AceEngineFacadeSnapshotTests
{
    private static GraphMetadata Metadata() => new()
    {
        GraphId = string.Empty, // recomputed by RelationshipGraph.Create (ADR-003)
        RepositoryRoot = "/test/repo",
        RepositoryRevision = "rev1",
        AnalyzerVersion = "1.0.0",
        SchemaVersion = GraphSchema.CurrentVersion,
        BuiltAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void BuildSnapshotSafely_DanglingEdge_ReturnsNullSnapshotAndNullQuery()
    {
        var logger = new RecordingLogger<AceEngineFacade>();

        var (snapshot, query) = AceEngineFacade.BuildSnapshotSafely(new DanglingEdgeGraph(), Metadata(), logger);

        // Session state after attachment: no snapshot, no query service — i.e. every graph
        // query reports "not initialised" while the raw ICodeGraph keeps serving legacy calls.
        Assert.Null(snapshot);
        Assert.Null(query);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("Graph integrity violation during snapshot attachment; using raw graph", entry.Message, StringComparison.Ordinal);
        Assert.True(entry.State.ContainsKey("{OriginalFormat}"));
    }

    [Fact]
    public void BuildSnapshotSafely_ValidGraph_ReturnsSnapshotAndBoundQuery()
    {
        var logger = new RecordingLogger<AceEngineFacade>();
        var graph = new DanglingEdgeGraph(allowValidShape: true);

        var (snapshot, query) = AceEngineFacade.BuildSnapshotSafely(graph, Metadata(), logger);

        Assert.NotNull(snapshot);
        Assert.NotNull(query);
        Assert.StartsWith("g_", snapshot!.GraphId);
        Assert.Equal(2, snapshot.Metadata.NodeCount);
        Assert.Equal(1, snapshot.Metadata.EdgeCount);
        Assert.True(query!.GetNode(DanglingEdgeGraph.NodeId).Found);
        Assert.Empty(logger.Entries); // the happy path logs nothing
    }

    /// <summary>
    /// Fake <see cref="ICodeGraph"/> seam (mirrors the fixture-graph pattern used by the
    /// persistence tests): one node plus one edge whose target is absent, or — with
    /// <paramref name="allowValidShape"/> — the same shape with the target node present.
    /// </summary>
    private sealed class DanglingEdgeGraph : ICodeGraph
    {
        public const string NodeId = "P1:N.Alpha";

        private const string MissingTargetId = "P1:N.Missing";

        private readonly InMemoryCodeGraph _inner = new();

        public DanglingEdgeGraph(bool allowValidShape = false)
        {
            _inner.AddNode(new GraphNode { Id = NodeId, Type = NodeType.Class, Name = "Alpha", Project = "P1" });
            if (allowValidShape)
            {
                _inner.AddNode(new GraphNode { Id = MissingTargetId, Type = NodeType.Interface, Name = "Beta", Project = "P1" });
            }

            _inner.AddEdge(new GraphEdge
            {
                SourceId = NodeId,
                TargetId = MissingTargetId, // dangling when allowValidShape is false
                Type = EdgeType.References,
                Confidence = Confidence.Observed,
            });
        }

        public void AddNode(GraphNode node) => _inner.AddNode(node);

        public void AddEdge(GraphEdge edge) => _inner.AddEdge(edge);

        public bool TryGetNode(string id, out GraphNode? node) => _inner.TryGetNode(id, out node);

        public GraphNode GetNode(string id) => _inner.GetNode(id);

        public IReadOnlyCollection<GraphNode> GetNodes() => _inner.GetNodes();

        public IReadOnlyCollection<GraphEdge> GetEdges() => _inner.GetEdges();

        public IReadOnlyList<GraphNode> GetNeighbors(
            string nodeId,
            IReadOnlyCollection<EdgeType>? edgeTypes = null,
            EdgeDirection direction = EdgeDirection.Both)
            => _inner.GetNeighbors(nodeId, edgeTypes, direction);

        public IReadOnlyList<GraphNode> FindNodesByName(string query) => _inner.FindNodesByName(query);

        public IReadOnlyDictionary<string, int> TransitiveClosure(
            IEnumerable<string> seedIds,
            IReadOnlyCollection<EdgeType>? edgeTypes = null,
            EdgeDirection direction = EdgeDirection.Outgoing,
            int maxDepth = 3,
            int maxVisits = 10_000)
            => _inner.TransitiveClosure(seedIds, edgeTypes, direction, maxDepth, maxVisits);
    }
}
