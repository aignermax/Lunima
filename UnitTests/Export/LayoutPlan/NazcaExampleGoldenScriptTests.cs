using System.Text;
using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using AvaloniaTheoryAttribute = Avalonia.Headless.XUnit.AvaloniaTheoryAttribute;

namespace UnitTests.Export.LayoutPlan;

/// <summary>
/// Golden Nazca scripts of every bundled example, the connections test design and two imported
/// GDS layouts, recorded before the layout export plan replaced the exporters' own per-connection
/// decisions. The script (plus the skipped/unresolved/warning reports) must stay byte-identical:
/// the plan is a refactoring for Nazca, not a behaviour change. Set
/// <c>LUNIMA_UPDATE_NAZCA_GOLDENS=1</c> to rewrite the files after an intended change and argue the
/// diff in the pull request.
/// </summary>
public class NazcaExampleGoldenScriptTests
{
    private const string UpdateVariable = "LUNIMA_UPDATE_NAZCA_GOLDENS";
    private const string RepoToken = "<REPO>";
    private const string CacheToken = "<GDSCACHE>";

    /// <summary>Golden name and the design it is exported from.</summary>
    public static TheoryData<string> Designs => new()
    {
        "example:Mach-Zehnder Interferometer.lun",
        "example:EBeam Mach-Zehnder Interferometer.lun",
        "example:EBeam Add-Drop Ring.lun",
        "example:Length Matching - Fiber Array Fan-In.lun",
        "example:Two Chiplets - Edge-Coupler Link.lun",
        "example:Optical Interconnect - Chiplet Link.lun",
        "example:Two Dies - SOI and SiN Edge-Coupler Link.lun",
        "die0:Two Dies - SOI and SiN Edge-Coupler Link.lun",
        "testdata:connections.lun",
        "gds:gdsfactory_mzi_like.gds",
        "gds:whole-layout-export-mzi.gds",
    };

    [AvaloniaTheory]
    [MemberData(nameof(Designs))]
    public async Task NazcaScript_MatchesRecordedGolden(string design)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunima-golden-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await using var session = HeadlessAgentSession.Create(TextWriter.Null,
                s => s.AddSingleton(_ => new UserPreferencesService(Path.Combine(folder, "prefs.json"))));
            await Open(session, design);
            var actual = Normalize(Export(session, design));
            var goldenPath = GoldenPath(design);
            if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
                await File.WriteAllTextAsync(goldenPath, actual);
            File.Exists(goldenPath).ShouldBeTrue($"missing golden {goldenPath}; run with {UpdateVariable}=1");
            var expected = Normalize(await File.ReadAllTextAsync(goldenPath));
            FirstDifference(expected, actual).ShouldBeNull();
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static async Task Open(HeadlessAgentSession session, string design)
    {
        var (kind, name) = Split(design);
        if (kind == "gds")
        {
            var args = JsonDocument.Parse(JsonSerializer.Serialize(new { path = RepoFile("Tools", "gds-test-data", name) })).RootElement.Clone();
            var result = await session.Catalog.InvokeAsync("import_gds", args);
            result.IsError.ShouldBeFalse(result.Content[0].Text);
            return;
        }
        await session.OpenDesignAsync(kind == "testdata" ? RepoFile("UnitTests", "TestData", name) : RepoFile("examples", name));
    }

    private static string Export(HeadlessAgentSession session, string design)
    {
        var exporter = session.Services.GetRequiredService<SimpleNazcaExporter>();
        var main = session.Main;
        var metal = main.FileOperations.MetalRoutingSpecProvider?.Invoke();
        var skipped = new List<string>();
        var unresolved = new List<string>();
        var warnings = new List<string>();
        var script = Split(design).Kind == "die0"
            ? exporter.ExportAssembly(main.Canvas, main.Canvas.Dies.RootDies.First(), metal, skipped, main.LeftPanel.AllTemplates, warnings)
            : exporter.Export(main.Canvas, metalSpec: metal, skippedConnections: skipped, unresolvedCrossings: unresolved,
                library: main.LeftPanel.AllTemplates, exportWarnings: warnings, designName: "golden");
        var sb = new StringBuilder(script);
        sb.AppendLine("# --- report ---");
        foreach (var line in skipped) sb.AppendLine("# skipped: " + line);
        foreach (var line in unresolved) sb.AppendLine("# unresolved: " + line);
        foreach (var line in warnings) sb.AppendLine("# warning: " + line);
        return sb.ToString();
    }

    private static (string Kind, string Name) Split(string design)
    {
        var colon = design.IndexOf(':');
        return (design[..colon], design[(colon + 1)..]);
    }

    private static string GoldenPath(string design)
    {
        var (kind, name) = Split(design);
        var stem = new string(Path.GetFileNameWithoutExtension(name).Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        return RepoFile("UnitTests", "Export", "LayoutPlan", "NazcaGolden", $"{kind}_{stem}.py.golden");
    }

    /// <summary>Line endings and machine-specific folders (repository, GDS cache) are not part of the contract.</summary>
    private static string Normalize(string text)
    {
        var replaced = Replace(text.Replace("\r\n", "\n"), RepoFile(), RepoToken);
        replaced = Replace(replaced, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lunima", "gds-cache"), CacheToken);
        return System.Text.RegularExpressions.Regex.Replace(replaced, @"<(REPO|GDSCACHE)>[^""'\s,)]*",
            m => System.Text.RegularExpressions.Regex.Replace(m.Value, @"\\\\|\\", "/"));
    }

    private static string Replace(string text, string folder, string token) => text
        .Replace(folder.Replace("\\", "\\\\"), token)
        .Replace(folder, token)
        .Replace(folder.Replace('\\', '/'), token);

    private static string? FirstDifference(string expected, string actual)
    {
        var e = expected.Split('\n');
        var a = actual.Split('\n');
        for (var i = 0; i < Math.Max(e.Length, a.Length); i++)
        {
            var el = i < e.Length ? e[i] : "<end>";
            var al = i < a.Length ? a[i] : "<end>";
            if (el != al)
                return $"line {i + 1}:\n expected: {el}\n actual:   {al}";
        }
        return null;
    }

    private static string RepoFile(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "ConnectAPICPro.sln")))
            directory = directory.Parent;
        return Path.Combine(new[] { directory!.FullName }.Concat(parts).ToArray());
    }
}
