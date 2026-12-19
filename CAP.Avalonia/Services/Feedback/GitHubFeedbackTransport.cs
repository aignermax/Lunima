using System.Text;
using CAP_Core.Feedback;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>
/// The fallback without a relay: opens GitHub's prefilled "new issue" page in the browser. The user
/// submits it there, so Lunima never claims an issue was created. A link carries no files, so the
/// chosen attachments (and the full report, when the link had to shorten it) are written to a local
/// folder that is opened for the user to drag into the issue. The web app has no folder to show:
/// there each file is offered as a download instead.
/// </summary>
public sealed class GitHubFeedbackTransport : IFeedbackTransport
{
    /// <summary>Name of the full report in the attachment folder.</summary>
    public const string ReportFileName = "report.md";

    /// <summary>Bundles older than this are deleted before a new one is written.</summary>
    public static readonly TimeSpan BundleLifetime = TimeSpan.FromDays(7);

    private readonly IUrlLauncher _launcher;
    private readonly string _bundleRoot;
    private readonly TimeProvider _clock;

    /// <summary>Creates the transport; attachment folders go below <paramref name="bundleRoot"/>.</summary>
    /// <param name="launcher">Opens the browser and the attachment folder (or offers downloads).</param>
    /// <param name="bundleRoot">Parent folder for attachment bundles; the temp folder when null.</param>
    /// <param name="offerDownloads">True in the web app: offer each file as a download instead of opening a folder.</param>
    /// <param name="clock">Clock for the bundle clean-up; the system clock when null.</param>
    public GitHubFeedbackTransport(IUrlLauncher launcher, string? bundleRoot = null, bool offerDownloads = false,
        TimeProvider? clock = null)
    {
        _launcher = launcher;
        _bundleRoot = bundleRoot ?? Path.Combine(Path.GetTempPath(), "lunima-feedback");
        OffersDownloads = offerDownloads;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>True when files are offered as downloads (web app) rather than shown in a folder.</summary>
    public bool OffersDownloads { get; }

    /// <inheritdoc/>
    public async Task<FeedbackSendResult> SendAsync(FeedbackPayload payload, CancellationToken cancellationToken)
    {
        var draft = GitHubIssueDraftUrl.Build(payload);
        IReadOnlyList<string> files = Array.Empty<string>();
        if (payload.Attachments.Count > 0 || draft.BodyShortened)
        {
            try { files = await WriteBundleAsync(payload, cancellationToken); }
            catch (OperationCanceledException) { return FeedbackSendResult.Failed(FeedbackFailure.Cancelled); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return FeedbackSendResult.Failed(FeedbackFailure.Server, $"Could not save the attachments: {error.Message}");
            }
        }
        var folder = files.Count > 0 && !OffersDownloads ? Path.GetDirectoryName(files[0]) : null;
        try
        {
            _launcher.Open(draft.Url);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return FeedbackSendResult.Failed(FeedbackFailure.BrowserUnavailable, error.Message) with { ManualFolder = folder };
        }
        Hand(files, folder);
        return new FeedbackSendResult(FeedbackSendStatus.DraftOpened, draft.Url,
            ManualAttachments: payload.Attachments, ManualFolder: folder, BodyShortened: draft.BodyShortened,
            OfferedAsDownloads: OffersDownloads && files.Count > 0);
    }

    private async Task<IReadOnlyList<string>> WriteBundleAsync(FeedbackPayload payload, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(_bundleRoot, payload.ReportId.ToString("N"));
        return await Task.Run(async () =>
        {
            PruneOldBundles();
            Directory.CreateDirectory(folder);
            var files = new List<string> { Path.Combine(folder, ReportFileName) };
            await File.WriteAllTextAsync(files[0], $"# {payload.Title}\n\n{payload.Body}", Encoding.UTF8, cancellationToken);
            foreach (var attachment in payload.Attachments)
            {
                var path = Path.Combine(folder, Path.GetFileName(attachment.FileName));
                await File.WriteAllBytesAsync(path, attachment.Content, cancellationToken);
                files.Add(path);
            }
            return (IReadOnlyList<string>)files;
        }, cancellationToken);
    }

    private void PruneOldBundles()
    {
        if (!Directory.Exists(_bundleRoot))
            return;
        var cutoff = _clock.GetUtcNow().UtcDateTime - BundleLifetime;
        foreach (var bundle in Directory.EnumerateDirectories(_bundleRoot))
        {
            try
            {
                if (Directory.GetLastWriteTimeUtc(bundle) < cutoff)
                    Directory.Delete(bundle, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A bundle still open elsewhere is removed on a later send.
            }
        }
    }

    private void Hand(IReadOnlyList<string> files, string? folder)
    {
        try
        {
            if (OffersDownloads)
                foreach (var file in files)
                    _launcher.OpenFileOrDirectory(file);
            else if (folder != null)
                _launcher.OpenFileOrDirectory(folder);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // The draft is open and the result names the files, so the user can still add them.
        }
    }
}
