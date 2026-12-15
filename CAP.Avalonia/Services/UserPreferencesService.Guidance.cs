namespace CAP.Avalonia.Services;

public partial class UserPreferencesService
{
    /// <summary>Completed learning-path chapters, in the current chapter numbering.</summary>
    public IReadOnlyList<int> GetCompletedLearningChapters() =>
        LearningChapterNumbering.Completed(_preferences.CompletedLearningChapters, _preferences.LearningChapterNumberingVersion);

    /// <summary>The learning-path chapter the user worked on last, in the current chapter numbering.</summary>
    public int GetLastLearningChapter() =>
        LearningChapterNumbering.Last(_preferences.LastLearningChapter, _preferences.LearningChapterNumberingVersion);

    /// <summary>Stores learning-path progress in the current chapter numbering.</summary>
    public void SetLearningProgress(IEnumerable<int> completed, int current)
    {
        _preferences.CompletedLearningChapters = completed.Where(LearningChapterNumbering.IsValid).Distinct().Order().ToList();
        _preferences.LastLearningChapter = Math.Clamp(current, 1, LearningChapterNumbering.ChapterCount);
        _preferences.LearningChapterNumberingVersion = LearningChapterNumbering.CurrentVersion;
        Save();
    }
    public bool GetGuidedLearningEnabled() => _preferences.GuidedLearningEnabled;

    public void SetGuidedLearningEnabled(bool enabled)
    {
        _preferences.GuidedLearningEnabled = enabled;
        Save();
    }
}
