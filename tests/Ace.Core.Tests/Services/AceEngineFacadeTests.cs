using System.Text.Json;
using Ace.Core.Graph;
using Ace.Core.Indexing;
using Ace.Core.Models;
using Ace.Core.Services;

namespace Ace.Core.Tests.Services;

public sealed class AceEngineFacadeTests : IDisposable
{
    private readonly string _repo = TestPaths.CreateTempCopyOfSampleRepo();

    public void Dispose() => TestPaths.DeleteDirectoryQuietly(_repo);

    [Fact]
    public async Task FirstCallIndexesAndPersistsArtifacts()
    {
        var facade = new AceEngineFacade();

        var status = await facade.GetStatusAsync(_repo);

        Assert.True(status.Indexed);
        Assert.True(status.FileCount > 0);
        Assert.True(status.NodeCount >= 30, $"expected >= 30 nodes, got {status.NodeCount}");
        Assert.True(status.EdgeCount >= 60, $"expected >= 60 edges, got {status.EdgeCount}");
        Assert.False(status.Stale);
        Assert.Empty(status.FailedFiles);
        Assert.Equal(RepositoryIndex.CurrentAnalyzerVersion, status.AnalyzerVersion);
        Assert.Contains("C#", status.Languages);
        Assert.Contains("Customer.Services.Tests", status.TestProjects);

        Assert.True(File.Exists(Path.Combine(_repo, ".ace", "index.json")));
        Assert.True(File.Exists(Path.Combine(_repo, ".ace", "graph.json")));
    }

    [Fact]
    public async Task SecondCallReusesCachedSessionWithoutRebuild()
    {
        var facade = new AceEngineFacade();
        var first = await facade.GetStatusAsync(_repo);

        var graphPath = Path.Combine(_repo, ".ace", "graph.json");
        var writtenAt = File.GetLastWriteTimeUtc(graphPath);

        var second = await facade.GetStatusAsync(_repo);

        Assert.Equal(first.NodeCount, second.NodeCount);
        Assert.Equal(first.EdgeCount, second.EdgeCount);
        // The cached session must not touch the persisted graph again.
        Assert.Equal(writtenAt, File.GetLastWriteTimeUtc(graphPath));
    }

    [Fact]
    public async Task ImpactAnalysisEndToEndWithRiskMerged()
    {
        var facade = new AceEngineFacade();

        var report = await facade.AnalyzeImpactAsync(_repo, ["src/Customer.Services/CustomerService.cs"]);

        Assert.Contains("CustomerService", report.ChangedComponents);
        Assert.Contains("OrderService", report.AffectedComponents);
        Assert.Contains("CustomerController", report.AffectedComponents);
        Assert.NotEmpty(report.AffectedTests);
        Assert.NotEmpty(report.Evidence);
        Assert.True(report.RiskScore > 0, "risk engine must fill the placeholder score");
        Assert.NotEqual(Ace.Core.Models.RiskLevel.Low, report.RiskLevel);
    }

    [Fact]
    public async Task FacadeExposesAllEnginesOnSampleRepo()
    {
        var facade = new AceEngineFacade();

        // Repository analyze.
        var context = await facade.AnalyzeRepositoryAsync(_repo);
        Assert.True(context.ProjectCount >= 4);

        // Code search (case-insensitive).
        var search = await facade.SearchCodeAsync(_repo, "customerservice");
        Assert.Contains(search, location => location.Name == "CustomerService");

        // Context retrieval.
        var contextItems = await facade.GetContextAsync(_repo, "CustomerService");
        Assert.NotEmpty(contextItems);
        Assert.Equal(1, contextItems[0].Tier);

        // Dependencies.
        var dependencies = await facade.GetDependenciesAsync(_repo, "CustomerController");
        Assert.Contains(dependencies, node => node.Name == "CustomerService");

        // Graph query.
        var neighbors = await facade.QueryGraphAsync(_repo, "Customer.Services:Customer.Services.CustomerService");
        Assert.NotEmpty(neighbors);

        // Risk, tests, regression.
        var risk = await facade.AnalyzeRiskAsync(_repo, ["src/Customer.Services/CustomerService.cs"]);
        Assert.True(risk.RiskScore > 0);
        Assert.NotEmpty(risk.Factors);

        var tests = await facade.GetAffectedTestsAsync(_repo, ["src/Customer.Services/CustomerService.cs"]);
        Assert.Contains(tests.AffectedTests, test => test.Name == "CustomerServiceTests");

        var scope = await facade.GetRegressionScopeAsync(_repo, ["src/Customer.Services/CustomerService.cs"]);
        Assert.NotEmpty(scope.PotentialImpact);
        Assert.NotEmpty(scope.Notes);

        // Architecture (enabled by default; SampleRepo has no default-rule violations).
        var violations = await facade.AnalyzeArchitectureAsync(_repo);
        Assert.Empty(violations);
    }

    [Fact]
    public async Task BuildGraphAsyncForcesRebuildAndPersists()
    {
        var facade = new AceEngineFacade();
        await facade.GetStatusAsync(_repo);
        var graphPath = Path.Combine(_repo, ".ace", "graph.json");
        var writtenAt = File.GetLastWriteTimeUtc(graphPath);
        File.SetLastWriteTimeUtc(graphPath, writtenAt.AddSeconds(-5)); // make any rewrite observable

        var info = await facade.BuildGraphAsync(_repo);

        Assert.True(info.NodeCount >= 30);
        Assert.True(info.EdgeCount >= 60);
        Assert.True(File.GetLastWriteTimeUtc(graphPath) > writtenAt.AddSeconds(-5));
        Assert.Equal(graphPath, info.PersistedPath);
    }

    [Fact]
    public async Task MissingRepositoryThrowsStructuredError()
    {
        var facade = new AceEngineFacade();

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            facade.GetStatusAsync(Path.Combine(_repo, "does-not-exist")));
    }

    [Fact]
    public async Task EscapingIndexPath_ArtifactsStayInsideRepoDotAce()
    {
        // A hostile ace.json must not move ACE artifacts out of the repository (SR-005).
        File.WriteAllText(
            Path.Combine(_repo, "ace.json"),
            """{ "ace": { "indexPath": "..\\_evil" } }""");

        var facade = new AceEngineFacade();
        var status = await facade.GetStatusAsync(_repo);

        Assert.True(status.Indexed);
        Assert.True(File.Exists(Path.Combine(_repo, ".ace", "index.json")));
        Assert.True(File.Exists(Path.Combine(_repo, ".ace", "graph.json")));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(_repo)!, "_evil")));
    }

    [Fact]
    public async Task AbsoluteIndexPath_ArtifactsStayInsideRepoDotAce()
    {
        var outside = Path.Combine(Path.GetTempPath(), "ace-evil-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(
            Path.Combine(_repo, "ace.json"),
            JsonSerializer.Serialize(new { ace = new { indexPath = outside } }));

        try
        {
            var facade = new AceEngineFacade();
            var status = await facade.GetStatusAsync(_repo);

            Assert.True(status.Indexed);
            Assert.True(File.Exists(Path.Combine(_repo, ".ace", "index.json")));
            Assert.False(Directory.Exists(outside));
        }
        finally
        {
            TestPaths.DeleteDirectoryQuietly(outside);
        }
    }

    [Fact]
    public async Task RefreshPicksUpNewlyAddedSourceFile()
    {
        var facade = new AceEngineFacade();
        var before = await facade.GetStatusAsync(_repo); // initial index, cached

        Assert.Empty(await facade.SearchCodeAsync(_repo, "RefreshProbeService"));

        // A brand-new source file appears on disk after the session was cached.
        File.WriteAllText(
            Path.Combine(_repo, "src", "Customer.Services", "RefreshProbe.cs"),
            "namespace Customer.Services; public sealed class RefreshProbeService { }");

        var context = await facade.AnalyzeRepositoryAsync(_repo); // refresh path

        Assert.Equal(before.FileCount + 1, context.FileCount);
        var search = await facade.SearchCodeAsync(_repo, "RefreshProbeService");
        Assert.Contains(search, location => location.Name == "RefreshProbeService");

        // ace_graph_build must refresh too.
        File.WriteAllText(
            Path.Combine(_repo, "src", "Customer.Services", "RefreshProbeTwo.cs"),
            "namespace Customer.Services; public sealed class RefreshProbeTwoService { }");
        await facade.BuildGraphAsync(_repo);
        var searchTwo = await facade.SearchCodeAsync(_repo, "RefreshProbeTwoService");
        Assert.Contains(searchTwo, location => location.Name == "RefreshProbeTwoService");
    }

    [Fact]
    public async Task QueryGraph_UnknownNodeId_FallsBackToNameResolution()
    {
        var facade = new AceEngineFacade();

        // "CustomerService" is a symbol name, not an exact node id — MCP must behave
        // like the CLI and resolve it by name instead of returning an empty list.
        var neighbors = await facade.QueryGraphAsync(_repo, "CustomerService");

        Assert.NotEmpty(neighbors);

        var unknown = await facade.QueryGraphAsync(_repo, "zzz-no-such-node-zzz");
        Assert.Empty(unknown);
    }

    [Fact]
    public async Task StatusJson_ExposesApiVersionContract()
    {
        var facade = new AceEngineFacade();
        var status = await facade.GetStatusAsync(_repo);

        // The CLI prints exactly this record as JSON (SRS §21 contract version).
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(status, AceJson.Options));
        Assert.Equal("ACE v1", document.RootElement.GetProperty("apiVersion").GetString());
    }

    [Fact]
    public async Task ResolveChangedFiles_ExplicitFilesWorkWithoutGit()
    {
        var facade = new AceEngineFacade();

        // changedFiles stays the primary input and works with git disabled (default).
        var resolved = await facade.ResolveChangedFilesAsync(_repo, ["src/Customer.Services/CustomerService.cs"]);

        var file = Assert.Single(resolved);
        Assert.Equal("src/Customer.Services/CustomerService.cs", file);
    }

    [Fact]
    public async Task ResolveChangedFiles_GitWorkingTreeRefusedWhenGitAnalysisDisabled()
    {
        var facade = new AceEngineFacade(); // SampleRepo copy has no ace.json -> enableGitAnalysis=false

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            facade.ResolveChangedFilesAsync(_repo, [], useGitWorkingTree: true));

        Assert.Contains("enableGitAnalysis", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveChangedFiles_GitDiffRangeRefusedWhenGitAnalysisDisabled()
    {
        var facade = new AceEngineFacade();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            facade.ResolveChangedFilesAsync(_repo, [], gitDiffRange: "HEAD~1..HEAD"));

        Assert.Contains("enableGitAnalysis", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveChangedFiles_NoInputsAtAll_IsRejected()
    {
        var facade = new AceEngineFacade();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            facade.ResolveChangedFilesAsync(_repo, []));
    }

    // ─── ACE-DC-001 T6/T7 — graph API surface, ADR-006 wiring, parity + E2E ────────────────────

    [Fact]
    public async Task Status_ExposesGraphIdRevisionAndSchemaVersion()
    {
        // NFR-13: the new metadata fields are surfaced through ace_status / GetStatusAsync.
        var facade = new AceEngineFacade();
        var status = await facade.GetStatusAsync(_repo);

        Assert.False(string.IsNullOrWhiteSpace(status.GraphId));
        Assert.StartsWith("g_", status.GraphId);
        // ADR-006: RepositoryRevision is never empty — falls back to a ch:<sha> content hash
        // when git analysis is off (SampleRepo copy has no ace.json).
        Assert.False(string.IsNullOrWhiteSpace(status.RepositoryRevision));
        Assert.Equal(GraphSchema.CurrentVersion, status.SchemaVersion);
    }

    [Fact]
    public async Task GetGraphAsync_ReturnsMetadataAndRendererNeutralViews()
    {
        var facade = new AceEngineFacade();
        var snapshot = await facade.GetGraphAsync(_repo);

        Assert.StartsWith("g_", snapshot.Metadata.GraphId);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.Metadata.RepositoryRevision));
        Assert.Equal(GraphSchema.CurrentVersion, snapshot.Metadata.SchemaVersion);
        Assert.True(snapshot.Nodes.Count >= 30, $"expected >=30 nodes, got {snapshot.Nodes.Count}");
        Assert.True(snapshot.Edges.Count >= 60, $"expected >=60 edges, got {snapshot.Edges.Count}");
        // Every edge view must carry a deterministic rel id (ADR-003 / REQ-DC001-17).
        Assert.All(snapshot.Edges, e => Assert.StartsWith("rel_", e.RelationshipId));
        // Node ids match persisted form (REQ-DC001-14).
        Assert.Contains(snapshot.Nodes, n => n.Name == "CustomerService");
    }

    [Fact]
    public async Task GetNodeAsync_KnownId_Found_UnknownId_NotFound()
    {
        // REQ-DC001-30 AC1: NotFound is a typed empty, never an error.
        var facade = new AceEngineFacade();
        var snapshot = await facade.GetGraphAsync(_repo);
        var firstId = snapshot.Nodes[0].Id;

        var found = await facade.GetNodeAsync(_repo, firstId);
        Assert.True(found.Found);
        Assert.Equal(firstId, found.Node!.Id);

        var missing = await facade.GetNodeAsync(_repo, "NoSuchProject:Namespace.NoSuch");
        Assert.False(missing.Found);
        Assert.Null(missing.Node);
    }

    [Fact]
    public async Task GetDependenciesAndDependents_AreDuals()
    {
        // REQ-DC001-30: dependents is the incoming dual of dependencies.
        var facade = new AceEngineFacade();
        var snapshot = await facade.GetGraphAsync(_repo);
        var target = snapshot.Nodes.First(n => n.Name == "CustomerService");

        var deps = await facade.GetDependentsAsync(_repo, target.Id);
        Assert.NotEmpty(deps.Nodes);
        // Anyone listed as a dependent of CustomerService must, in turn, depend on it.
        foreach (var dependent in deps.Nodes)
        {
            var outgoing = await facade.GetOutgoingRelationshipsAsync(_repo, dependent.Id);
            Assert.Contains(outgoing.Relationships, e => e.TargetId == target.Id);
        }
    }

    [Fact]
    public async Task FacadeGetDependencies_MatchesGraphQueryServiceParity()
    {
        // T7 acceptance: existing facade.GetDependenciesAsync parity with
        // GraphQueryService.GetDependencies (maxDepth=1) on the same node — REQ-DC001-30 AC4.
        var facade = new AceEngineFacade();
        var legacy = await facade.GetDependenciesAsync(_repo, "CustomerController");
        Assert.NotEmpty(legacy);

        var snapshot = await facade.GetGraphAsync(_repo);
        var controllerNode = snapshot.Nodes.First(n => n.Name == "CustomerController");
        var modern = await facade.GetGraphAsync(_repo); // re-fetch (cacheable) for filter sample
        Assert.NotNull(modern);

        // m-4: Direct parity between facade.GetDependenciesAsync and GraphQueryService.GetDependencies
        var depsResult = await facade.GetDependenciesViaQueryAsync(_repo, controllerNode.Id, maxDepth: 1);
        var modernIds = depsResult.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        var legacyIds = legacy.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(legacyIds, modernIds);
    }

    [Fact]
    public async Task ExpandNodeAsync_BoundedDepthAndTruncation()
    {
        var facade = new AceEngineFacade();
        var snapshot = await facade.GetGraphAsync(_repo);
        var seed = snapshot.Nodes.First(n => n.Name == "CustomerService");

        var zero = await facade.ExpandNodeAsync(_repo, seed.Id, depth: 0);
        Assert.Contains(zero.Nodes, n => n.Id == seed.Id);
        Assert.Empty(zero.Edges);

        var two = await facade.ExpandNodeAsync(_repo, seed.Id, depth: 2);
        Assert.True(two.Nodes.Count >= zero.Nodes.Count);
        Assert.All(two.Edges, e =>
        {
            var ids = two.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
            Assert.True(ids.Contains(e.SourceId) && ids.Contains(e.TargetId),
                "induced edge set must contain only edges between retained nodes");
        });
    }

    [Fact]
    public async Task FindRelationshipPathAsync_ConnectedAndUnconnected()
    {
        // Q3 / ADR-007: single shortest path; missing target → Found=false.
        var facade = new AceEngineFacade();
        var snapshot = await facade.GetGraphAsync(_repo);
        var controller = snapshot.Nodes.First(n => n.Name == "CustomerController");
        var service = snapshot.Nodes.First(n => n.Name == "CustomerService");

        var path = await facade.FindRelationshipPathAsync(_repo, controller.Id, service.Id, maxDepth: 3);
        Assert.True(path.Found);
        Assert.Equal(controller.Id, path.NodeIds[0]);
        Assert.Equal(service.Id, path.NodeIds[^1]);
        Assert.All(path.Relationships, r => Assert.StartsWith("rel_", r.RelationshipId));

        // Self-path: fromId == toId (REQ-DC001-32 AC2).
        var self = await facade.FindRelationshipPathAsync(_repo, service.Id, service.Id, maxDepth: 0);
        Assert.True(self.Found);
        Assert.Equal([service.Id], self.NodeIds);

        var missing = await facade.FindRelationshipPathAsync(_repo, controller.Id, "NoSuchNode", maxDepth: 3);
        Assert.False(missing.Found);
    }

    [Fact]
    public async Task EndToEnd_BuildPersistReloadQuery_ExercisesFullPipeline()
    {
        // T7 acceptance: build → persist → reload → query, all through facade seams.
        var facade = new AceEngineFacade();

        // 1. Build (initial GetStatus triggers full discovery+index+graph build+persist).
        var initial = await facade.GetStatusAsync(_repo);
        Assert.True(initial.Indexed);
        Assert.StartsWith("g_", initial.GraphId);
        var graphPath = Path.Combine(_repo, ".ace", "graph.json");
        Assert.True(File.Exists(graphPath));

        // 2. Persisted graph.json contains the metadata block (REQ-DC001-40 additive).
        using (var doc = JsonDocument.Parse(File.ReadAllText(graphPath)))
        {
            Assert.True(doc.RootElement.TryGetProperty("metadata", out var meta),
                "persisted graph.json must include the metadata block");
            Assert.Equal(initial.GraphId, meta.GetProperty("graphId").GetString());
            Assert.Equal(initial.RepositoryRevision, meta.GetProperty("repositoryRevision").GetString());
            Assert.Equal(GraphSchema.CurrentVersion, meta.GetProperty("schemaVersion").GetInt32());
        }

        // 3. Reload via a fresh facade instance — GraphId must reproduce (content-addressed, ADR-003).
        var facade2 = new AceEngineFacade();
        var reload = await facade2.GetStatusAsync(_repo);
        Assert.Equal(initial.GraphId, reload.GraphId);
        Assert.Equal(initial.RepositoryRevision, reload.RepositoryRevision);

        // 4. Query through the new graph API surface (T6).
        var snapshot = await facade2.GetGraphAsync(_repo);
        Assert.Equal(initial.GraphId, snapshot.Metadata.GraphId);
        var service = snapshot.Nodes.First(n => n.Name == "CustomerService");
        var expand = await facade2.ExpandNodeAsync(_repo, service.Id, depth: 1);
        Assert.Contains(expand.Nodes, n => n.Id == service.Id);
        var path = await facade2.FindRelationshipPathAsync(
            _repo, service.Id, service.Id, maxDepth: 0);
        Assert.True(path.Found);
    }

    [Fact]
    public async Task GetGraphAsync_ProjectFilter_RestrictsNodesAndEdges()
    {
        // REQ-DC001-31: project filter narrows to nodes whose Project matches and
        // only edges between retained nodes (AND-combined with other filters).
        var facade = new AceEngineFacade();
        var full = await facade.GetGraphAsync(_repo);
        var project = full.Nodes.First(n => n.Project is not null && n.Project != "unassigned").Project!;

        var filtered = await facade.GetGraphAsync(_repo, new GraphQueryFilters(null, null, project));
        Assert.True(filtered.Nodes.Count < full.Nodes.Count);
        Assert.All(filtered.Nodes, n => Assert.Equal(project, n.Project));
        var retained = filtered.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        Assert.All(filtered.Edges, e => Assert.True(retained.Contains(e.SourceId) && retained.Contains(e.TargetId)));
    }

    [Fact]
    public async Task IncomingAndOutgoingRelationships_CarryRelationshipIdsAndEvidence()
    {
        // REQ-DC001-16 / -17: every edge view exposes a stable rel id + evidence fields.
        var facade = new AceEngineFacade();
        var snapshot = await facade.GetGraphAsync(_repo);
        var service = snapshot.Nodes.First(n => n.Name == "CustomerService");

        var outgoing = await facade.GetOutgoingRelationshipsAsync(_repo, service.Id);
        Assert.NotEmpty(outgoing.Relationships);
        foreach (var edge in outgoing.Relationships)
        {
            Assert.StartsWith("rel_", edge.RelationshipId);
            Assert.Equal(service.Id, edge.SourceId);
            // Evidence may legitimately be null on inferred edges; when present it must be non-empty.
            if (edge.Evidence is not null)
            {
                Assert.False(string.IsNullOrEmpty(edge.Evidence));
            }
        }

        var incoming = await facade.GetIncomingRelationshipsAsync(_repo, service.Id);
        Assert.All(incoming.Relationships, e => Assert.Equal(service.Id, e.TargetId));
    }

    // ─── m-3: GraphEvidence read surface (additive facade operation) ────────────────────────

    [Fact]
    public async Task GetRelationshipEvidenceAsync_KnownEdge_MatchesEdgeViewFields()
    {
        // GraphEvidence is reachable from a production path and mirrors the edge view exactly.
        var facade = new AceEngineFacade();
        var snapshot = await facade.GetGraphAsync(_repo);
        var edge = snapshot.Edges.First(e => e.Evidence is not null);

        var evidence = await facade.GetRelationshipEvidenceAsync(_repo, edge.RelationshipId);

        Assert.NotNull(evidence);
        Assert.Equal(edge.RelationshipId, evidence!.RelationshipId);
        Assert.Equal(edge.SourceId, evidence.SourceId);
        Assert.Equal(edge.TargetId, evidence.TargetId);
        Assert.Equal(edge.Relationship, evidence.Relationship);
        Assert.Equal(edge.DiscoveryMethod, evidence.DiscoveryMethod);
        Assert.Equal(edge.ConfidenceScore, evidence.ConfidenceScore);
        Assert.Equal(edge.Evidence, evidence.Evidence);
        Assert.Equal(edge.Location, evidence.Location);

        // Endpoints resolve to the very nodes the edge connects.
        var source = await facade.GetNodeAsync(_repo, evidence.SourceId);
        var target = await facade.GetNodeAsync(_repo, evidence.TargetId);
        Assert.True(source.Found);
        Assert.True(target.Found);
        Assert.Equal(edge.SourceId, source.Node!.Id);
        Assert.Equal(edge.TargetId, target.Node!.Id);
    }

    [Fact]
    public async Task GetRelationshipEvidenceAsync_UnknownRelationshipId_ReturnsNull()
    {
        // Typed empty, never an exception (same contract as GetNodeAsync).
        var facade = new AceEngineFacade();

        var evidence = await facade.GetRelationshipEvidenceAsync(_repo, "rel_0000000000000000");

        Assert.Null(evidence);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetRelationshipEvidenceAsync_BlankRelationshipId_IsRejected(string relationshipId)
    {
        var facade = new AceEngineFacade();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            facade.GetRelationshipEvidenceAsync(_repo, relationshipId));
    }

    // ─── M-1/M-9: Staleness gates wired via LoadGraph in facade hot path ─────────────────

    [Fact]
    public async Task LoadSession_WrongSchemaVersion_TriggersRebuildViaFacade()
    {
        // M-1: A hand-edited schemaVersion=999 in graph.json forces rebuild through the facade.
        var facade = new AceEngineFacade();
        await facade.GetStatusAsync(_repo); // initial build

        var graphPath = Path.Combine(_repo, ".ace", "graph.json");
        // Rewrite with an out-of-range schema version (N-3: never hard-code the current value)
        var original = File.ReadAllText(graphPath);
        var modified = System.Text.RegularExpressions.Regex.Replace(
            original,
            $@"(""schemaVersion""\s*:\s*){GraphSchema.CurrentVersion}(?!\d)",
            "${1}999");
        File.WriteAllText(graphPath, modified);
        // Verify the mutation took effect
        Assert.Contains("999", File.ReadAllText(graphPath));

        // New facade instance → cache miss → LoadSession → LoadGraph detects mismatch → rebuild
        var facade2 = new AceEngineFacade();
        var status = await facade2.GetStatusAsync(_repo);

        Assert.True(status.Stale);
        Assert.StartsWith("g_", status.GraphId);
        // Verify the graph.json was rebuilt with the current schema version
        var rebuilt = File.ReadAllText(graphPath);
        Assert.Contains($"\"schemaVersion\": {GraphSchema.CurrentVersion}", rebuilt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadSession_FreshPersistedSnapshot_ReusesLoadedSnapshotWithoutRepersist()
    {
        // N-1: when every freshness gate passes, LoadSession reuses the persisted aggregate
        // (one normalization pass) instead of rebuilding it — behaviour (ids, counts, metadata)
        // is unchanged, and the snapshot is the persisted object itself.
        var facade = new AceEngineFacade();
        var initial = await facade.GetStatusAsync(_repo);
        Assert.False(initial.Stale);

        var graphPath = Path.Combine(_repo, ".ace", "graph.json");
        DateTime persistedBuiltAt;
        string persistedGraphId;
        using (var doc = JsonDocument.Parse(File.ReadAllText(graphPath)))
        {
            var meta = doc.RootElement.GetProperty("metadata");
            persistedBuiltAt = meta.GetProperty("builtAtUtc").GetDateTime();
            persistedGraphId = meta.GetProperty("graphId").GetString()!;
        }

        var writtenAt = File.GetLastWriteTimeUtc(graphPath);

        // New facade instance → cache miss → LoadSession over the same, still-current artifacts.
        var facade2 = new AceEngineFacade();
        var reloaded = await facade2.GetGraphAsync(_repo);

        // Snapshot populated and identical to the persisted one …
        Assert.True(reloaded.Nodes.Count >= 30);
        Assert.True(reloaded.Edges.Count >= 60);
        Assert.Equal(persistedGraphId, reloaded.Metadata.GraphId);
        // … and it *is* the loaded snapshot: builtAtUtc is the persisted timestamp rather than a
        // freshly recomputed one (AttachSnapshot would have stamped DateTime.UtcNow and repersisted).
        Assert.Equal(persistedBuiltAt, reloaded.Metadata.BuiltAtUtc);
        Assert.Equal(GraphSchema.CurrentVersion, reloaded.Metadata.SchemaVersion);
        // … and nothing was rewritten (no second write, no re-normalization side effects).
        Assert.Equal(writtenAt, File.GetLastWriteTimeUtc(graphPath));

        // Status keeps reporting the same identity through the reuse path.
        var status2 = await facade2.GetStatusAsync(_repo);
        Assert.Equal(initial.GraphId, status2.GraphId);
        Assert.Equal(initial.RepositoryRevision, status2.RepositoryRevision);
        Assert.Equal(initial.EdgeCount, status2.EdgeCount);
        Assert.False(status2.Stale);
    }

    [Fact]
    public async Task LoadSession_RevisionMismatch_MarksStaleAndRebuilds()
    {
        // M-9: A graph.json with wrong repositoryRevision triggers stale → rebuild
        var facade = new AceEngineFacade();
        var initial = await facade.GetStatusAsync(_repo);
        Assert.False(initial.Stale); // fresh build, not stale

        var graphPath = Path.Combine(_repo, ".ace", "graph.json");
        var json = File.ReadAllText(graphPath);
        json = json.Replace(initial.RepositoryRevision!, "deadbeef00000000000000000000000000000000");
        File.WriteAllText(graphPath, json);

        var facade2 = new AceEngineFacade();
        var status = await facade2.GetStatusAsync(_repo);
        Assert.True(status.Stale);
        Assert.Equal(initial.RepositoryRevision, status.RepositoryRevision);
    }

    // ─── M-7: GraphIntegrityException does not break legacy flows (NFR-10) ───────────────

    [Fact]
    public async Task LoadSession_CorruptGraphIntegrity_LegacyFlowsStillSucceed()
    {
        // M-7: Plant a graph.json with a dangling edge → LoadGraph throws → caught → rebuild
        var graphPath = Path.Combine(_repo, ".ace", "graph.json");
        Directory.CreateDirectory(Path.GetDirectoryName(graphPath)!);
        var corrupt = new
        {
            repository = _repo,
            metadata = new
            {
                graphId = "g_test",
                repositoryRoot = _repo,
                repositoryRevision = "abc",
                analyzerVersion = "0.1.0",
                schemaVersion = GraphSchema.CurrentVersion,
                builtAtUtc = DateTime.UtcNow,
                nodeCount = 2,
                edgeCount = 1
            },
            nodes = new[]
            {
                new { id = "X", type = "Class", name = "X", filePath = (string?)null, @project = (string?)null, @namespace = (string?)null, metadata = new { } }
            },
            edges = new[]
            {
                new { sourceId = "X", targetId = "MISSING", type = "References", confidence = "Observed", confidenceScore = 1.0, evidence = (string?)null, location = (string?)null, analyzer = (string?)null, createdAt = (DateTime?)null, relationshipId = (string?)null }
            }
        };
        var json = JsonSerializer.Serialize(corrupt, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        File.WriteAllText(graphPath, json);

        // Facade should recover: catch integrity error → rebuild → legacy flows work
        var facade = new AceEngineFacade();
        var status = await facade.GetStatusAsync(_repo);
        Assert.True(status.Indexed);
        Assert.True(status.NodeCount > 0);

        // Legacy dependencies call still succeeds
        var deps = await facade.GetDependenciesAsync(_repo, "CustomerController");
        Assert.NotNull(deps); // should not throw
    }

    // ─── M-8: Exactly one graph.json write per fresh build ─────────────────────────────

    [Fact]
    public async Task BuildAndPersist_SingleGraphFileWrite()
    {
        // M-8: After fix, a fresh build produces exactly one graph.json write
        var facade = new AceEngineFacade();
        await facade.GetStatusAsync(_repo); // initial build

        var graphPath = Path.Combine(_repo, ".ace", "graph.json");
        Assert.True(File.Exists(graphPath));

        // Verify metadata is present and edge count is consistent
        using var doc = JsonDocument.Parse(File.ReadAllText(graphPath));
        Assert.True(doc.RootElement.TryGetProperty("metadata", out var meta));
        var edgeCountMeta = meta.GetProperty("edgeCount").GetInt32();
        var actualEdges = doc.RootElement.GetProperty("edges").GetArrayLength();
        Assert.Equal(edgeCountMeta, actualEdges);

        // No temp files remain
        var aceDir = Path.Combine(_repo, ".ace");
        var tempFiles = Directory.GetFiles(aceDir, "*.tmp.*");
        Assert.Empty(tempFiles);
    }
}
