using CAP_Core.Feedback.Nudge;
using CAP_Core.Preferences;
using CAP.Avalonia.ViewModels.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.ViewModels;

/// <summary>Settings → Feedback: the reminder switch is saved and takes effect at once.</summary>
[Collection("LocalizationSingleton")]
public class FeedbackSettingsViewModelTests
{
    [Fact]
    public void SwitchingTheReminderOff_SavesIt_AndHidesTheDot()
    {
        var preferences = new MemoryPreferences();
        var nudge = new FeedbackNudgeViewModel(new FeedbackNudgePolicy(new ManualClock()));
        nudge.RecordError();
        var settings = new FeedbackSettingsViewModel(preferences, nudge);
        settings.ShowReminder.ShouldBeTrue();

        settings.ShowReminder = false;

        preferences.Enabled.ShouldBeFalse();
        nudge.IsVisible.ShouldBeFalse();
        nudge.RecordError();
        nudge.IsVisible.ShouldBeFalse();
    }

    [Fact]
    public void SavedChoice_IsShown()
    {
        var settings = new FeedbackSettingsViewModel(new MemoryPreferences { Enabled = false },
            new FeedbackNudgeViewModel(new FeedbackNudgePolicy()));

        settings.ShowReminder.ShouldBeFalse();
    }

    private sealed class MemoryPreferences : IFeedbackPreferences
    {
        public bool Enabled { get; set; } = true;
        public bool GetFeedbackNudgeEnabled() => Enabled;
        public void SetFeedbackNudgeEnabled(bool enabled) => Enabled = enabled;
    }
}
