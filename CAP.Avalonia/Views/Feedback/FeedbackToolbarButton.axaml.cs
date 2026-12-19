using Avalonia.Controls;

namespace CAP.Avalonia.Views.Feedback;

/// <summary>
/// The permanent Feedback button with its reminder dot. Its data context is the session's
/// <see cref="ViewModels.Feedback.FeedbackViewModel"/>, set by the shell.
/// </summary>
public partial class FeedbackToolbarButton : UserControl
{
    /// <summary>Creates the button.</summary>
    public FeedbackToolbarButton()
    {
        InitializeComponent();
    }

    /// <summary>The button itself, for keyboard focus after the panel closes.</summary>
    public Button Button => FeedbackButton;

    /// <summary>Shows or hides the text label (hidden on phone-width layouts).</summary>
    public bool ShowLabel
    {
        get => FeedbackLabel.IsVisible;
        set => FeedbackLabel.IsVisible = value;
    }
}
