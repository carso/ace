using Ace.Core.Models;

namespace Ace.Core.Graph;

/// <summary>
/// Vocabulary aliases and GraphEvidence composition helper (REQ-DC001-13..16, ADR-001).
/// Does NOT introduce new enum types; wire vocabulary (EdgeType/Confidence) remains unchanged.
/// </summary>
public static class RelationshipVocabulary
{
    /// <summary>Documentation note: RelationshipType is an alias of EdgeType (same underlying values/ordinals).</summary>
    public const string RelationshipTypeAliasNote = "RelationshipType is an alias of EdgeType.";

    /// <summary>
    /// DiscoveryMethod is satisfied by Confidence (Observed/Calculated/Inferred) — alias method.
    /// ADR-001 may add Confidence.Manual later; NOT added in this feature.
    /// </summary>
    public static Confidence DiscoveryMethodOf(GraphEdge edge) => edge.Confidence;
}

/// <summary>
/// Read-model DTO composed of existing GraphEdge fields (REQ-DC001-16).
/// Not a new model-layer type — a projection for API consumers.
/// </summary>
public sealed record GraphEvidence(
    string RelationshipId,
    string SourceId,
    string TargetId,
    EdgeType Relationship,
    Confidence DiscoveryMethod,
    double ConfidenceScore,
    string? Evidence,
    string? Location,
    string? Analyzer);
