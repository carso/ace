using System.Security.Cryptography;
using System.Text;
using Ace.Core.Models;

namespace Ace.Core.Graph;

/// <summary>
/// Named, immutable snapshot aggregate wrapping an ICodeGraph (ADR-002, REQ-DC001-10).
/// Provides content-addressed identity, metadata, O(deg) edge indexing and referential-integrity validation.
/// </summary>
public sealed class RelationshipGraph
{
    private readonly ICodeGraph _graph;
    private readonly Dictionary<string, List<GraphEdge>> _bySource;
    private readonly Dictionary<string, List<GraphEdge>> _byTarget;

    public string GraphId => Metadata.GraphId;
    public GraphMetadata Metadata { get; }

    /// <summary>Underlying graph handed to analysis engines unchanged (ADR-002).</summary>
    public ICodeGraph UnderlyingGraph => _graph;

    public IEnumerable<GraphNode> Nodes => _graph.GetNodes();
    public IEnumerable<GraphEdge> Edges => _graph.GetEdges();

    private RelationshipGraph(ICodeGraph graph, GraphMetadata metadata,
        Dictionary<string, List<GraphEdge>> bySource,
        Dictionary<string, List<GraphEdge>> byTarget)
    {
        _graph = graph;
        Metadata = metadata;
        _bySource = bySource;
        _byTarget = byTarget;
    }

    /// <summary>
    /// Factory: validates referential integrity, builds edge indexes, computes GraphId (ADR-003).
    /// Throws GraphIntegrityException if any edge references an unknown node (REQ-DC001-20c).
    /// Enforces ADR-006: RepositoryRevision, AnalyzerVersion and RepositoryRoot must be non-empty.
    /// </summary>
    public static RelationshipGraph Create(ICodeGraph graph, GraphMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(metadata);

        // ADR-006 self-validation: contract fields must never be empty (M-6).
        ArgumentException.ThrowIfNullOrWhiteSpace(metadata.RepositoryRevision);
        ArgumentException.ThrowIfNullOrWhiteSpace(metadata.AnalyzerVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(metadata.RepositoryRoot);

        var nodeIds = new HashSet<string>(graph.GetNodes().Select(n => n.Id), StringComparer.Ordinal);
        var edges = graph.GetEdges();

        // Referential integrity gate
        var offenders = new List<string>();
        foreach (var edge in edges)
        {
            var rid = edge.RelationshipId ?? ComputeRelationshipId(edge.SourceId, edge.Type, edge.TargetId);
            if (!nodeIds.Contains(edge.SourceId) || !nodeIds.Contains(edge.TargetId))
            {
                offenders.Add(rid);
            }
        }

        if (offenders.Count > 0)
        {
            throw new GraphIntegrityException(
                $"Graph contains {offenders.Count} edge(s) referencing unknown nodes.")
            {
                OffendingRelationships = offenders
            };
        }

        // Build edge indexes with relationship IDs — dedup by RelationshipId (M-3)
        var bySource = new Dictionary<string, List<GraphEdge>>(StringComparer.Ordinal);
        var byTarget = new Dictionary<string, List<GraphEdge>>(StringComparer.Ordinal);
        var seenRids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var edge in edges)
        {
            var rid = edge.RelationshipId ?? ComputeRelationshipId(edge.SourceId, edge.Type, edge.TargetId);
            if (!seenRids.Add(rid))
                continue; // skip duplicate RelationshipId (M-3)

            var annotated = edge with { RelationshipId = rid };

            if (!bySource.TryGetValue(annotated.SourceId, out var outList))
            {
                outList = [];
                bySource[annotated.SourceId] = outList;
            }
            outList.Add(annotated);

            if (!byTarget.TryGetValue(annotated.TargetId, out var inList))
            {
                inList = [];
                byTarget[annotated.TargetId] = inList;
            }
            inList.Add(annotated);
        }

        // Compute content-addressed GraphId (ADR-003): g_ + sha256(sortedNodeIds ⊕ sortedRelationshipIds)[0..16]
        var sortedNodeIds = nodeIds.OrderBy(id => id, StringComparer.Ordinal).ToList();
        var sortedRelIds = seenRids.OrderBy(id => id, StringComparer.Ordinal).ToList();
        var graphId = ComputeGraphId(sortedNodeIds, sortedRelIds);

        // Update metadata with computed graph ID and counts (EdgeCount = deduped set)
        var finalMetadata = metadata with
        {
            GraphId = graphId,
            NodeCount = nodeIds.Count,
            EdgeCount = seenRids.Count
        };

        return new RelationshipGraph(graph, finalMetadata, bySource, byTarget);
    }

    /// <summary>Convenience factory from build request parameters.</summary>
    public static RelationshipGraph Create(ICodeGraph graph, GraphBuildRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var metadata = new GraphMetadata
        {
            GraphId = string.Empty, // will be computed in Create
            RepositoryRoot = request.RepositoryRoot,
            RepositoryRevision = request.RepositoryRevision,
            AnalyzerVersion = request.AnalyzerVersion,
            SchemaVersion = GraphSchema.CurrentVersion,
            BuiltAtUtc = request.BuiltAtUtc,
            NodeCount = 0,
            EdgeCount = 0
        };

        return Create(graph, metadata);
    }

    /// <summary>O(deg) outgoing edges for a node (with RelationshipId annotated).</summary>
    internal IReadOnlyList<GraphEdge> OutgoingOf(string nodeId)
        => _bySource.TryGetValue(nodeId, out var list) ? list : [];

    /// <summary>O(deg) incoming edges for a node (with RelationshipId annotated).</summary>
    internal IReadOnlyList<GraphEdge> IncomingOf(string nodeId)
        => _byTarget.TryGetValue(nodeId, out var list) ? list : [];

    /// <summary>All annotated outgoing edges (for snapshot serialization).</summary>
    internal IReadOnlyDictionary<string, List<GraphEdge>> OutgoingIndex => _bySource;

    /// <summary>All annotated incoming edges (for snapshot serialization).</summary>
    internal IReadOnlyDictionary<string, List<GraphEdge>> TargetIndex => _byTarget;

    // ─── Deterministic ID computation (ADR-003) ─────────────────────────────

    /// <summary>
    /// rel_ + Hex(sha256(sourceId + "\u001f" + typeOrdinal + "\u001f" + targetId))[0..16]
    /// </summary>
    public static string ComputeRelationshipId(string sourceId, EdgeType type, string targetId)
    {
        var input = sourceId + "\u001f" + (int)type + "\u001f" + targetId;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return "rel_" + Convert.ToHexString(hash).ToLowerInvariant()[..16];
    }

    /// <summary>
    /// g_ + Hex(sha256(sortedNodeIds ⊕ sortedRelationshipIds))[0..16]
    /// </summary>
    private static string ComputeGraphId(List<string> sortedNodeIds, List<string> sortedRelationshipIds)
    {
        var sb = new StringBuilder();
        foreach (var id in sortedNodeIds)
        {
            sb.Append(id).Append('\u001e');
        }
        sb.Append('\u001d');
        foreach (var id in sortedRelationshipIds)
        {
            sb.Append(id).Append('\u001e');
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return "g_" + Convert.ToHexString(hash).ToLowerInvariant()[..16];
    }
}

/// <summary>Parameters for building a RelationshipGraph snapshot (GraphBuilder extension).</summary>
public sealed record GraphBuildRequest(
    string RepositoryRoot,
    string RepositoryRevision,
    string AnalyzerVersion,
    DateTime BuiltAtUtc);
