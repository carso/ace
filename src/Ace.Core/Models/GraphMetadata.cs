namespace Ace.Core.Models;

/// <summary>Static holder for graph schema versioning (ADR-004).</summary>
public static class GraphSchema
{
    /// <summary>Current persisted-schema version. Increment on incompatible shape changes.</summary>
    public const int CurrentVersion = 1;
}

/// <summary>Identity + provenance stamped on every RelationshipGraph snapshot (REQ-DC001-12).</summary>
public sealed record GraphMetadata
{
    /// <summary>Content-addressed graph identifier (ADR-003).</summary>
    public required string GraphId { get; init; }

    /// <summary>Canonical repository root path.</summary>
    public required string RepositoryRoot { get; init; }

    /// <summary>Git HEAD sha OR content hash, never empty (ADR-006 / Q6).</summary>
    public required string RepositoryRevision { get; init; }

    /// <summary>RepositoryIndex.CurrentAnalyzerVersion.</summary>
    public required string AnalyzerVersion { get; init; }

    /// <summary>Schema version for forward-compatibility gates (ADR-004).</summary>
    public int SchemaVersion { get; init; } = GraphSchema.CurrentVersion;

    /// <summary>UTC timestamp when the graph was built.</summary>
    public required DateTime BuiltAtUtc { get; init; }

    /// <summary>Total node count at build time.</summary>
    public int NodeCount { get; init; }

    /// <summary>Total edge count at build time.</summary>
    public int EdgeCount { get; init; }
}
