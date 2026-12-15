using System.Text.Json;
using CAP_DataAccess.Persistence.NativeDesign;
using Shouldly;
using UnitTests.Regression;
using Xunit;

namespace UnitTests.Scope;

/// <summary>
/// The shipped examples are linear photonic designs: no file carries optical-logic gate
/// metadata, no example is named or listed as a logic gate.
/// </summary>
public class ExampleFilesScopeTests
{
    private const string RetiredExamplePrefix = "Logic Gate";

    public static TheoryData<string> ExampleFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(ExamplesDirectory(), "*.lun", SearchOption.AllDirectories))
            data.Add(Path.GetRelativePath(ExamplesDirectory(), file));
        return data;
    }

    [Theory]
    [MemberData(nameof(ExampleFiles))]
    public void Example_CarriesNoGateMetadata(string relativePath)
    {
        var text = File.ReadAllText(Path.Combine(ExamplesDirectory(), relativePath));

        text.ShouldNotContain(DesignGroupData.LegacyGateMetadataPropertyName, Case.Insensitive);
        text.ShouldNotContain(RetiredExamplePrefix, Case.Insensitive);
        Path.GetFileName(relativePath).ShouldNotStartWith(RetiredExamplePrefix, Case.Insensitive);
    }

    [Fact]
    public void Manifest_ListsNoLogicExample()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ExamplesDirectory(), "examples.json")));
        var entries = manifest.RootElement.GetProperty("examples").EnumerateArray().ToList();

        entries.ShouldNotBeEmpty();
        foreach (var entry in entries)
        {
            entry.GetProperty("file").GetString()!.ShouldNotStartWith(RetiredExamplePrefix, Case.Insensitive);
            entry.ToString().ShouldNotContain("logic", Case.Insensitive);
        }
    }

    [Fact]
    public void ExamplesFolder_HoldsNoAssemblyPrograms()
    {
        Directory.EnumerateFiles(ExamplesDirectory(), "*.asm", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    private static string ExamplesDirectory() =>
        Path.Combine(GoldenManifest.LocateRepositoryRoot(), "examples");
}
