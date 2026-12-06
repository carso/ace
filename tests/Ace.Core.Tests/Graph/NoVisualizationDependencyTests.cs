using System.Text.RegularExpressions;

namespace Ace.Core.Tests.Graph;

/// <summary>
/// Regression guard: no visualization package reference or banned token in graph sources
/// (REQ-DC001-62, REQ-DC001-22, NFR-02).
/// </summary>
public sealed class NoVisualizationDependencyTests
{
    private static readonly string RepoRoot = TestPaths.RepoRoot;

    [Fact]
    public void AceCoreCsproj_ContainsNoVisualizationPackage()
    {
        var csprojPath = Path.Combine(RepoRoot, "src", "Ace.Core", "Ace.Core.csproj");
        var content = File.ReadAllText(csprojPath);

        var vizPattern = new Regex(@"(?i)^cytoscape|^three|^d3|^pixi|^konva|^gojs|^vis-network");
        var packageRefs = Regex.Matches(content, @"Include=""([^""]+)""");

        foreach (Match match in packageRefs)
        {
            var packageName = match.Groups[1].Value;
            Assert.False(vizPattern.IsMatch(packageName),
                $"Visualization package '{packageName}' found in Ace.Core.csproj");
        }
    }

    [Fact]
    public void DirectoryPackagesProps_ContainsNoVisualizationPackage()
    {
        var propsPath = Path.Combine(RepoRoot, "Directory.Packages.props");
        if (!File.Exists(propsPath))
        {
            return; // no central package management file
        }

        var content = File.ReadAllText(propsPath);
        var vizPattern = new Regex(@"(?i)cytoscape|three\.js|^d3|^pixi|^konva|^gojs|vis-network");

        var packageRefs = Regex.Matches(content, @"Include=""([^""]+)""");
        foreach (Match match in packageRefs)
        {
            var packageName = match.Groups[1].Value;
            Assert.False(vizPattern.IsMatch(packageName),
                $"Visualization package '{packageName}' found in Directory.Packages.props");
        }
    }

    [Fact]
    public void GraphSourceFiles_ContainNoBannedVisualizationTokens()
    {
        var bannedPattern = new Regex(@"(?i)cytoscape|three\.js|renderer|layout(?!\w)|colour|position(?!s\b)");

        // m-1: Extend scope to include Models/GraphModel.cs (REQ-DC001-22 AC1)
        var scanDirs = new[]
        {
            Path.Combine(RepoRoot, "src", "Ace.Core", "Graph"),
            Path.Combine(RepoRoot, "src", "Ace.Core", "Models"),
        };

        foreach (var dir in scanDirs)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*.cs"))
            {
                var content = File.ReadAllText(file);
                var matches = bannedPattern.Matches(content);

                foreach (Match m in matches)
                {
                    // Whitelist: "Location" in GraphModel/edges means file path, skip if in a comment
                    var line = content[..m.Index].Split('\n').Last().TrimStart();
                    if (line.StartsWith("//") || line.StartsWith("///"))
                        continue;

                    Assert.Fail($"Banned token '{m.Value}' found in {Path.GetFileName(file)}: {line}");
                }
            }
        }
    }
}
