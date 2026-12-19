using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Settings;

namespace CAP.Avalonia.ViewModels.Feedback;

/// <summary>The Feedback page in the Settings window.</summary>
public sealed class FeedbackSettingsPage : LocalizedSettingsPage
{
    /// <summary>Creates the page.</summary>
    public FeedbackSettingsPage(FeedbackSettingsViewModel viewModel, LocalizationService localization)
        : base("Feedback.SettingsTitle", localization)
    {
        ViewModel = viewModel;
    }

    /// <inheritdoc/>
    public override string Icon => "Icon.MessageSquare";

    /// <inheritdoc/>
    public override object ViewModel { get; }
}
