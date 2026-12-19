using Avalonia.Media.Imaging;
using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.Services.Localization;

namespace CAP.Avalonia.ViewModels.Feedback;

/// <summary>
/// The exact payload shown before sending: title, body, labels, attachments and where it goes.
/// Read-only on purpose: what the user sees here is what Send hands to the transport. On the way to
/// GitHub the relay adds only links to the stored attachments and keeps "@name" from notifying
/// anyone (an invisible character after the @); the text itself is not changed.
/// </summary>
public sealed class FeedbackPreview
{
    private readonly bool _draftOffersDownloads;

    /// <summary>Creates the preview of <paramref name="payload"/>.</summary>
    /// <param name="payload">The payload Send will deliver.</param>
    /// <param name="failures">Ticked parts that could not be captured.</param>
    /// <param name="usesRelay">True when the relay files the issue, false for a browser draft.</param>
    /// <param name="draftOffersDownloads">True in the web app: the draft hands files over as downloads.</param>
    public FeedbackPreview(FeedbackPayload payload, IReadOnlyDictionary<FeedbackPart, string> failures, bool usesRelay,
        bool draftOffersDownloads = false)
    {
        Payload = payload;
        UsesRelay = usesRelay;
        _draftOffersDownloads = draftOffersDownloads;
        AttachmentLines = payload.Attachments
            .Select(a => $"{a.FileName} · {FeedbackPayloadBuilder.FormatSize(a.Content.LongLength)}").ToArray();
        FailureText = failures.Count == 0 ? null : string.Format(Translate("Feedback.PartFailed"),
            string.Join("; ", failures.Select(f => $"{PartName(f.Key)}: {f.Value}")));
        LinkShortened = !usesRelay && GitHubIssueDraftUrl.Build(payload).BodyShortened;
        ScreenshotImage = Decode(payload.Attachments.FirstOrDefault(a => a.FileName == FeedbackScreenshotCapture.FileName));
    }

    /// <summary>The payload Send delivers.</summary>
    public FeedbackPayload Payload { get; }

    /// <summary>True when the relay files the issue.</summary>
    public bool UsesRelay { get; }

    /// <summary>Issue title.</summary>
    public string Title => Payload.Title;

    /// <summary>Issue body, verbatim.</summary>
    public string Body => Payload.Body;

    /// <summary>The labels, comma-separated.</summary>
    public string Labels => string.Join(", ", Payload.Labels);

    /// <summary>One line per attachment: name and size.</summary>
    public IReadOnlyList<string> AttachmentLines { get; }

    /// <summary>True when at least one file is attached.</summary>
    public bool HasAttachments => AttachmentLines.Count > 0;

    /// <summary>Which ticked parts failed and why, or null.</summary>
    public string? FailureText { get; }

    /// <summary>True when a ticked part failed.</summary>
    public bool HasFailures => FailureText != null;

    /// <summary>True when the browser link can only carry the start of the body.</summary>
    public bool LinkShortened { get; }

    /// <summary>The attached screenshot, for a thumbnail; null without one.</summary>
    public Bitmap? ScreenshotImage { get; }

    /// <summary>Where the report goes and how, in the user's language.</summary>
    public string Destination => Translate(UsesRelay ? "Feedback.DestinationRelay" : "Feedback.DestinationDraft");

    /// <summary>Label of the send button: "Send" for the relay, "Open GitHub draft" otherwise.</summary>
    public string SendLabel => Translate(UsesRelay ? "Feedback.Send" : "Feedback.OpenDraft");

    /// <summary>Extra note for the browser draft: files and long text must be added by hand.</summary>
    public string? DraftNote => UsesRelay || !(LinkShortened || HasAttachments) ? null
        : _draftOffersDownloads ? Translate("Feedback.DraftNoteDownloads")
        : LinkShortened ? Translate("Feedback.DraftNoteShortened")
        : HasAttachments ? Translate("Feedback.DraftNoteAttachments") : null;

    /// <summary>True when <see cref="DraftNote"/> has text.</summary>
    public bool HasDraftNote => DraftNote != null;

    private static string PartName(FeedbackPart part) => Translate(part switch
    {
        FeedbackPart.Diagnostics => "Feedback.AttachDiagnostics",
        FeedbackPart.Screenshot => "Feedback.AttachScreenshot",
        _ => "Feedback.AttachDesign",
    });

    private static Bitmap? Decode(FeedbackAttachment? png)
    {
        if (png == null)
            return null;
        try
        {
            using var stream = new MemoryStream(png.Content);
            return new Bitmap(stream);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);
}
