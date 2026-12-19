using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Feedback;

namespace CAP.Avalonia.Views.Feedback;

/// <summary>
/// The feedback panel at the editor's right edge. Esc inside the panel closes it (before the
/// shell's own Esc handling sees the key); focus then returns to the Feedback button.
/// </summary>
public partial class FeedbackPanel : UserControl
{
    private FeedbackViewModel? _model;

    /// <summary>Creates the panel.</summary>
    public FeedbackPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Rebind(DataContext as FeedbackViewModel);
        KeyDown += OnKeyDown;
    }

    /// <summary>Raised when Esc closed the panel, so the shell can put focus back on the button.</summary>
    public event Action? ClosedByKeyboard;

    /// <summary>The report text field.</summary>
    public TextBox ReportTextBox => FeedbackTextBox;

    private void Rebind(FeedbackViewModel? model)
    {
        if (_model != null)
            _model.FocusRequested -= FocusText;
        _model = model;
        if (_model != null)
            _model.FocusRequested += FocusText;
    }

    private void FocusText() => Dispatcher.UIThread.Post(() =>
    {
        if (_model is { IsComposing: true })
            FeedbackTextBox.Focus();
        else
            FeedbackCloseButton.Focus();
    }, DispatcherPriority.Background);

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _model is not { IsOpen: true } model)
            return;
        model.CloseCommand.Execute(null);
        e.Handled = true;
        ClosedByKeyboard?.Invoke();
    }

    private async void CopyReport_Click(object? sender, RoutedEventArgs e)
    {
        if (_model == null)
            return;
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard
                ?? throw new InvalidOperationException("No clipboard available.");
            await clipboard.SetTextAsync(_model.CopyableReport);
            FeedbackCopyStatus.Text = LocalizationService.Instance.Translate("Feedback.Copied");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            FeedbackCopyStatus.Text = LocalizationService.Instance.Translate("Feedback.CopyFailed");
        }
    }
}
