using System.Text.Json;
using Ace.Core.Graph;
using Ace.Core.Models;
using Ace.Core.Services;

namespace Ace.Core.Tests;

/// <summary>
/// DEF-001 regression coverage: <see cref="TestPaths.CreateTempCopyOfSampleRepo"/> must never
/// clone stray artifact directories that a manual CLI/MCP smoke run may have left inside
/// <c>tests/TestAssets/SampleRepo/</c> (a leaked <c>.ace/graph.json</c> desynchronised the
/// revision-staleness expectations of <c>LoadSession_RevisionMismatch_MarksStaleAndRebuilds</c>).
/// </summary>
public sealed class TestPathsFixtureIsolationTests : IDisposable
{
    private readonly string _scratch;
    private readonly string _fixtureStandIn;
    private readonly string _clone;

    public TestPathsFixtureIsolationTests()
    {
        _scratch = Path.Combine(Path.GetTempPath(), "ace-def001", Guid.NewGuid().ToString("N"));
        // A stand-in for the shared fixture: the tracked tests/TestAssets/SampleRepo directory is
        // never mutated here, because writing into it would re-create the exact cross-test
        // pollution DEF-001 describes (xUnit runs test classes in parallel).
        _fixtureStandIn = Path.Combine(_scratch, "fixture");
        _clone = Path.Combine(_scratch, "clone");
        TestPaths.CopyDirectory(TestPaths.SampleRepo, _fixtureStandIn);
    }

    public void Dispose() => TestPaths.DeleteDirectoryQuietly(_scratch);

    [Fact]
    public void CopyDirectory_SkipsStrayArtifactDirectories()
    {
        SeedArtifactDirectories();

        TestPaths.CopyDirectory(_fixtureStandIn, _clone);

        // Top-level artifacts are not cloned.
        Assert.False(Directory.Exists(Path.Combine(_clone, ".ace")));
        Assert.False(Directory.Exists(Path.Combine(_clone, ".git")));
        Assert.False(Directory.Exists(Path.Combine(_clone, "bin")));
        Assert.False(Directory.Exists(Path.Combine(_clone, "obj")));

        // ...nor are they cloned at depth, while real content still is.
        Assert.False(Directory.Exists(Path.Combine(_clone, "src", "nested", ".ace")));
        Assert.True(File.Exists(Path.Combine(_clone, "src", "nested", "Program.cs")));
        Assert.True(File.Exists(Path.Combine(_clone, "README.md")));
        Assert.Equal(
            File.ReadAllText(Path.Combine(_fixtureStandIn, "src", "nested", "Program.cs")),
            File.ReadAllText(Path.Combine(_clone, "src", "nested", "Program.cs")));
    }

    [Fact]
    public void CopyDirectory_PollutedFixtureClone_LeavesNoAceGraphArtifact()
    {
        SeedStaleAceGraph(_fixtureStandIn, graphId: "g_poison0000000000", revision: "deadbeef-poisoned");

        // Negative control: the pollution really is present in the copy source, so this test
        // cannot pass vacuously.
        Assert.True(File.Exists(JsonGraphStore.GetGraphPath(_fixtureStandIn)));

        // This is exactly what CreateTempCopyOfSampleRepo() does with the fixture.
        TestPaths.CopyDirectory(_fixtureStandIn, _clone);

        Assert.False(Directory.Exists(Path.Combine(_clone, ".ace")));
        Assert.False(File.Exists(JsonGraphStore.GetGraphPath(_clone)));
    }

    [Fact]
    public async Task LoadSession_FixtureCloneOfPollutedSource_ReportsFreshSession()
    {
        // The previously flaky pattern: Copy → facade.LoadSession → assert isFresh.
        SeedStaleAceGraph(_fixtureStandIn, graphId: "g_poison0000000000", revision: "deadbeef-poisoned");
        TestPaths.CopyDirectory(_fixtureStandIn, _clone);

        var facade = new AceEngineFacade();
        var status = await facade.GetStatusAsync(_clone);

        Assert.True(status.Indexed);
        Assert.False(status.Stale);                    // first-time build, not a stale reload
        Assert.StartsWith("g_", status.GraphId);       // a freshly computed id, never the seeded one
        Assert.DoesNotContain("poison", status.GraphId);
        Assert.DoesNotContain("poison", status.RepositoryRevision);
        Assert.Equal(GraphSchema.CurrentVersion, status.SchemaVersion);

        // The clone's own graph.json was (re)built for the clone root — not inherited from the source.
        var graphPath = JsonGraphStore.GetGraphPath(_clone);
        Assert.True(File.Exists(graphPath));
        using var document = JsonDocument.Parse(File.ReadAllText(graphPath));
        Assert.Equal(_clone, document.RootElement.GetProperty("repository").GetString());
        Assert.Equal(status.RepositoryRevision, document.RootElement.GetProperty("metadata").GetProperty("repositoryRevision").GetString());
    }

    private void SeedArtifactDirectories()
    {
        WriteJson(Path.Combine(_fixtureStandIn, ".ace", "graph.json"), new { repository = _fixtureStandIn, nodes = Array.Empty<object>(), edges = Array.Empty<object>() });
        Directory.CreateDirectory(Path.Combine(_fixtureStandIn, ".git"));
        File.WriteAllText(Path.Combine(_fixtureStandIn, ".git", "HEAD"), "ref: refs/heads/main");
        Directory.CreateDirectory(Path.Combine(_fixtureStandIn, "bin", "Debug"));
        File.WriteAllText(Path.Combine(_fixtureStandIn, "bin", "Debug", "Stale.dll"), "not-a-real-assembly");
        Directory.CreateDirectory(Path.Combine(_fixtureStandIn, "obj"));
        File.WriteAllText(Path.Combine(_fixtureStandIn, "obj", "project.assets.json"), "{}");

        var nested = Path.Combine(_fixtureStandIn, "src", "nested");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "Program.cs"), "internal static class Program { }\n");
        WriteJson(Path.Combine(nested, ".ace", "graph.json"), new { repository = nested, nodes = Array.Empty<object>(), edges = Array.Empty<object>() });

        File.WriteAllText(Path.Combine(_fixtureStandIn, "README.md"), "# fixture stand-in\n");
    }

    private static void SeedStaleAceGraph(string root, string graphId, string revision)
    {
        WriteJson(Path.Combine(root, ".ace", "graph.json"), new
        {
            repository = root,
            metadata = new
            {
                graphId,
                repositoryRoot = root,
                repositoryRevision = revision,
                analyzerVersion = "0.0.1-ancient",
                schemaVersion = GraphSchema.CurrentVersion,
                builtAtUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                nodeCount = 1,
                edgeCount = 0,
            },
            nodes = new[] { new { id = "Ghost", type = "Class", name = "Ghost" } },
            edges = Array.Empty<object>(),
        });
    }

    private static void WriteJson(string path, object payload)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
    }
}
