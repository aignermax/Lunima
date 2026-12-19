namespace CAP_Core.Preferences;

/// <summary>Persisted choice whether the Feedback button may show its reminder dot.</summary>
public interface IFeedbackPreferences
{
    /// <summary>True (the default) when the reminder dot may show.</summary>
    bool GetFeedbackNudgeEnabled();

    /// <summary>Stores whether the reminder dot may show.</summary>
    void SetFeedbackNudgeEnabled(bool enabled);
}
