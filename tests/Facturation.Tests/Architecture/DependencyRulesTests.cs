using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Facturation.Tests.Architecture;

/// <summary>
/// Fails the build if a project gains a reference that docs/ARCHITECTURE.md forbids.
/// The allowed graph is written out below so it is easy to read and to change on purpose.
/// </summary>
public class DependencyRulesTests
{
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["Facturation.Core"] = Array.Empty<string>(),
        ["Facturation.Contracts"] = Array.Empty<string>(),
        ["Facturation.Platform"] = Array.Empty<string>(),
        ["Facturation.Data"] = new[] { "Facturation.Core" },
        ["Facturation.Service"] = new[] { "Facturation.Core", "Facturation.Contracts", "Facturation.Data", "Facturation.Platform" },
        ["Facturation.App"] = new[] { "Facturation.Contracts", "Facturation.Platform" },
    };

    [Fact]
    public void Projects_only_reference_what_the_architecture_allows()
    {
        foreach (var rule in Allowed)
        {
            var forbidden = ProjectReferencesOf(rule.Key).Except(rule.Value).ToList();
            Assert.True(forbidden.Count == 0, $"{rule.Key} must not reference: {string.Join(", ", forbidden)}");
        }
    }

    [Fact]
    public void Every_source_project_is_covered_by_the_rules()
    {
        var onDisk = Directory.GetDirectories(SourceFolder()).Select(Path.GetFileName).Where(n => n.StartsWith("Facturation.", StringComparison.Ordinal));
        Assert.Equal(Allowed.Keys.OrderBy(k => k), onDisk.OrderBy(n => n));
    }

    private static IEnumerable<string> ProjectReferencesOf(string project)
    {
        var file = Path.Combine(SourceFolder(), project, project + ".csproj");
        return XDocument.Load(file).Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension((string)r.Attribute("Include")));
    }

    private static string SourceFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "src")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder?.FullName ?? throw new InvalidOperationException("repository root not found"), "src");
    }
}

