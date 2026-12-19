using CAP_Core.Preferences;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Feedback;

/// <summary>Settings → Feedback: turns the Feedback button's reminder dot on or off.</summary>
public partial class FeedbackSettingsViewModel : ObservableObject
{
    private readonly IFeedbackPreferences _preferences;
    private readonly FeedbackNudgeViewModel _nudge;

    [ObservableProperty]
    private bool _showReminder;

    /// <summary>Creates the page model from the saved preference.</summary>
    public FeedbackSettingsViewModel(IFeedbackPreferences preferences, FeedbackNudgeViewModel nudge)
    {
        (_preferences, _nudge) = (preferences, nudge);
        _showReminder = preferences.GetFeedbackNudgeEnabled();
    }

    partial void OnShowReminderChanged(bool value)
    {
        _preferences.SetFeedbackNudgeEnabled(value);
        _nudge.IsEnabled = value;
    }
}
