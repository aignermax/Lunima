using System.Text;
using CAP_Core.Feedback;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>
/// The fallback without a relay: opens GitHub's prefilled "new issue" page in the browser. The user
/// submits it there, so Lunima never claims an issue was created. A link carries no files, so the
/// chosen attachments (and the full report, when the link had to shorten it) are written to a local
/// folder that is opened for the user to drag into the issue.
/// </summary>
public sealed class GitHubFeedbackTransport : IFeedbackTransport
{
    /// <summary>Name of the full report in the attachment folder.</summary>
    public const string ReportFileName = "report.md";

    private readonly IUrlLauncher _launcher;
    private readonly string _bundleRoot;

    /// <summary>Creates the transport; attachment folders go below <paramref name="bundleRoot"/>.</summary>
    /// <param name="launcher">Opens the browser and the attachment folder.</param>
    /// <param name="bundleRoot">Parent folder for attachment bundles; the temp folder when null.</param>
    public GitHubFeedbackTransport(IUrlLauncher launcher, string? bundleRoot = null)
    {
        _launcher = launcher;
        _bundleRoot = bundleRoot ?? Path.Combine(Path.GetTempPath(), "lunima-feedback");
    }

    /// <inheritdoc/>
    public async Task<FeedbackSendResult> SendAsync(FeedbackPayload payload, CancellationToken cancellationToken)
    {
        var draft = GitHubIssueDraftUrl.Build(payload);
        string? folder = null;
        if (payload.Attachments.Count > 0 || draft.BodyShortened)
        {
            try { folder = await WriteBundleAsync(payload, cancellationToken); }
            catch (OperationCanceledException) { return FeedbackSendResult.Failed(FeedbackFailure.Cancelled); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return FeedbackSendResult.Failed(FeedbackFailure.Server, $"Could not save the attachments: {error.Message}");
            }
        }
        try
        {
            _launcher.Open(draft.Url);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return FeedbackSendResult.Failed(FeedbackFailure.BrowserUnavailable, error.Message) with { ManualFolder = folder };
        }
        if (folder != null)
            TryOpenFolder(folder);
        return new FeedbackSendResult(FeedbackSendStatus.DraftOpened, draft.Url,
            ManualAttachments: payload.Attachments, ManualFolder: folder, BodyShortened: draft.BodyShortened);
    }

    private async Task<string> WriteBundleAsync(FeedbackPayload payload, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(_bundleRoot, payload.ReportId.ToString("N"));
        await Task.Run(async () =>
        {
            Directory.CreateDirectory(folder);
            var report = $"# {payload.Title}\n\n{payload.Body}";
            await File.WriteAllTextAsync(Path.Combine(folder, ReportFileName), report, Encoding.UTF8, cancellationToken);
            foreach (var attachment in payload.Attachments)
                await File.WriteAllBytesAsync(Path.Combine(folder, Path.GetFileName(attachment.FileName)),
                    attachment.Content, cancellationToken);
        }, cancellationToken);
        return folder;
    }

    private void TryOpenFolder(string folder)
    {
        try { _launcher.OpenFileOrDirectory(folder); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // The draft is open and the result names the folder, so the user can still find the files.
        }
    }
}
