using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Facturation.Tests.Platform;

/// <summary>The server refuses a report whose kind it cannot read, and a refused report is lost. So every kind in the code must fit the server's rule.</summary>
public class ReportKindTests
{
    [Fact]
    public void Every_kind_of_report_is_one_the_server_accepts()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Facturation.sln")))
        {
            root = root.Parent;
        }

        var rule = Regex.Match(File.ReadAllText(Path.Combine(root.FullName, "cloud", "api", "app", "schemas", "telemetry.py")), "_KIND = re\\.compile\\(r\"(.+)\"\\)").Groups[1].Value;
        var kinds = Directory.GetFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "\\.Report\\([\\w.]+, \"([^\"]+)\"").Cast<Match>()).Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.NotEmpty(rule);
        Assert.True(kinds.Count > 6, "the scan should find the kinds; found " + kinds.Count);
        Assert.All(kinds, k => Assert.Matches(rule, k));
    }
}
