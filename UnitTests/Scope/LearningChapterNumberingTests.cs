using System.Text.Json;
using CAP.Avalonia.Services;
using Shouldly;
using Xunit;

namespace UnitTests.Scope;

/// <summary>
/// Learning-path progress saved before the path was cut to three chapters carries over:
/// the tutorial stays chapter 1, chiplets (old 6) becomes 2, manufacturing (old 7) becomes 3,
/// and progress in the retired chapters 2–5 is dropped.
/// </summary>
public sealed class LearningChapterNumberingTests : IDisposable
{
    private readonly string _preferencesPath = Path.Combine(Path.GetTempPath(), $"lunima-learning-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_preferencesPath)) File.Delete(_preferencesPath);
    }

    [Fact]
    public void LegacyProgress_IsMappedOntoTheThreeChapters()
    {
        WriteLegacyPreferences(completed: new[] { 1, 2, 3, 4, 5, 6, 7 }, last: 7);

        var preferences = new UserPreferencesService(_preferencesPath);

        preferences.GetCompletedLearningChapters().ShouldBe(new[] { 1, 2, 3 });
        preferences.GetLastLearningChapter().ShouldBe(3);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 2)]
    [InlineData(6, 2)]
    [InlineData(7, 3)]
    [InlineData(42, 1)]
    public void LegacyLastChapter_ResumesAtTheMatchingChapter(int legacyLast, int expected)
    {
        WriteLegacyPreferences(completed: new[] { 2, 4 }, last: legacyLast);

        var preferences = new UserPreferencesService(_preferencesPath);

        preferences.GetLastLearningChapter().ShouldBe(expected);
        preferences.GetCompletedLearningChapters().ShouldBeEmpty("chapters 2–5 no longer exist");
    }

    [Fact]
    public void SavedProgress_IsReadBackUnchanged()
    {
        WriteLegacyPreferences(completed: new[] { 1 }, last: 1);
        var preferences = new UserPreferencesService(_preferencesPath);

        preferences.SetLearningProgress(new[] { 1, 2 }, current: 2);
        var reloaded = new UserPreferencesService(_preferencesPath);

        reloaded.GetCompletedLearningChapters().ShouldBe(new[] { 1, 2 });
        reloaded.GetLastLearningChapter().ShouldBe(2);
    }

    private void WriteLegacyPreferences(int[] completed, int last) =>
        File.WriteAllText(_preferencesPath, JsonSerializer.Serialize(new
        {
            CompletedLearningChapters = completed,
            LastLearningChapter = last,
        }));
}
