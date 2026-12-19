using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;

namespace CAP.Avalonia.ViewModels.Feedback;

public partial class FeedbackViewModel
{
    /// <summary>False while attachments are captured or the report is sent: the inputs are locked then.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>
    /// Shows a report an agent prepared (<c>report_issue</c>) in the panel's preview, so the user sees
    /// exactly what would be published and decides with Send. Nothing is sent by this call.
    /// </summary>
    /// <param name="choices">What the agent asked for: kind, text and ticked parts.</param>
    /// <param name="payload">The prepared payload, sent unchanged if the user presses Send.</param>
    /// <param name="failures">Ticked parts that could not be captured.</param>
    public void ShowForConfirmation(FeedbackChoices choices, FeedbackPayload payload, IReadOnlyDictionary<FeedbackPart, string> failures)
    {
        _work?.Cancel();
        _applyingPrepared = true;
        try
        {
            Category = choices.Category;
            ReportText = choices.Text;
            IncludeDiagnostics = choices.Diagnostics;
            IncludeScreenshot = choices.Screenshot;
            IncludeDesign = choices.Design;
        }
        finally
        {
            _applyingPrepared = false;
        }
        _reportId = payload.ReportId;
        ShowPreviewOf(payload, failures);
        Open();
    }

    private void ShowPreviewOf(FeedbackPayload payload, IReadOnlyDictionary<FeedbackPart, string> failures)
    {
        Outcome = null;
        Preview = new FeedbackPreview(payload, failures, UsesRelay, _delivery.DraftOffersDownloads);
        Stage = FeedbackStage.Preview;
        ShowPreviewCommand.NotifyCanExecuteChanged();
    }
}
