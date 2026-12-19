namespace CAP_Core.Feedback;

/// <summary>What kind of feedback the user gives; bugs are labelled separately on GitHub.</summary>
public enum FeedbackCategory
{
    /// <summary>Something does not work as expected.</summary>
    Bug,
    /// <summary>A suggestion or wish.</summary>
    Idea,
    /// <summary>Something the user likes.</summary>
    Praise,
}

/// <summary>A file the user explicitly chose to attach.</summary>
/// <param name="FileName">Name shown in the preview and used on upload.</param>
/// <param name="MediaType">MIME type, e.g. <c>image/png</c>.</param>
/// <param name="Content">The exact bytes that will be sent.</param>
public sealed record FeedbackAttachment(string FileName, string MediaType, byte[] Content);

/// <summary>Opt-in environment facts. No file paths, file names or design geometry.</summary>
/// <param name="AppVersion">Lunima version.</param>
/// <param name="OperatingSystem">Operating system description.</param>
/// <param name="DesignSummary">Counts describing the open design, one fact per line.</param>
/// <param name="LogLines">The last error-console lines, oldest first.</param>
/// <param name="LogTruncated">True when older lines or long messages were left out.</param>
public sealed record FeedbackDiagnostics(string AppVersion, string OperatingSystem,
    IReadOnlyList<string> DesignSummary, IReadOnlyList<string> LogLines, bool LogTruncated);

/// <summary>
/// One report as the user composed it. Everything optional is null unless the user ticked it, so
/// the payload builder cannot include data the user did not choose.
/// </summary>
/// <param name="ReportId">Stable id of this report; lets the relay recognise a retried send.</param>
/// <param name="Category">Bug, idea or praise.</param>
/// <param name="Text">The user's own words.</param>
/// <param name="Diagnostics">Opt-in diagnostics, or null.</param>
/// <param name="Screenshot">Opt-in screenshot, or null.</param>
/// <param name="Design">Opt-in copy of the open design, or null.</param>
public sealed record FeedbackReport(Guid ReportId, FeedbackCategory Category, string Text,
    FeedbackDiagnostics? Diagnostics = null, FeedbackAttachment? Screenshot = null, FeedbackAttachment? Design = null)
{
    /// <summary>The chosen attachments in a fixed order: screenshot first, then the design.</summary>
    public IReadOnlyList<FeedbackAttachment> Attachments =>
        new[] { Screenshot, Design }.OfType<FeedbackAttachment>().ToArray();
}

/// <summary>Exactly what leaves the app: shown verbatim in the preview, then sent unchanged.</summary>
/// <param name="ReportId">Stable id of the report (idempotency key for the relay).</param>
/// <param name="Category">Bug, idea or praise.</param>
/// <param name="Title">Issue title.</param>
/// <param name="Body">Issue body (Markdown).</param>
/// <param name="Labels">Labels the issue should carry; never <c>agent-task</c>.</param>
/// <param name="Attachments">Files the user chose to attach.</param>
public sealed record FeedbackPayload(Guid ReportId, FeedbackCategory Category, string Title, string Body,
    IReadOnlyList<string> Labels, IReadOnlyList<FeedbackAttachment> Attachments);
