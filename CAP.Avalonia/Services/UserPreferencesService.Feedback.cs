namespace CAP.Avalonia.Services;

/// <summary>The feedback reminder switch (Settings → Feedback).</summary>
public partial class UserPreferencesService
{
    /// <summary>Gets whether the Feedback button may show its reminder dot. On by default.</summary>
    public bool GetFeedbackNudgeEnabled() => _preferences.FeedbackNudgeEnabled;

    /// <summary>Sets whether the Feedback button may show its reminder dot and saves preferences.</summary>
    public void SetFeedbackNudgeEnabled(bool enabled)
    {
        _preferences.FeedbackNudgeEnabled = enabled;
        Save();
    }
}
