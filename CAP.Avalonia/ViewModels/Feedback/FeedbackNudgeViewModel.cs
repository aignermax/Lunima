using CAP_Core.Feedback.Nudge;
using CAP.Avalonia.Services.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Feedback;

/// <summary>
/// The glowing dot on the Feedback button. It only changes the button's look and tooltip: it never
/// opens anything, moves focus or blocks input. Timing rules live in <see cref="FeedbackNudgePolicy"/>.
/// </summary>
public partial class FeedbackNudgeViewModel : ObservableObject
{
    private readonly FeedbackNudgePolicy _policy;

    [ObservableProperty]
    private bool _isVisible;

    [ObservableProperty]
    private bool _isAfterError;

    /// <summary>Creates the cue on <paramref name="policy"/>, switched on or off by the saved setting.</summary>
    public FeedbackNudgeViewModel(FeedbackNudgePolicy policy, bool enabled = true)
    {
        _policy = policy;
        _policy.IsEnabled = enabled;
    }

    /// <summary>Whether the cue may show (Settings → Feedback).</summary>
    public bool IsEnabled
    {
        get => _policy.IsEnabled;
        set
        {
            if (_policy.IsEnabled == value)
                return;
            _policy.IsEnabled = value;
            OnPropertyChanged();
            Refresh();
        }
    }

    /// <summary>The button's tooltip: an invitation after an error, the plain label otherwise.</summary>
    public string ToolTip => LocalizationService.Instance.Translate(IsAfterError ? "Feedback.NudgeAfterError" : "Feedback.ButtonTip");

    /// <summary>User input happened (pointer or key).</summary>
    public void RecordActivity()
    {
        _policy.RecordActivity();
        Refresh();
    }

    /// <summary>An error was logged.</summary>
    public void RecordError()
    {
        _policy.RecordError();
        Refresh();
    }

    /// <summary>Re-evaluates time-limited cues (called by a slow timer).</summary>
    public void Refresh()
    {
        var cue = _policy.Current;
        IsVisible = cue != FeedbackNudgeCue.None;
        IsAfterError = cue == FeedbackNudgeCue.AfterError;
    }

    /// <summary>The user clicked Feedback: the cue goes away.</summary>
    public void Acknowledge()
    {
        _policy.Acknowledge();
        Refresh();
    }

    partial void OnIsAfterErrorChanged(bool value) => OnPropertyChanged(nameof(ToolTip));
}
