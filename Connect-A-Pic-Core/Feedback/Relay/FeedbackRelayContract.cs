using System.Text.Json;
using System.Text.Json.Serialization;

namespace CAP_Core.Feedback.Relay;

/// <summary>
/// The JSON contract between Lunima and the feedback relay (<c>tools/feedback-relay</c>). The relay
/// chooses the labels itself from <see cref="Category"/>, so a client can never add <c>agent-task</c>.
/// </summary>
/// <param name="Schema">Contract version; currently <see cref="FeedbackRelayContract.SchemaVersion"/>.</param>
/// <param name="ReportId">Idempotency key: a retried report returns the first issue instead of a duplicate.</param>
/// <param name="Category"><c>bug</c>, <c>idea</c> or <c>praise</c>.</param>
/// <param name="Title">Issue title as previewed.</param>
/// <param name="Body">Issue body as previewed.</param>
/// <param name="Client">Sending app and version, for the relay's log.</param>
/// <param name="Attachments">Files the user chose to attach.</param>
public sealed record FeedbackRelayRequest(int Schema, string ReportId, string Category, string Title, string Body,
    string Client, IReadOnlyList<FeedbackRelayAttachment> Attachments);

/// <summary>One attachment in a relay request.</summary>
/// <param name="FileName">File name, letters, digits, dot, dash and underscore only.</param>
/// <param name="MediaType">MIME type.</param>
/// <param name="ContentBase64">The bytes, base64-encoded.</param>
public sealed record FeedbackRelayAttachment(string FileName, string MediaType, string ContentBase64);

/// <summary>The relay's answer: the created (or previously created) issue, or an error.</summary>
/// <param name="IssueUrl">Link to the issue on success.</param>
/// <param name="IssueNumber">Issue number on success.</param>
/// <param name="Duplicate">True when the report id was already filed and the first issue is returned.</param>
/// <param name="Error">Machine-readable error code on failure.</param>
/// <param name="Message">Human-readable error detail (English) on failure.</param>
public sealed record FeedbackRelayResponse(string? IssueUrl, int? IssueNumber, bool Duplicate, string? Error, string? Message);

/// <summary>Serialization settings and mapping shared by the client and the contract tests.</summary>
public static class FeedbackRelayContract
{
    /// <summary>Current contract version.</summary>
    public const int SchemaVersion = 1;

    /// <summary>snake_case JSON, as the relay expects.</summary>
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The request for <paramref name="payload"/>, sent by <paramref name="client"/>.</summary>
    public static FeedbackRelayRequest ToRequest(FeedbackPayload payload, string client) => new(SchemaVersion,
        payload.ReportId.ToString("D"), payload.Category.ToString().ToLowerInvariant(), payload.Title, payload.Body, client,
        payload.Attachments.Select(a => new FeedbackRelayAttachment(a.FileName, a.MediaType, Convert.ToBase64String(a.Content)))
            .ToArray());
}
