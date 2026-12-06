using Ace.Core.Services;
using Microsoft.Extensions.Logging;

namespace Ace.Core.Tests.Services;

/// <summary>
/// m-14 / NFR-06: every facade operation emits one structured <c>ACE {Operation} repository=…
/// durationMs=…</c> entry with a unique operation label, captured through an in-memory
/// <see cref="RecordingLogger{T}"/> sink (no additional packages).
/// </summary>
public sealed class AceEngineFacadeLoggingTests : IDisposable
{
    private readonly string _repo = TestPaths.CreateTempCopyOfSampleRepo();
    private readonly RecordingLogger<AceEngineFacade> _logger = new();
    private readonly AceEngineFacade _facade;

    public AceEngineFacadeLoggingTests()
    {
        _facade = new AceEngineFacade(logger: _logger);
    }

    public void Dispose() => TestPaths.DeleteDirectoryQuietly(_repo);

    [Fact]
    public async Task FacadeGraphQuery_EmitsStructuredAceOperationLog()
    {
        // REQ / NFR-06: a facade graph query path logs its operation label.
        var snapshot = await _facade.GetGraphAsync(_repo);

        var entry = Entry("graph_get");

        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.StartsWith("ACE graph_get ", entry.Message, StringComparison.Ordinal);
        Assert.Contains($"repository={_repo}", entry.Message, StringComparison.Ordinal);
        Assert.Contains("durationMs=", entry.Message, StringComparison.Ordinal);
        Assert.Contains("nodes=", entry.Message, StringComparison.Ordinal);
        Assert.Contains("edges=", entry.Message, StringComparison.Ordinal);

        // Structured state (not just string interpolation): the label, repository and duration
        // are separately addressable keys on the log entry.
        Assert.Equal("graph_get", State(entry, RecordingLogger<AceEngineFacade>.KnownKeys.Operation));
        Assert.Equal(_repo, State(entry, RecordingLogger<AceEngineFacade>.KnownKeys.Repository));
        Assert.True(long.TryParse(State(entry, RecordingLogger<AceEngineFacade>.KnownKeys.DurationMs), out _));
        Assert.Equal(snapshot.Nodes.Count.ToString(), CountIn(entry, "nodes"));
    }

    [Fact]
    public async Task FacadeGraphOperations_EmitDistinctAceOperationLabels()
    {
        // m-14: no two facade operations share a label, and each is observable in the sink.
        var snapshot = await _facade.GetGraphAsync(_repo);
        var service = snapshot.Nodes.First(n => n.Name == "CustomerService");
        var controller = snapshot.Nodes.First(n => n.Name == "CustomerController");
        var relationshipId = snapshot.Edges[0].RelationshipId;

        await _facade.GetNodeAsync(_repo, service.Id);
        await _facade.GetIncomingRelationshipsAsync(_repo, service.Id);
        await _facade.GetOutgoingRelationshipsAsync(_repo, service.Id);
        await _facade.GetDependentsAsync(_repo, service.Id);
        await _facade.ExpandNodeAsync(_repo, service.Id, depth: 1);
        await _facade.FindRelationshipPathAsync(_repo, controller.Id, service.Id, maxDepth: 3);
        await _facade.GetRelationshipEvidenceAsync(_repo, relationshipId);

        var expected = new[]
        {
            "graph_get",
            "node_get",
            "relationships_in",
            "relationships_out",
            "dependents_get",
            "graph_expand",
            "path_find",
            "relationship_evidence_get",
        };

        foreach (var label in expected)
        {
            Assert.Contains(label, _logger.Operations);

            // Exactly one entry per operation, with the ACE label rendered at the front and the
            // structured Operation key set — uniqueness of labels is proven by these being
            // distinct single matches.
            Assert.StartsWith($"ACE {label} ", Message(label), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task LoadSessionPath_EmitsEnsureIndexOperationLog()
    {
        // The session-load / rebuild path logs its own label (m-14: previously unobserved).
        await _facade.GetStatusAsync(_repo);

        var entry = Entry("ensure_index");

        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.StartsWith("ACE ensure_index ", entry.Message, StringComparison.Ordinal);
        Assert.Contains("stale=", entry.Message, StringComparison.Ordinal);
        Assert.Contains("nodes=", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FacadeOperationLogs_DoNotCarryRevisionsContentHashesOrSecrets()
    {
        // Never-log rule (m-14): operation labels only — no content hashes beyond what
        // ace_status reports, no file contents, no secrets.
        var status = await _facade.GetStatusAsync(_repo);
        await _facade.GetGraphAsync(_repo);
        await _facade.GetNodeAsync(_repo, "Customer.Services:Customer.Services.CustomerService");

        Assert.NotEmpty(_logger.Entries);
        Assert.All(_logger.Entries, entry =>
        {
            Assert.DoesNotContain("ch:", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(status.RepositoryRevision!, entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(status.GraphId!, entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret", entry.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("password", entry.Message, StringComparison.OrdinalIgnoreCase);
        });
    }

    private RecordingLogger<AceEngineFacade>.Entry Entry(string operation)
    {
        var matches = _logger.Entries
            .Where(entry => State(entry, RecordingLogger<AceEngineFacade>.KnownKeys.Operation) == operation)
            .ToList();

        var entry = Assert.Single(matches);
        return entry;
    }

    private string Message(string operation) => Entry(operation).Message;

    private static string State(RecordingLogger<AceEngineFacade>.Entry entry, string key)
        => entry.State.TryGetValue(key, out var value) ? value : string.Empty;

    private static string CountIn(RecordingLogger<AceEngineFacade>.Entry entry, string key)
    {
        var marker = $"{key}=";
        var index = entry.Message.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(index >= 0, $"expected '{marker}' in '{entry.Message}'");
        var start = index + marker.Length;
        var end = entry.Message.IndexOf(' ', start);
        return end < 0 ? entry.Message[start..] : entry.Message[start..end];
    }
}
