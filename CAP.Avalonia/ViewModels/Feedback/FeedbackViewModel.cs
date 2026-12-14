using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.Services.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Feedback;

/// <summary>Retains feedback through preview, cancellation and failed browser handoffs.</summary>
public partial class FeedbackViewModel(IFeedbackTransport transport, FeedbackDialogService dialogs,
    FeedbackEnvironment? environment = null) : ObservableObject
{
    private readonly FeedbackEnvironment _environment = environment ?? FeedbackEnvironment.Capture();
    private bool _dialogOpen;
    [ObservableProperty] private string _reportText = "";
    [ObservableProperty] private int _categoryIndex;
    [ObservableProperty] private bool _includeEnvironment = true;
    [ObservableProperty] private bool _isPreview;
    [ObservableProperty] private string _draftTitle = "";
    [ObservableProperty] private string _draftBody = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _draftOpened;

    /// <summary>Requests closure without sending feedback or changing the design.</summary>
    public event Action? CloseRequested;

    /// <summary>Only version and OS are collected; paths, designs, screenshots and logs are excluded.</summary>
    public string EnvironmentSummary => $"Lunima {_environment.Version} · {_environment.OperatingSystem}";

    private FeedbackDraft Draft => new(DraftTitle, DraftBody);
    /// <summary>Whether the full encoded report needs manual copy and paste.</summary>
    public bool IsTooLong => IsPreview && !transport.CanOpen(Draft);
    /// <summary>The full copyable report, never truncated.</summary>
    public string CopyableDraft => $"{DraftTitle}\n\n{DraftBody}";
    private bool CanPreview() => !string.IsNullOrWhiteSpace(ReportText);
    private bool CanOpenDraft() => IsPreview && !DraftOpened && !IsTooLong && !string.IsNullOrWhiteSpace(DraftBody);
    private bool CanOpenEmptyDraft() => IsPreview && IsTooLong && !DraftOpened;

    // The presenter restores focus before this task completes; the toolbar target must stay enabled.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Open()
    {
        if (_dialogOpen) return;
        _dialogOpen = true;
        DraftOpened = false;
        Status = "";
        try { await dialogs.ShowAsync(this); }
        finally { _dialogOpen = false; }
    }

    [RelayCommand(CanExecute = nameof(CanPreview))]
    private void Preview()
    {
        var category = CategoryIndex switch { 1 => "Idea", 2 => "Praise", _ => "Bug" };
        var draft = FeedbackReport.Create(category, ReportText,
            IncludeEnvironment ? _environment.Version : null,
            IncludeEnvironment ? _environment.OperatingSystem : null);
        DraftTitle = draft.Title;
        DraftBody = draft.Body;
        IsPreview = true;
        Status = "";
    }

    [RelayCommand] private void Edit() => IsPreview = false;
    [RelayCommand] private void Cancel() => CloseRequested?.Invoke();

    [RelayCommand(CanExecute = nameof(CanOpenDraft))]
    private void OpenDraft() { if (CanOpenDraft()) Launch(() => transport.OpenDraft(Draft)); }

    [RelayCommand(CanExecute = nameof(CanOpenEmptyDraft))]
    private void OpenEmptyDraft() { if (CanOpenEmptyDraft()) Launch(transport.OpenEmptyDraft); }

    private void Launch(Action launch)
    {
        if (DraftOpened) return;
        try
        {
            launch();
            DraftOpened = true;
            Status = LocalizationService.Instance.Translate("Feedback.Opened");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status = LocalizationService.Instance.Translate("Feedback.Failed");
        }
    }

    private void RefreshDraft()
    {
        DraftOpened = false;
        Status = "";
        OnPropertyChanged(nameof(IsTooLong));
        OnPropertyChanged(nameof(CopyableDraft));
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        OpenDraftCommand.NotifyCanExecuteChanged();
        OpenEmptyDraftCommand.NotifyCanExecuteChanged();
    }

    partial void OnReportTextChanged(string value) => PreviewCommand.NotifyCanExecuteChanged();
    partial void OnDraftTitleChanged(string value) => RefreshDraft();
    partial void OnDraftBodyChanged(string value) => RefreshDraft();
    partial void OnDraftOpenedChanged(bool value) => RefreshCommands();
    partial void OnIsPreviewChanged(bool value) { OnPropertyChanged(nameof(IsTooLong)); RefreshCommands(); }
}
