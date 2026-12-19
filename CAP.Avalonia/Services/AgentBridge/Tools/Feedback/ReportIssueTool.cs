using System.Text.Json;
using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.ViewModels.Feedback;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Feedback;

/// <summary>
/// <c>report_issue</c>: files a Lunima bug report, idea or praise as a GitHub issue, using the same
/// payload builder, attachment capture and delivery as the in-app feedback panel. Two explicit
/// steps: <c>prepare</c> returns exactly what would be sent (nothing leaves the machine), then
/// <c>submit</c> sends it once. A report with a screenshot or design copy is never published by
/// the agent: submit opens Lunima's feedback panel on that exact preview and the user decides with
/// Send. Without a configured relay, submit of a text-only report returns a prefilled GitHub link
/// for the user to open instead of creating anything, and never opens a browser itself.
/// </summary>
public sealed class ReportIssueTool : IAgentBridgeTool
{
    private readonly FeedbackReportAssembler _assembler;
    private readonly FeedbackDelivery _delivery;
    private readonly PreparedFeedbackReports _prepared;
    private readonly FeedbackViewModel _panel;

    /// <summary>Creates the tool on the feedback panel's services.</summary>
    public ReportIssueTool(FeedbackReportAssembler assembler, FeedbackDelivery delivery, PreparedFeedbackReports prepared,
        FeedbackViewModel panel)
    {
        (_assembler, _delivery, _prepared, _panel) = (assembler, delivery, prepared, panel);
    }

    /// <inheritdoc/>
    public string Name => "report_issue";

    /// <inheritdoc/>
    public string Description =>
        "Report a Lunima bug, idea or praise as a PUBLIC GitHub issue in aignermax/Lunima. Ask the user first. " +
        "action=prepare builds the report and returns exactly what would be sent plus a report_id; nothing is sent. " +
        "Show it to the user, then action=submit with that report_id sends it once (a repeated submit returns the " +
        "first result, never a duplicate). A report with include_screenshot or include_design is not sent by submit: it " +
        "opens Lunima's feedback panel on that preview and returns status=awaiting_user_confirmation; the user presses Send. " +
        "action=cancel discards it. Attachments only when set: include_diagnostics " +
        "(version, OS, design counts, last 20 log lines), include_screenshot (editor screenshot), include_design " +
        "(copy of the open design; the user's file is not changed). Without a relay, submit returns status=draft " +
        "and a draft_url the USER must open and submit; no issue exists until they do.";

    /// <inheritdoc/>
    public object InputSchema => new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "action" },
        properties = new
        {
            action = new { type = "string", @enum = new[] { "prepare", "submit", "cancel" } },
            category = new { type = "string", @enum = new[] { "bug", "idea", "praise" }, description = "prepare: kind of report (default bug)." },
            text = new { type = "string", description = $"prepare: the report in the user's words, at most {FeedbackLimits.MaxTextCharacters} characters." },
            include_diagnostics = new { type = "boolean", description = "prepare: attach diagnostics (default false)." },
            include_screenshot = new { type = "boolean", description = "prepare: attach an editor screenshot (default false)." },
            include_design = new { type = "boolean", description = "prepare: attach a copy of the open design (default false)." },
            report_id = new { type = "string", description = "submit/cancel: the id returned by prepare." },
        },
    };

    /// <inheritdoc/>
    public async Task<AgentToolResult> ExecuteAsync(JsonElement arguments)
    {
        try
        {
            return ToolArguments.GetString(arguments, "action") switch
            {
                "prepare" => await Prepare(arguments),
                "submit" => await Submit(ReadId(arguments)),
                "cancel" => _prepared.Remove(ReadId(arguments))
                    ? AgentToolResult.Json(new { Status = "cancelled" })
                    : AgentToolResult.Error("Unknown report_id; nothing to cancel."),
                _ => AgentToolResult.Error("action must be prepare, submit or cancel."),
            };
        }
        catch (ArgumentException error)
        {
            return AgentToolResult.Error(error.Message);
        }
    }

    private async Task<AgentToolResult> Prepare(JsonElement arguments)
    {
        var choices = new FeedbackChoices(ReadCategory(arguments), ToolArguments.GetString(arguments, "text") ?? "",
            ToolArguments.GetBool(arguments, "include_diagnostics"), ToolArguments.GetBool(arguments, "include_screenshot"),
            ToolArguments.GetBool(arguments, "include_design"));
        var assembly = await _assembler.AssembleAsync(Guid.NewGuid(), choices, CancellationToken.None);
        var payload = FeedbackPayloadBuilder.Build(assembly.Report);
        _prepared.Add(new PreparedFeedbackReport(payload, choices, assembly.Failures));
        return AgentToolResult.Json(new
        {
            ReportId = payload.ReportId.ToString("D"),
            Delivery = _delivery.UsesRelay ? "relay" : "draft",
            payload.Title,
            payload.Body,
            payload.Labels,
            Attachments = payload.Attachments.Select(a => new { a.FileName, a.MediaType, Bytes = a.Content.Length }),
            Failures = assembly.Failures.ToDictionary(f => f.Key.ToString().ToLowerInvariant(), f => f.Value),
            Note = "Nothing has been sent. Show this to the user and call submit with report_id only after they agree.",
        });
    }

    private async Task<AgentToolResult> Submit(Guid id)
    {
        if (_prepared.Find(id) is not { } report)
            return AgentToolResult.Error("Unknown report_id. Call report_issue with action=prepare first.");
        if (report.Outcome != null)
            return AgentToolResult.Json(new { AlreadySubmitted = true, Result = report.Outcome });
        if (report.Payload.Attachments.Count > 0)
            return AwaitUser(report);
        if (!_delivery.UsesRelay)
            return Complete(id, DraftOutcome(report.Payload));
        var result = await _delivery.Primary.SendAsync(report.Payload, CancellationToken.None);
        if (result.Status != FeedbackSendStatus.Created)
            return AgentToolResult.Error($"Not sent ({result.Failure}): {result.Detail}. The report is kept; " +
                "submit the same report_id again to retry (the relay will not create a duplicate).");
        return Complete(id, new { Status = "created", result.IssueUrl });
    }

    private AgentToolResult AwaitUser(PreparedFeedbackReport report)
    {
        _panel.ShowForConfirmation(report.Choices, report.Payload, report.Failures);
        return AgentToolResult.Json(new
        {
            Status = "awaiting_user_confirmation",
            Attachments = report.Payload.Attachments.Select(a => a.FileName),
            Note = "Nothing was sent. Attachments are published with the issue and cannot be withdrawn, so Lunima's " +
                   "feedback panel now shows this exact report and the user decides with Send.",
        });
    }

    private AgentToolResult Complete(Guid id, object outcome)
    {
        _prepared.Complete(id, outcome);
        return AgentToolResult.Json(outcome);
    }

    private static object DraftOutcome(FeedbackPayload payload)
    {
        var draft = GitHubIssueDraftUrl.Build(payload);
        return new
        {
            Status = "draft",
            DraftUrl = draft.Url,
            draft.BodyShortened,
            ManualAttachments = payload.Attachments.Select(a => a.FileName),
            Note = "No issue was created: no feedback relay is configured. Give the user draft_url to open and submit. " +
                   "A link cannot carry attachments; the user must add them by hand.",
        };
    }

    private static FeedbackCategory ReadCategory(JsonElement arguments) => ToolArguments.GetString(arguments, "category") switch
    {
        null or "bug" => FeedbackCategory.Bug,
        "idea" => FeedbackCategory.Idea,
        "praise" => FeedbackCategory.Praise,
        _ => throw new ArgumentException("category must be bug, idea or praise."),
    };

    private static Guid ReadId(JsonElement arguments) =>
        Guid.TryParse(ToolArguments.GetString(arguments, "report_id"), out var id)
            ? id : throw new ArgumentException("report_id must be the id returned by prepare.");
}
