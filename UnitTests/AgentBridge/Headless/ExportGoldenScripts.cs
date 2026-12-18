using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AgentBridge.Headless;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace UnitTests.AgentBridge.Headless;

/// <summary>
/// Shared plumbing of the golden export-script tests: the bundled designs, opening one in a headless
/// session, and the comparison contract (line endings, machine-specific folders and process-wide
/// identifier numbers are not part of a script). Set <c>LUNIMA_UPDATE_NAZCA_GOLDENS=1</c> to rewrite
/// the golden files after an intended change and argue the diff in the pull request.
/// </summary>
internal static class ExportGoldenScripts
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

    /// <summary>
    /// Opens <paramref name="design"/> in a fresh headless session, exports it with
    /// <paramref name="export"/> and compares the result with the golden in <paramref name="goldenFolder"/>.
    /// </summary>
    public static async Task AssertMatchesGolden(
        string design, string goldenFolder, string extension, Func<HeadlessAgentSession, string, string> export)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunima-golden-" + Guid.NewGuid().ToString("N"))).FullName;
        var culture = CultureInfo.CurrentCulture;
        // A decimal-comma culture on every runner: a script must not depend on the machine locale.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            await using var session = HeadlessAgentSession.Create(TextWriter.Null,
                s => s.AddSingleton(_ => new UserPreferencesService(Path.Combine(folder, "prefs.json"))));
            await Open(session, design);
            var bases = IdentifierBases(session);
            var actual = TokenizeIdentifiers(Normalize(export(session, design)), bases);
            var goldenPath = GoldenPath(design, goldenFolder, extension);
            if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
                await File.WriteAllTextAsync(goldenPath, actual);
            }
            File.Exists(goldenPath).ShouldBeTrue($"missing golden {goldenPath}; run with {UpdateVariable}=1");
            var expected = TokenizeIdentifiers(Normalize(await File.ReadAllTextAsync(goldenPath)), bases);
            FirstDifference(expected, actual).ShouldBeNull();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Kind ("example", "die0", "testdata", "gds") and file name of a design key.</summary>
    public static (string Kind, string Name) Split(string design)
    {
        var colon = design.IndexOf(':');
        return (design[..colon], design[(colon + 1)..]);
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

    private static string GoldenPath(string design, string goldenFolder, string extension)
    {
        var (kind, name) = Split(design);
        var stem = new string(Path.GetFileNameWithoutExtension(name).Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        return RepoFile("UnitTests", "Export", "LayoutPlan", goldenFolder, $"{kind}_{stem}{extension}");
    }

    /// <summary>
    /// Identifier bases ("1x2 MMI Splitter" of "1x2 MMI Splitter_45") of every component on the
    /// canvas. An imported GDS gets fresh identifiers from a process-wide counter, so the number
    /// depends on which tests ran before; the script is compared with numbers replaced by order.
    /// </summary>
    private static List<string> IdentifierBases(HeadlessAgentSession session)
    {
        var bases = new HashSet<string>(StringComparer.Ordinal);
        void Visit(CAP_Core.Components.Core.Component component)
        {
            var underscore = component.Identifier?.LastIndexOf('_') ?? -1;
            if (underscore > 0 && component.Identifier![(underscore + 1)..].All(char.IsDigit))
                bases.Add(component.Identifier[..underscore]);
            if (component is CAP_Core.Components.Core.ComponentGroup group)
                group.ChildComponents.ForEach(Visit);
        }
        foreach (var vm in session.Main.Canvas.Components)
            Visit(vm.Component);
        return bases.OrderByDescending(b => b.Length).ToList();
    }

    private static string TokenizeIdentifiers(string text, IReadOnlyList<string> bases)
    {
        if (bases.Count == 0)
            return text;
        var pattern = "(" + string.Join("|", bases.Select(Regex.Escape)) + @")_(\d+)(?!\d)";
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
        return Regex.Replace(text, pattern, m =>
        {
            if (!tokens.TryGetValue(m.Value, out var token))
                tokens[m.Value] = token = $"{m.Groups[1].Value}_<id{tokens.Count}>";
            return token;
        });
    }

    /// <summary>Line endings and machine-specific folders (repository, GDS cache) are not part of the contract.</summary>
    private static string Normalize(string text)
    {
        var replaced = Replace(text.Replace("\r\n", "\n"), RepoFile(), RepoToken);
        replaced = Replace(replaced, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lunima", "gds-cache"), CacheToken);
        return Regex.Replace(replaced, @"<(REPO|GDSCACHE)>[^""'\s,)]*",
            m => Regex.Replace(m.Value, @"\\\\|\\", "/"));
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
