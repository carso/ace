namespace Ace.Core.Graph;

/// <summary>
/// Thrown when a RelationshipGraph snapshot contains edges referencing unknown node ids
/// (REQ-DC001-20c: referential integrity gate). Surfaces through ToolInvoker as invalid_argument.
/// </summary>
public sealed class GraphIntegrityException : InvalidOperationException
{
    public GraphIntegrityException(string message) : base(message) { }

    /// <summary>The offending relationship identifiers that reference unknown nodes.</summary>
    public IReadOnlyList<string> OffendingRelationships { get; init; } = [];
}
