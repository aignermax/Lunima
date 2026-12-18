using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Home;
using CAP.Avalonia.ViewModels.Onboarding.LearningPath;
using Shouldly;
using Xunit;

namespace UnitTests.Onboarding.FirstStepsTutorial;

/// <summary>
/// The Home chapter list header ("Explore all N chapters") must count the chapters that exist:
/// the number comes from the listed chapters, never from a translation, in every language.
/// </summary>
[Collection("LocalizationSingleton")]
public sealed class HomeChapterCountTests : IDisposable
{
    private const string Key = "LearningPath.AllChapters";
    private static readonly Regex Number = new(@"\d+", RegexOptions.Compiled);
    private readonly string _preferencesPath = Path.Combine(Path.GetTempPath(), $"home-chapters-{Guid.NewGuid():N}.json");
    private readonly string _emptyExamples = Path.Combine(Path.GetTempPath(), $"home-chapters-examples-{Guid.NewGuid():N}");

    public HomeChapterCountTests() => Directory.CreateDirectory(_emptyExamples);

    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (var language in SupportedLanguage.All)
            data.Add(language.Code);
        return data;
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Translation_TakesTheCountAsPlaceholder_AndHardCodesNoNumber(string code)
    {
        var text = LocalizationResourceLoader.Load(code)[Key];

        text.ShouldContain("{0}", customMessage: $"{code}: the chapter count must be the {{0}} placeholder");
        Number.IsMatch(text.Replace("{0}", "")).ShouldBeFalse($"{code}: \"{text}\" hard-codes a number");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Header_NamesExactlyTheNumberOfListedChapters(string code)
    {
        var localization = LocalizationService.Instance;
        var original = localization.ActiveLanguageCode;
        try
        {
            localization.SetLanguage(code);
            var home = CreateHome();

            var numbers = Number.Matches(home.AllChaptersText).Select(match => match.Value).ToList();

            numbers.ShouldBe(new[] { home.TourEntries.Count.ToString() }, ignoreOrder: false,
                $"{code}: \"{home.AllChaptersText}\" must name the {home.TourEntries.Count} listed chapters");
        }
        finally
        {
            localization.SetLanguage(original);
        }
    }

    [Fact]
    public void HomeList_HasEveryChapterOfTheLearningPath()
    {
        var path = new LearningPathViewModel(new UserPreferencesService(_preferencesPath));

        CreateHome().TourEntries.Count.ShouldBe(path.Chapters.Count);
    }

    [AvaloniaFact]
    public void LanguageSwitch_RefreshesTheHeader()
    {
        var localization = LocalizationService.Instance;
        var original = localization.ActiveLanguageCode;
        var home = CreateHome();
        var changed = new List<string?>();
        home.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        try
        {
            localization.SetLanguage(original == "de" ? "en" : "de");

            changed.ShouldContain(nameof(HomeViewModel.AllChaptersText));
        }
        finally
        {
            localization.SetLanguage(original);
        }
    }

    public void Dispose()
    {
        if (File.Exists(_preferencesPath))
            File.Delete(_preferencesPath);
        if (Directory.Exists(_emptyExamples))
            Directory.Delete(_emptyExamples, recursive: true);
    }

    private HomeViewModel CreateHome()
    {
        var preferences = new UserPreferencesService(_preferencesPath);
        return new HomeViewModel(new RecentProjectsService(preferences), preferences,
            new ExampleDesignsService(new FileExampleCatalog(_emptyExamples)));
    }
}
