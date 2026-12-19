using CAP_Core.Feedback;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>An optional part of a report the user can tick.</summary>
public enum FeedbackPart
{
    /// <summary>Version, OS, design counts and last log lines.</summary>
    Diagnostics,
    /// <summary>A screenshot of the editor.</summary>
    Screenshot,
    /// <summary>A copy of the open design.</summary>
    Design,
}

/// <summary>What the user chose in the panel (or an agent in <c>report_issue</c>).</summary>
/// <param name="Category">Bug, idea or praise.</param>
/// <param name="Text">The report text.</param>
/// <param name="Diagnostics">Include diagnostics.</param>
/// <param name="Screenshot">Include a screenshot.</param>
/// <param name="Design">Include a copy of the open design.</param>
public sealed record FeedbackChoices(FeedbackCategory Category, string Text,
    bool Diagnostics = false, bool Screenshot = false, bool Design = false);

/// <summary>The assembled report and the parts that could not be captured.</summary>
/// <param name="Report">The report with every part that succeeded.</param>
/// <param name="Failures">Each ticked part that failed, with the reason (English).</param>
public sealed record FeedbackAssembly(FeedbackReport Report, IReadOnlyDictionary<FeedbackPart, string> Failures);

/// <summary>
/// Gathers exactly the parts the user ticked. An unticked part is never captured, read or exported;
/// a part that fails is left out and reported, and the report text is always kept.
/// </summary>
public sealed class FeedbackReportAssembler
{
    private readonly FeedbackDiagnosticsCollector _diagnostics;
    private readonly FeedbackScreenshotCapture _screenshot;
    private readonly FeedbackDesignSnapshot _design;

    /// <summary>Creates the assembler from the three capture sources.</summary>
    public FeedbackReportAssembler(FeedbackDiagnosticsCollector diagnostics, FeedbackScreenshotCapture screenshot,
        FeedbackDesignSnapshot design)
    {
        (_diagnostics, _screenshot, _design) = (diagnostics, screenshot, design);
    }

    /// <summary>Builds the report <paramref name="reportId"/> from <paramref name="choices"/>.</summary>
    public async Task<FeedbackAssembly> AssembleAsync(Guid reportId, FeedbackChoices choices, CancellationToken cancellationToken)
    {
        var failures = new Dictionary<FeedbackPart, string>();
        FeedbackDiagnostics? diagnostics = null;
        if (choices.Diagnostics)
            diagnostics = Try(FeedbackPart.Diagnostics, failures, _diagnostics.Collect);
        var screenshot = choices.Screenshot
            ? await TryAsync(FeedbackPart.Screenshot, failures, () => _screenshot.CaptureAsync(cancellationToken))
            : null;
        var design = choices.Design
            ? await TryAsync(FeedbackPart.Design, failures, () => _design.CaptureAsync(cancellationToken))
            : null;
        var report = new FeedbackReport(reportId, choices.Category, choices.Text, diagnostics, screenshot, design);
        return new FeedbackAssembly(report, failures);
    }

    private static T? Try<T>(FeedbackPart part, Dictionary<FeedbackPart, string> failures, Func<T> capture) where T : class
    {
        try { return capture(); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            failures[part] = error.Message;
            return null;
        }
    }

    private static async Task<T?> TryAsync<T>(FeedbackPart part, Dictionary<FeedbackPart, string> failures, Func<Task<T>> capture)
        where T : class
    {
        try { return await capture(); }
        catch (OperationCanceledException) { throw; }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            failures[part] = error.Message;
            return null;
        }
    }
}
