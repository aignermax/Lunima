using Shouldly;
using UnitTests.Regression;
using Xunit;

namespace UnitTests.Scope;

/// <summary>
/// Guards the scope of Lunima as a linear photonic design platform: production source,
/// translations and shipped examples carry no trace of the retired optical-logic and
/// nonlinear feature set. The only allowed hit is the JSON property name the loader needs
/// to recognise gate metadata in files written by older versions.
/// </summary>
public class ForbiddenTermGuardTests
{
    private static readonly string[] ProductionDirectories =
    {
        "CAP.Avalonia", "CAP.Desktop", "CAP.Browser", "CAP_Contracts", "Connect-A-Pic-Core", "CAP-DataAccess",
    };

    private static readonly string[] ProductionExtensions = { ".cs", ".axaml", ".json" };

    /// <summary>
    /// Files allowed to name the retired feature: the compatibility layer that detects legacy gate
    /// metadata in old files, drops it and tells the user so.
    /// </summary>
    private static readonly HashSet<string> CompatibilityFiles = new(StringComparer.Ordinal)
    {
        "CAP-DataAccess/Persistence/NativeDesign/DesignGroupData.cs",
        "CAP.Avalonia/ViewModels/Panels/NativeDesign/NativeLoadDiagnostics.cs",
        "CAP.Avalonia/ViewModels/Workspaces/WorkspaceViewModel.cs",
    };

    /// <summary>The one translation key that tells the user dropped metadata is unsupported.</summary>
    private const string DroppedMetadataKey = "\"Load.OpticalLogicMetadataDropped\"";

    [Fact]
    public void ProductionSourceTranslationsAndExamples_ContainNoForbiddenTerm()
    {
        var root = GoldenManifest.LocateRepositoryRoot();
        var hits = ScannedFiles(root)
            .SelectMany(path => ForbiddenTermScanner.Scan(File.ReadAllText(path), Relative(root, path)))
            .Where(hit => !IsCompatibilityNotice(root, hit))
            .ToList();

        hits.ShouldBeEmpty("retired optical-logic terms found:\n" + string.Join("\n", hits));
    }

    private static bool IsCompatibilityNotice(string root, ForbiddenTermScanner.Hit hit)
    {
        if (CompatibilityFiles.Contains(hit.Source)) return true;
        var line = File.ReadLines(Path.Combine(root, hit.Source)).ElementAt(hit.Line - 1);
        return line.TrimStart().StartsWith(DroppedMetadataKey, StringComparison.Ordinal);
    }

    [Fact]
    public void Scanner_FindsAForbiddenTerm_InASyntheticString()
    {
        var hits = ForbiddenTermScanner.Scan("first line\nThis chip stores bits in an optical RAM.", "synthetic");

        hits.ShouldHaveSingleItem().ShouldBe(new ForbiddenTermScanner.Hit("synthetic", 2, "optical RAM"));
    }

    [Theory]
    [InlineData("TruthTablePinAssignment", "truth table")]
    [InlineData("the truth-table rows", "truth table")]
    [InlineData("MakeGateCommand", "Make gate")]
    [InlineData("var network = new logic_network();", "LogicNetwork")]
    public void Scanner_MatchesSpellingVariants(string text, string expectedTerm)
    {
        ForbiddenTermScanner.Scan(text, "synthetic").ShouldContain(hit => hit.Term == expectedTerm);
    }

    [Theory]
    [InlineData("Ein Logikgatter aus Licht", "Logikgatter")]
    [InlineData("una puerta lógica óptica", "puerta lógica")]
    [InlineData("光の論理ゲート", "論理ゲート")]
    [InlineData("光学逻辑门", "逻辑门")]
    [InlineData("真值表", "真值表")]
    public void Scanner_MatchesTheTranslatedLandingPagesTerms(string text, string expectedTerm)
    {
        ForbiddenTermScanner.Scan(text, "synthetic").ShouldContain(hit => hit.Term == expectedTerm);
    }

    [Fact]
    public void Scanner_LeavesLinearPhotonicVocabularyAlone()
    {
        ForbiddenTermScanner.Scan("Mach-Zehnder interferometer with a ring filter and a phase shifter", "synthetic")
            .ShouldBeEmpty();
    }

    [Fact]
    public void Guard_ScansTheShippedExamplesAndTranslations()
    {
        var root = GoldenManifest.LocateRepositoryRoot();
        var scanned = ScannedFiles(root).Select(path => Relative(root, path)).ToList();

        scanned.ShouldContain("examples/Mach-Zehnder Interferometer.lun");
        scanned.ShouldContain("CAP.Avalonia/Assets/i18n/strings-de.json");
        scanned.ShouldContain(path => path.EndsWith(".axaml", StringComparison.Ordinal));
        scanned.ShouldContain("README.md");
        scanned.ShouldContain("docs/index.html");
        scanned.ShouldContain("docs/de/index.html");
        scanned.ShouldContain("docs/zh-Hans/index.html");
        scanned.ShouldContain("docs/_i18n/landing.ja.json");
        scanned.ShouldContain("docs/_i18n/landing.template.html");
        scanned.ShouldContain("docs/ROADMAP.md");
    }

    /// <summary>
    /// User-facing documentation: README, landing page in every language with its text sources,
    /// top-level docs and the agent plugin.
    /// Dated plans under docs/superpowers and past CHANGELOG entries are history, not claims.
    /// </summary>
    private static IEnumerable<string> PublicDocumentation(string root)
    {
        yield return Path.Combine(root, "README.md");
        yield return Path.Combine(root, "docs", "index.html");
        foreach (var file in TranslatedLandingPages(root))
            yield return file;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.TopDirectoryOnly))
            yield return file;
        foreach (var directory in new[] { "claude-plugin", ".claude-plugin" })
        {
            var path = Path.Combine(root, directory);
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                if (Path.GetExtension(file) is ".md" or ".json") yield return file;
        }
    }

    /// <summary>
    /// The landing page's sources in docs/_i18n and one generated page per language they
    /// define (landing.&lt;lang&gt;.json renders to docs/&lt;lang&gt;/index.html, English to docs/index.html).
    /// </summary>
    private static IEnumerable<string> TranslatedLandingPages(string root)
    {
        var sources = Path.Combine(root, "docs", "_i18n");
        if (!Directory.Exists(sources)) yield break;
        foreach (var file in Directory.EnumerateFiles(sources))
        {
            yield return file;
            var name = Path.GetFileName(file);
            if (!name.StartsWith("landing.", StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)) continue;
            var language = name["landing.".Length..^".json".Length];
            var page = Path.Combine(root, "docs", language, "index.html");
            if (language != "en" && File.Exists(page)) yield return page;
        }
    }

    private static IEnumerable<string> ScannedFiles(string root)
    {
        foreach (var directory in ProductionDirectories)
        {
            var path = Path.Combine(root, directory);
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                if (IsBuildOutput(root, file)) continue;
                if (ProductionExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                    yield return file;
            }
        }
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "examples"), "*", SearchOption.AllDirectories))
            yield return file;
        foreach (var file in PublicDocumentation(root))
            yield return file;
    }

    private static bool IsBuildOutput(string root, string file)
    {
        var segments = Relative(root, file).Split('/');
        return segments.Contains("bin") || segments.Contains("obj") || segments.Contains("node_modules");
    }

    private static string Relative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
}
