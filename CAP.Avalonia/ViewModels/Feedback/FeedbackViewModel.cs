using CAP_Core.Feedback;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Feedback;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Feedback;

/// <summary>Where the feedback panel is in its flow.</summary>
public enum FeedbackStage
{
    /// <summary>Writing the report and choosing attachments.</summary>
    Compose,
    /// <summary>Reviewing exactly what will be sent.</summary>
    Preview,
    /// <summary>After a send: created, draft opened, or failed.</summary>
    Result,
}

/// <summary>
/// The non-modal feedback panel at the right edge of the editor. Nothing leaves the app until the
/// user presses Send on the preview; attachments are captured only when ticked. One instance per
/// session, so a draft survives closing and reopening the panel.
/// </summary>
public partial class FeedbackViewModel : ObservableObject
{
    private bool _applyingPrepared;
    private readonly FeedbackReportAssembler _assembler;
    private readonly FeedbackDelivery _delivery;
    private readonly IUrlLauncher _urls;
    private CancellationTokenSource? _work;
    private Guid _reportId = Guid.NewGuid();

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private FeedbackStage _stage = FeedbackStage.Compose;
    [ObservableProperty] private FeedbackCategory _category = FeedbackCategory.Bug;
    [ObservableProperty] private string _reportText = "";
    [ObservableProperty] private bool _includeDiagnostics;
    [ObservableProperty] private bool _includeScreenshot;
    [ObservableProperty] private bool _includeDesign;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private FeedbackPreview? _preview;
    [ObservableProperty] private FeedbackOutcome? _outcome;

    /// <summary>Creates the panel model.</summary>
    public FeedbackViewModel(FeedbackReportAssembler assembler, FeedbackDelivery delivery, FeedbackNudgeViewModel nudge, IUrlLauncher urls)
    {
        (_assembler, _delivery, _urls) = (assembler, delivery, urls);
        Nudge = nudge;
    }

    /// <summary>Raised when the panel opens, so the view can focus the text field.</summary>
    public event Action? FocusRequested;

    /// <summary>The cue on the Feedback button.</summary>
    public FeedbackNudgeViewModel Nudge { get; }

    /// <summary>True when the relay files issues; false when a browser draft is opened.</summary>
    public bool UsesRelay => _delivery.UsesRelay;

    /// <summary>Remaining characters, shown under the text field.</summary>
    public int RemainingCharacters => FeedbackLimits.MaxTextCharacters - ReportText.Length;

    /// <summary>True on the compose step.</summary>
    public bool IsComposing => Stage == FeedbackStage.Compose;

    /// <summary>True on the preview step.</summary>
    public bool IsPreviewing => Stage == FeedbackStage.Preview;

    /// <summary>True after a send.</summary>
    public bool HasOutcome => Stage == FeedbackStage.Result;

    /// <summary>Bug selected (radio binding).</summary>
    public bool IsBug { get => Category == FeedbackCategory.Bug; set { if (value) Category = FeedbackCategory.Bug; } }

    /// <summary>Idea selected (radio binding).</summary>
    public bool IsIdea { get => Category == FeedbackCategory.Idea; set { if (value) Category = FeedbackCategory.Idea; } }

    /// <summary>Praise selected (radio binding).</summary>
    public bool IsPraise { get => Category == FeedbackCategory.Praise; set { if (value) Category = FeedbackCategory.Praise; } }

    /// <summary>The full report as plain text, for copying when a send failed.</summary>
    public string CopyableReport => Preview is { } preview ? $"{preview.Title}\n\n{preview.Body}" : ReportText;

    [RelayCommand]
    private void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    /// <summary>Opens the panel, clears the button's cue and asks the view to focus the text.</summary>
    public void Open()
    {
        Nudge.Acknowledge();
        IsOpen = true;
        FocusRequested?.Invoke();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    private bool CanPreview() => !IsBusy && !string.IsNullOrWhiteSpace(ReportText) && RemainingCharacters >= 0;

    [RelayCommand(CanExecute = nameof(CanPreview))]
    private async Task ShowPreview()
    {
        var choices = new FeedbackChoices(Category, ReportText, IncludeDiagnostics, IncludeScreenshot, IncludeDesign);
        var reportId = _reportId;
        await RunBusy(async token =>
        {
            var assembly = await _assembler.AssembleAsync(reportId, choices, token);
            // Edited while the attachments were captured: this preview no longer matches the panel.
            if (reportId != _reportId)
                return;
            ShowPreviewOf(FeedbackPayloadBuilder.Build(assembly.Report), assembly.Failures);
        });
    }

    [RelayCommand]
    private void Back()
    {
        Stage = FeedbackStage.Compose;
        Preview = null;
        Outcome = null;
    }

    private bool CanSend() => !IsBusy && Preview != null;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task Send() => Deliver(_delivery.Primary, UsesRelay);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendAsDraft() => Deliver(_delivery.Draft, viaRelay: false);

    [RelayCommand]
    private void CancelWork() => _work?.Cancel();

    [RelayCommand]
    private void OpenIssue()
    {
        if (Outcome?.Result.IssueUrl is { } url)
            _urls.Open(url);
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (Outcome?.Result.ManualFolder is { } folder)
            _urls.OpenFileOrDirectory(folder);
    }

    [RelayCommand]
    private void NewReport()
    {
        ReportText = "";
        Back();
        _reportId = Guid.NewGuid();
    }

    private async Task Deliver(IFeedbackTransport transport, bool viaRelay)
    {
        // A report that was filed or opened as a draft is never sent a second time.
        if (Preview is not { } preview || Outcome is { IsFailed: false })
            return;
        await RunBusy(async token =>
        {
            var result = await transport.SendAsync(preview.Payload, token);
            Outcome = new FeedbackOutcome(result, viaRelay);
            Stage = FeedbackStage.Result;
        });
    }

    private async Task RunBusy(Func<CancellationToken, Task> work)
    {
        using var cancellation = new CancellationTokenSource();
        _work = cancellation;
        IsBusy = true;
        try { await work(cancellation.Token); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally
        {
            IsBusy = false;
            _work = null;
        }
    }

    partial void OnStageChanged(FeedbackStage value)
    {
        OnPropertyChanged(nameof(IsComposing));
        OnPropertyChanged(nameof(IsPreviewing));
        OnPropertyChanged(nameof(HasOutcome));
    }

    partial void OnCategoryChanged(FeedbackCategory value)
    {
        OnPropertyChanged(nameof(IsBug));
        OnPropertyChanged(nameof(IsIdea));
        OnPropertyChanged(nameof(IsPraise));
        ContentChanged();
    }

    partial void OnReportTextChanged(string value)
    {
        OnPropertyChanged(nameof(RemainingCharacters));
        ContentChanged();
    }

    partial void OnIncludeDiagnosticsChanged(bool value) => ContentChanged();
    partial void OnIncludeScreenshotChanged(bool value) => ContentChanged();
    partial void OnIncludeDesignChanged(bool value) => ContentChanged();
    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsIdle));
        RefreshCommands();
    }
    partial void OnPreviewChanged(FeedbackPreview? value)
    {
        OnPropertyChanged(nameof(CopyableReport));
        RefreshCommands();
    }

    /// <summary>Any edit makes it a new report: a fresh id, so a retry can never resend stale text.</summary>
    private void ContentChanged()
    {
        if (_applyingPrepared)
            return;
        _reportId = Guid.NewGuid();
        if (Stage != FeedbackStage.Compose)
            Back();
        ShowPreviewCommand.NotifyCanExecuteChanged();
    }

    private void RefreshCommands()
    {
        ShowPreviewCommand.NotifyCanExecuteChanged();
        SendCommand.NotifyCanExecuteChanged();
        SendAsDraftCommand.NotifyCanExecuteChanged();
    }
}
