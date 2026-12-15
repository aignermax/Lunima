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

    /// <summary>Hits allowed on purpose: the legacy JSON property the loader detects and drops.</summary>
    private static readonly HashSet<string> AllowedHits = new(StringComparer.Ordinal)
    {
        "CAP-DataAccess/Persistence/NativeDesign/DesignGroupData.cs:'truth table'",
    };

    [Fact]
    public void ProductionSourceTranslationsAndExamples_ContainNoForbiddenTerm()
    {
        var root = GoldenManifest.LocateRepositoryRoot();
        var hits = ScannedFiles(root)
            .SelectMany(path => ForbiddenTermScanner.Scan(File.ReadAllText(path), Relative(root, path)))
            .Where(hit => !AllowedHits.Contains($"{hit.Source}:'{hit.Term}'"))
            .ToList();

        hits.ShouldBeEmpty("retired optical-logic terms found:\n" + string.Join("\n", hits));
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
    }

    private static bool IsBuildOutput(string root, string file)
    {
        var segments = Relative(root, file).Split('/');
        return segments.Contains("bin") || segments.Contains("obj") || segments.Contains("node_modules");
    }

    private static string Relative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
}
