using System.Globalization;
using System.Text;

namespace CAP_Core.Feedback;

/// <summary>
/// Turns a <see cref="FeedbackReport"/> into the exact issue title, body and labels. The panel's
/// preview, the GitHub draft link, the relay and the agent bridge's <c>report_issue</c> all use
/// this one builder, so what the user reviews is what is sent.
/// </summary>
public static class FeedbackPayloadBuilder
{
    /// <summary>Marker the relay uses to recognise a retried report.</summary>
    public const string ReportIdMarker = "lunima-feedback-id";

    private const string Ellipsis = "…";

    /// <summary>Builds the payload; throws when the text is empty or too long.</summary>
    public static FeedbackPayload Build(FeedbackReport report)
    {
        var text = report.Text.Trim();
        if (text.Length == 0)
            throw new ArgumentException("The report text is empty.", nameof(report));
        if (text.Length > FeedbackLimits.MaxTextCharacters)
            throw new ArgumentException($"The report text exceeds {FeedbackLimits.MaxTextCharacters} characters.", nameof(report));
        return new FeedbackPayload(report.ReportId, report.Category, Title(report.Category, text),
            Body(report, text), Labels(report.Category), report.Attachments);
    }

    /// <summary>The labels for <paramref name="category"/>: always the feedback label, bugs also <c>bug</c>.</summary>
    public static IReadOnlyList<string> Labels(FeedbackCategory category) => category == FeedbackCategory.Bug
        ? new[] { FeedbackLimits.FeedbackLabel, FeedbackLimits.BugLabel }
        : new[] { FeedbackLimits.FeedbackLabel };

    /// <summary>A human-readable size such as <c>12.3 KB</c>, culture-invariant.</summary>
    public static string FormatSize(long bytes) => bytes < 1024
        ? string.Create(CultureInfo.InvariantCulture, $"{bytes} B")
        : bytes < 1024 * 1024
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.0} KB")
            : string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0.0} MB");

    private static string Title(FeedbackCategory category, string text)
    {
        var firstLine = text.Split('\n', 2)[0].Trim();
        var prefix = $"[{category}] ";
        var room = FeedbackLimits.MaxTitleCharacters - prefix.Length;
        if (firstLine.Length > room)
        {
            var keep = room - Ellipsis.Length;
            if (char.IsHighSurrogate(firstLine[keep - 1]))
                keep--;
            firstLine = firstLine[..keep].TrimEnd() + Ellipsis;
        }
        return prefix + firstLine;
    }

    private static string Body(FeedbackReport report, string text)
    {
        var body = new StringBuilder(text).Append("\n\n---\n");
        body.Append("**Type:** ").Append(report.Category).Append('\n');
        if (report.Diagnostics is { } diagnostics)
            AppendDiagnostics(body, diagnostics);
        if (report.Attachments.Count > 0)
        {
            body.Append("\n**Attachments**\n");
            foreach (var attachment in report.Attachments)
                body.Append("- ").Append(attachment.FileName).Append(" (")
                    .Append(FormatSize(attachment.Content.LongLength)).Append(")\n");
        }
        body.Append("\n<sub>Sent from Lunima's feedback panel.</sub>\n");
        body.Append("<!-- ").Append(ReportIdMarker).Append(": ")
            .Append(report.ReportId.ToString("D", CultureInfo.InvariantCulture)).Append(" -->\n");
        return body.ToString();
    }

    private static void AppendDiagnostics(StringBuilder body, FeedbackDiagnostics diagnostics)
    {
        body.Append("\n**Diagnostics**\n");
        body.Append("- Lunima: ").Append(diagnostics.AppVersion).Append('\n');
        body.Append("- OS: ").Append(diagnostics.OperatingSystem).Append('\n');
        foreach (var line in diagnostics.DesignSummary)
            body.Append("- ").Append(line).Append('\n');
        if (diagnostics.LogLines.Count == 0)
            return;
        body.Append("\n**Last log lines**")
            .Append(diagnostics.LogTruncated ? " (older lines or long messages left out)" : "")
            .Append("\n```text\n");
        foreach (var line in diagnostics.LogLines)
            body.Append(line.Replace("```", "'''", StringComparison.Ordinal)).Append('\n');
        body.Append("```\n");
    }
}
