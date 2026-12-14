using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CAP.Avalonia.ViewModels.Feedback;
using CAP.Avalonia.Services.Localization;

namespace CAP.Avalonia.Views.Feedback;

/// <summary>Keyboard and clipboard integration for the feedback dialog.</summary>
public partial class FeedbackDialog : UserControl
{
    /// <summary>Creates the focused feedback form.</summary>
    public FeedbackDialog()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) =>
        {
            if (DataContext is FeedbackViewModel model) model.PropertyChanged += ModelChanged;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (DataContext is FeedbackViewModel model) model.PropertyChanged -= ModelChanged;
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || DataContext is not FeedbackViewModel model) return;
            model.CancelCommand.Execute(null);
            e.Handled = true;
        };
    }

    /// <summary>The initial keyboard target.</summary>
    public Control InitialInput => DataContext is FeedbackViewModel { IsPreview: true } ? DraftBodyInput : ReportTextBox;

    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FeedbackViewModel.IsPreview))
            Dispatcher.UIThread.Post(() => InitialInput.Focus());
    }

    private async void CopyDraft_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not FeedbackViewModel model) return;
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard
                ?? throw new InvalidOperationException("Clipboard unavailable");
            await clipboard.SetTextAsync(model.CopyableDraft);
            model.Status = LocalizationService.Instance.Translate("Feedback.Copied");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            model.Status = LocalizationService.Instance.Translate("Feedback.CopyFailed");
        }
    }
}
