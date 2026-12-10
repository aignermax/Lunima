using System.Text.Json;
using Shouldly;
using SkiaSharp;
using Xunit;

namespace UnitTests.UI.WebHost;

/// <summary>
/// The web app has no system fonts, so Japanese and Chinese UI text renders only through the
/// bundled CJK subset. Every CJK character a translation uses must be in it; after adding one,
/// rebuild the subset with scripts/web/build_cjk_font.py.
/// </summary>
public class CjkWebFontCoverageTests
{
    /// <summary>The same blocks as scripts/web/build_cjk_font.py.</summary>
    private static readonly (int First, int Last)[] CjkRanges =
        [(0x2E80, 0x9FFF), (0xF900, 0xFAFF), (0xFE30, 0xFE4F), (0xFF00, 0xFFEF), (0x20000, 0x3134F)];

    [Fact]
    public void BundledCjkFont_CoversEveryCharacterOfTheTranslations()
    {
        var root = FindRepoRoot();
        using var typeface = SKTypeface.FromFile(Path.Combine(root, "CAP.Browser", "Assets", "Fonts", "NotoSansCJKjp-Lunima.otf"));
        typeface.ShouldNotBeNull("the web app's CJK font is missing");
        using var font = new SKFont(typeface);

        var missing = UiCharacters(root).Where(codePoint => font.GetGlyph(codePoint) == 0)
            .Select(codePoint => char.ConvertFromUtf32(codePoint)).ToList();

        missing.ShouldBeEmpty($"run scripts/web/build_cjk_font.py; missing: {string.Concat(missing)}");
    }

    private static IEnumerable<int> UiCharacters(string root)
    {
        var texts = Directory.GetFiles(Path.Combine(root, "CAP.Avalonia", "Assets", "i18n"), "strings-*.json")
            .SelectMany(path => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!.Values)
            .Append(File.ReadAllText(Path.Combine(root, "CAP.Avalonia", "Services", "Localization", "SupportedLanguage.cs")));
        return texts.SelectMany(CodePoints)
            .Where(codePoint => CjkRanges.Any(range => codePoint >= range.First && codePoint <= range.Last))
            .Distinct();
    }

    private static IEnumerable<int> CodePoints(string text)
    {
        for (var i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
            yield return char.ConvertToUtf32(text, i);
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "ConnectAPICPro.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
