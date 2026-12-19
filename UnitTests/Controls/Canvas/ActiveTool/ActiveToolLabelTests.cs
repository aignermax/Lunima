using System.Text.Json;
using CAP.Avalonia.ViewModels.Panels;
using Shouldly;
using Xunit;

namespace UnitTests.Controls.Canvas.ActiveTool;

/// <summary>The "{tool} · Esc" label next to the cursor (#1868).</summary>
public class ActiveToolLabelTests
{
    [Fact]
    public void Select_HasNoLabel()
    {
        ActiveToolLabel.KeyForMode(InteractionMode.Select).ShouldBeNull();
        ActiveToolLabel.Text(InteractionMode.Select, key => key).ShouldBeEmpty();
    }

    [Fact]
    public void UnknownTool_HasNoLabel_InsteadOfThrowing()
    {
        ActiveToolLabel.KeyForMode((InteractionMode)999).ShouldBeNull();
        ActiveToolLabel.Text((InteractionMode)999, key => key).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(InteractionMode.Probe, "Inspect modes · Esc")]
    [InlineData(InteractionMode.Delete, "Delete · Esc")]
    [InlineData(InteractionMode.Connect, "Connect pins · Esc")]
    [InlineData(InteractionMode.Cut, "Insert crossings · Esc")]
    public void Text_NamesTheToolAndTheWayOut_InEnglish(InteractionMode mode, string expected)
    {
        var english = LoadLocale("en");
        ActiveToolLabel.Text(mode, key => english[key]).ShouldBe(expected);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("ja")]
    [InlineData("zh-Hans")]
    public void EveryToolLabel_IsTranslated_AndKeepsTheEscHint(string locale)
    {
        var strings = LoadLocale(locale);
        strings.ShouldContainKey(ActiveToolLabel.FormatKey);
        strings[ActiveToolLabel.FormatKey].ShouldContain("{0}");
        strings[ActiveToolLabel.FormatKey].ShouldContain("Esc");
        foreach (var mode in Enum.GetValues<InteractionMode>().Where(m => m != InteractionMode.Select))
        {
            var key = ActiveToolLabel.KeyForMode(mode)!;
            strings.ShouldContainKey(key, $"{locale} misses the label of {mode}");
            strings[key].ShouldNotBeNullOrWhiteSpace();
        }
    }

    private static Dictionary<string, string> LoadLocale(string locale)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "ConnectAPICPro.sln")))
            directory = directory.Parent;
        directory.ShouldNotBeNull("repository root not found");
        var path = Path.Combine(directory.FullName, "CAP.Avalonia", "Assets", "i18n", $"strings-{locale}.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
    }
}
