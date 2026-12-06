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
    /// Documentation note: the ACE-DC-001 spec name GraphNodeType is satisfied by the existing
    /// NodeType enum (Models/GraphModel.cs) — no second node-type enum is introduced (ADR-001,
    /// reuse constraint REQ-DC001-02). See docs/ACE-DC001-graph-domain-model.md §2 for the mapping.
    /// </summary>
    public const string GraphNodeTypeAliasNote = "GraphNodeType is an alias of NodeType.";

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
