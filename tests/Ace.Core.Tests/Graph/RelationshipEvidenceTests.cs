using Ace.Core.Graph;
using Ace.Core.Models;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// m-3 (REQ-DC001-16): <c>GraphEvidence</c> is no longer a dead type — it is composed by
/// <see cref="RelationshipVocabulary.ToEvidence"/> and served by
/// <see cref="GraphQueryService.GetRelationshipEvidence"/> (consumed by the facade's
/// <c>GetRelationshipEvidenceAsync</c>).
/// </summary>
public sealed class RelationshipEvidenceTests
{
    private const string SourceId = "P1:N.Alpha";
    private const string TargetId = "P1:N.Beta";
    private const string ThirdId = "P1:N.Gamma";

    private static GraphEdge NewEdge(string? relationshipId = null) => new()
    {
        SourceId = SourceId,
        TargetId = TargetId,
        Type = EdgeType.Implements,
        Confidence = Confidence.Calculated,
        ConfidenceScore = 0.8,
        Evidence = "base-list",
        Location = "src/Alpha.cs:7",
        Analyzer = "csharp-roslyn/1.0",
        RelationshipId = relationshipId,
    };

    private static GraphNode SourceNode() => new() { Id = SourceId, Type = NodeType.Class, Name = "Alpha", Project = "P1" };

    private static GraphNode TargetNode() => new() { Id = TargetId, Type = NodeType.Interface, Name = "Beta", Project = "P1" };

    private static GraphNode ThirdNode() => new() { Id = ThirdId, Type = NodeType.Method, Name = "Gamma", Project = "P2" };

    private static RelationshipGraph BuildSnapshot()
    {
        var graph = new InMemoryCodeGraph();
        graph.AddNode(SourceNode());
        graph.AddNode(TargetNode());
        graph.AddNode(ThirdNode());
        graph.AddEdge(NewEdge());
        graph.AddEdge(new GraphEdge { SourceId = TargetId, TargetId = ThirdId, Type = EdgeType.Contains });
        return RelationshipGraph.Create(graph, new GraphBuildRequest("/test/repo", "rev1", "1.0.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
    }

    // ─── Mapper ────────────────────────────────────────────────────────────────

    [Fact]
    public void ToEvidence_ProjectsEdgeFieldsAndEndpointIds()
    {
        var edge = NewEdge();

        var evidence = RelationshipVocabulary.ToEvidence(edge, SourceNode(), TargetNode());

        Assert.Equal(
            RelationshipGraph.ComputeRelationshipId(SourceId, EdgeType.Implements, TargetId),
            evidence.RelationshipId);
        Assert.Equal(SourceId, evidence.SourceId);
        Assert.Equal(TargetId, evidence.TargetId);
        Assert.Equal(EdgeType.Implements, evidence.Relationship);
        Assert.Equal(Confidence.Calculated, evidence.DiscoveryMethod);
        Assert.Equal(edge.Confidence, evidence.DiscoveryMethod);
        Assert.Equal(0.8, evidence.ConfidenceScore);
        Assert.Equal("base-list", evidence.Evidence);
        Assert.Equal("src/Alpha.cs:7", evidence.Location);
        Assert.Equal("csharp-roslyn/1.0", evidence.Analyzer);
    }

    [Fact]
    public void ToEvidence_PrefersAnnotatedRelationshipId()
    {
        var annotated = NewEdge(relationshipId: "rel_aaaaaaaaaaaaaaaa");

        var evidence = RelationshipVocabulary.ToEvidence(annotated, SourceNode(), TargetNode());

        Assert.Equal("rel_aaaaaaaaaaaaaaaa", evidence.RelationshipId);
    }

    [Fact]
    public void ToEvidence_IsDeterministic()
    {
        var first = RelationshipVocabulary.ToEvidence(NewEdge(), SourceNode(), TargetNode());
        var second = RelationshipVocabulary.ToEvidence(NewEdge(), SourceNode(), TargetNode());

        Assert.Equal(first, second);
    }

    [Fact]
    public void ToEvidence_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => RelationshipVocabulary.ToEvidence(null!, SourceNode(), TargetNode()));
        Assert.Throws<ArgumentNullException>(() => RelationshipVocabulary.ToEvidence(NewEdge(), null!, TargetNode()));
        Assert.Throws<ArgumentNullException>(() => RelationshipVocabulary.ToEvidence(NewEdge(), SourceNode(), null!));
    }

    // ─── Query-service lookup (the production consumer of the mapper) ──────────

    [Fact]
    public void GetRelationshipEvidence_KnownId_ReturnsProjectionMatchingEdge()
    {
        var query = new GraphQueryService(BuildSnapshot());
        var edge = query.GetOutgoingRelationships(SourceId).Relationships.Single();

        var evidence = query.GetRelationshipEvidence(edge.RelationshipId);

        Assert.NotNull(evidence);
        Assert.Equal(edge.RelationshipId, evidence!.RelationshipId);
        Assert.Equal(edge.SourceId, evidence.SourceId);
        Assert.Equal(edge.TargetId, evidence.TargetId);
        Assert.Equal(edge.Relationship, evidence.Relationship);
        Assert.Equal(edge.DiscoveryMethod, evidence.DiscoveryMethod);
        Assert.Equal(edge.ConfidenceScore, evidence.ConfidenceScore);
        Assert.Equal(edge.Evidence, evidence.Evidence);
        Assert.Equal(edge.Location, evidence.Location);
    }

    [Fact]
    public void GetRelationshipEvidence_UnknownId_ReturnsNull()
    {
        var query = new GraphQueryService(BuildSnapshot());

        Assert.Null(query.GetRelationshipEvidence("rel_0000000000000000"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void GetRelationshipEvidence_BlankId_IsRejected(string relationshipId)
    {
        var query = new GraphQueryService(BuildSnapshot());

        Assert.Throws<ArgumentException>(() => query.GetRelationshipEvidence(relationshipId));
    }

    [Fact]
    public void GetRelationshipEvidence_QueriesDoNotMutateSnapshot()
    {
        var snapshot = BuildSnapshot();
        var query = new GraphQueryService(snapshot);
        var rid = query.GetOutgoingRelationships(SourceId).Relationships[0].RelationshipId;

        var edgesBefore = snapshot.Edges.Count();
        _ = query.GetRelationshipEvidence(rid);
        _ = query.GetRelationshipEvidence(rid);

        Assert.Equal(edgesBefore, snapshot.Edges.Count());
        Assert.Equal(edgesBefore, snapshot.OutgoingIndex.Sum(entry => entry.Value.Count));
    }
}
