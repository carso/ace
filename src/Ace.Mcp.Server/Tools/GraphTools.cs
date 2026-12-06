using System.ComponentModel;
using Ace.Core.Graph;
using Ace.Core.Models;
using Ace.Core.Services;
using ModelContextProtocol.Server;

namespace Ace.Mcp.Server.Tools;

/// <summary>Graph and dependency tools (FR-004/FR-005, §8).</summary>
[McpServerToolType]
public sealed class GraphTools
{
    private readonly AceEngineFacade _facade;

    public GraphTools(AceEngineFacade facade)
    {
        _facade = facade;
    }

    [McpServerTool(Name = "ace_dependencies_get")]
    [Description("Retrieve the outgoing dependencies of a symbol (types, projects and packages it depends on).")]
    public Task<string> GetDependencies(
        [Description("Absolute path to the repository root.")]
        string repositoryPath,
        [Description("Symbol name to resolve, e.g. \"CustomerService\".")]
        string symbol,
        CancellationToken cancellationToken = default)
        => ToolInvoker.ExecuteAsync(repositoryPath, async root => await _facade.GetDependenciesAsync(root, symbol, cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "ace_graph_build")]
    [Description("Force a rebuild of the ACE code graph for the repository and persist it under the .ace index path.")]
    public Task<string> BuildGraph(
        [Description("Absolute path to the repository root.")]
        string repositoryPath,
        CancellationToken cancellationToken = default)
        => ToolInvoker.ExecuteAsync(repositoryPath, async root => await _facade.BuildGraphAsync(root, cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "ace_graph_query")]
    [Description("Query the code graph for the neighbors of a node, optionally filtered by edge type and direction.")]
    public Task<string> QueryGraph(
        [Description("Absolute path to the repository root.")]
        string repositoryPath,
        [Description("Graph node id, e.g. \"Customer.Services:Customer.Services.CustomerService\".")]
        string nodeId,
        [Description("Optional edge-type filter. Valid values: Contains, References, Calls, Implements, Inherits, DependsOn, Uses, Tests, Exposes, Configures, Reads, Writes.")]
        string[]? edgeTypes = null,
        [Description("Traversal direction: \"Incoming\", \"Outgoing\" or \"Both\" (default).")]
        string? direction = null,
        CancellationToken cancellationToken = default)
        => ToolInvoker.ExecuteAsync(repositoryPath, async root => await _facade.QueryGraphAsync(
            root, nodeId, ParseEdgeTypes(edgeTypes), ParseDirection(direction), cancellationToken).ConfigureAwait(false));

    // ─── ACE-DC-001 T6: relationship-graph query surface (REQ-DC001-50/51) ────────────

    [McpServerTool(Name = "ace_graph_get")]
    [Description("Return a renderer-neutral snapshot of the relationship graph (nodes + edges + metadata), optionally filtered by project, node types and relationship types.")]
    public Task<string> GetGraph(
        [Description("Absolute path to the repository root.")]
        string repositoryPath,
        [Description("Optional project name filter (exact match against GraphNode.Project).")]
        string? project = null,
        [Description("Optional node-type filter. Valid values: Repository, Solution, Project, Package, Namespace, Class, Interface, Record, Method, Property, Field, Api, Database, Table, StoredProcedure, Test, Configuration.")]
        string[]? nodeTypes = null,
        [Description("Optional relationship (edge) type filter. Valid values: Contains, References, Calls, Implements, Inherits, DependsOn, Uses, Tests, Exposes, Configures, Reads, Writes.")]
        string[]? relationshipTypes = null,
        CancellationToken cancellationToken = default)
        => ToolInvoker.ExecuteAsync(repositoryPath, async root => await _facade.GetGraphAsync(
            root, BuildFilters(nodeTypes, relationshipTypes, project), cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "ace_node_get")]
    [Description("Fetch a single graph node by exact id. Returns { found, node } — not-found is a typed empty, never an error (REQ-DC001-30 AC1).")]
    public Task<string> GetNode(
        [Description("Absolute path to the repository root.")]
        string repositoryPath,
        [Description("Exact graph node id.")]
        string nodeId,
        CancellationToken cancellationToken = default)
        => ToolInvoker.ExecuteAsync(repositoryPath, async root => await _facade.GetNodeAsync(
            root, nodeId, cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "ace_relationships_get")]
    [Description("List relationships incident on a node, in the given direction (incoming | outgoing | both — both returns concatenated incoming then outgoing).")]
    public Task<string> GetRelationships(
        [Description("Absolute path to the repository root.")]
        string repositoryPath,
        [Description("Exact graph node id.")]
        string nodeId,
        [Description("Direction: \"Incoming\", \"Outgoing\" or \"Both\" (default).")]
        string? direction = null,
        [Description("Optional relationship (edge) type filter.")]
        string[]? relationshipTypes = null,
        CancellationToken cancellationToken = default)
        => ToolInvoker.ExecuteAsync(repositoryPath, async root =>
        {
            var dir = ParseDirection(direction);
            var filters = BuildFilters(null, relationshipTypes, null);
            if (dir == EdgeDirection.Incoming)
            {
                return await _facade.GetIncomingRelationshipsAsync(root, nodeId, filters, cancellationToken).ConfigureAwait(false);
            }
            if (dir == EdgeDirection.Outgoing)
            {
                return await _facade.GetOutgoingRelationshipsAsync(root, nodeId, filters, cancellationToken).ConfigureAwait(false);
            }
            var incoming = await _facade.GetIncomingRelationshipsAsync(root, nodeId, filters, cancellationToken).ConfigureAwait(false);
            var outgoing = await _facade.GetOutgoingRelationshipsAsync(root, nodeId, filters, cancellationToken).ConfigureAwait(false);
            var merged = new List<GraphEdgeView>(incoming.Relationships.Count + outgoing.Relationships.Count);
            merged.AddRange(incoming.Relationships);
            merged.AddRange(outgoing.Relationships);
            return new RelationshipListResult(merged, incoming.Truncated || outgoing.Truncated);
        });

    [McpServerTool(Name = "ace_graph_expand")]
    [Description("Expand a neighbourhood sub-graph around a node up to a bounded BFS depth; returns induced nodes + edges with a truncation flag.")]
    public Task<string> ExpandGraph(
        [Description("Absolute path to the repository root.")]
        string repositoryPath,
        [Description("Seed node id.")]
        string nodeId,
        [Description("BFS depth (default 2; 0 returns just the seed).")]
        int? depth = null,
        [Description("Optional relationship (edge) type filter.")]
        string[]? relationshipTypes = null,
        [Description("Optional project name filter.")]
        string? project = null,
        CancellationToken cancellationToken = default)
        => ToolInvoker.ExecuteAsync(repositoryPath, async root => await _facade.ExpandNodeAsync(
            root, nodeId, depth ?? 2, BuildFilters(null, relationshipTypes, project), cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "ace_relationship_path_find")]
    [Description("Find the shortest undirected relationship path between two node ids (single path only — Q3/ADR-007).")]
    public Task<string> FindRelationshipPath(
        [Description("Absolute path to the repository root.")]
        string repositoryPath,
        [Description("Source node id.")]
        string fromId,
        [Description("Destination node id.")]
        string toId,
        [Description("Optional relationship (edge) type filter.")]
        string[]? relationshipTypes = null,
        [Description("Maximum BFS depth (default 3).")]
        int? maxDepth = null,
        CancellationToken cancellationToken = default)
        => ToolInvoker.ExecuteAsync(repositoryPath, async root => await _facade.FindRelationshipPathAsync(
            root, fromId, toId, BuildFilters(null, relationshipTypes, null),
            maxDepth ?? Ace.Core.Graph.GraphQueryService.DefaultMaxDepth, cancellationToken).ConfigureAwait(false));

    private static GraphQueryFilters? BuildFilters(string[]? nodeTypes, string[]? relationshipTypes, string? project)
    {
        var n = ParseNodeTypes(nodeTypes);
        var r = ParseEdgeTypes(relationshipTypes);
        var rList = r is null ? null : (IReadOnlyList<EdgeType>)r.ToList();
        if (n is null && rList is null && string.IsNullOrWhiteSpace(project))
        {
            return null;
        }
        return new GraphQueryFilters(n, rList, string.IsNullOrWhiteSpace(project) ? null : project!);
    }

    private static IReadOnlyList<NodeType>? ParseNodeTypes(string[]? nodeTypes)
    {
        if (nodeTypes is not { Length: > 0 })
        {
            return null;
        }
        var parsed = new List<NodeType>(nodeTypes.Length);
        foreach (var value in nodeTypes)
        {
            if (!Enum.TryParse<NodeType>(value, ignoreCase: true, out var type) || !Enum.IsDefined(type))
            {
                throw new ArgumentException(
                    $"Unknown nodeType '{value}'. Valid values: {string.Join(", ", Enum.GetNames<NodeType>())}.");
            }
            parsed.Add(type);
        }
        return parsed;
    }

    private static IReadOnlyCollection<EdgeType>? ParseEdgeTypes(string[]? edgeTypes)
    {
        if (edgeTypes is not { Length: > 0 })
        {
            return null;
        }

        var parsed = new List<EdgeType>(edgeTypes.Length);
        foreach (var value in edgeTypes)
        {
            if (!Enum.TryParse<EdgeType>(value, ignoreCase: true, out var type) || !Enum.IsDefined(type))
            {
                throw new ArgumentException(
                    $"Unknown edgeType '{value}'. Valid values: {string.Join(", ", Enum.GetNames<EdgeType>())}.");
            }

            parsed.Add(type);
        }

        return parsed;
    }

    private static EdgeDirection ParseDirection(string? direction)
    {
        if (string.IsNullOrWhiteSpace(direction))
        {
            return EdgeDirection.Both;
        }

        if (!Enum.TryParse<EdgeDirection>(direction, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            throw new ArgumentException(
                $"Unknown direction '{direction}'. Valid values: Incoming, Outgoing, Both.");
        }

        return parsed;
    }
}
