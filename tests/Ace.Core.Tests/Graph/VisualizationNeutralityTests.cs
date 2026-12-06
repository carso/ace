using System.Reflection;
using Ace.Core.Graph;
using Ace.Core.Models;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// Reflection guard: no banned visualization property names exist on new DTO types
/// (REQ-DC001-52, NFR-02).
/// </summary>
public sealed class VisualizationNeutralityTests
{
    private static readonly string[] BannedNames =
    [
        "x", "y", "position", "layout", "colour", "color", "fill", "stroke",
        "size", "weight", "renderer", "visual", "glyph", "shape", "style", "theme"
    ];

    private static readonly Type[] DtoTypes =
    [
        typeof(GraphNodeView),
        typeof(GraphEdgeView),
        typeof(GraphSnapshot),
        typeof(NodeResult),
        typeof(RelationshipListResult),
        typeof(NodeSetResult),
        typeof(ExpandResult),
        typeof(PathResult),
        typeof(GraphQueryFilters),
        typeof(GraphMetadata),
        typeof(GraphEvidence), // m-2: include GraphEvidence in neutrality guard
    ];

    [Theory]
    [MemberData(nameof(DtoPropertyTestData))]
    public void NoBannedVisualizationProperty(Type dtoType, string propertyName)
    {
        Assert.NotNull(dtoType); // suppress xUnit1026: parameter is used in diagnostic output
        Assert.DoesNotContain(propertyName.ToLowerInvariant(), BannedNames);
    }

    public static IEnumerable<object[]> DtoPropertyTestData()
    {
        foreach (var type in DtoTypes)
        {
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                yield return [type, prop.Name];
            }
        }
    }

    [Fact]
    public void GraphEdgeView_HasExpectedProperties()
    {
        var props = typeof(GraphEdgeView).GetProperties().Select(p => p.Name).ToList();
        // Ensure none are in banned list (case-insensitive)
        foreach (var prop in props)
        {
            Assert.DoesNotContain(prop.ToLowerInvariant(), BannedNames);
        }
    }

    [Fact]
    public void GraphNodeView_HasExpectedProperties()
    {
        var props = typeof(GraphNodeView).GetProperties().Select(p => p.Name).ToList();
        foreach (var prop in props)
        {
            Assert.DoesNotContain(prop.ToLowerInvariant(), BannedNames);
        }
    }
}
