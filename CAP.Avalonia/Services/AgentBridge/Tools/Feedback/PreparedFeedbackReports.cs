using CAP_Core.Feedback;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Feedback;

/// <summary>A report an agent prepared, and its outcome once submitted.</summary>
/// <param name="Payload">The exact payload shown to the agent at prepare.</param>
/// <param name="Outcome">The result of the first successful submit; null until then.</param>
public sealed record PreparedFeedbackReport(FeedbackPayload Payload, object? Outcome = null);

/// <summary>
/// Reports prepared through <c>report_issue</c> and not yet discarded. A report is sent at most once:
/// a second submit returns the first outcome instead of filing a duplicate.
/// </summary>
public sealed class PreparedFeedbackReports
{
    /// <summary>Prepared reports kept at once; the oldest is dropped beyond this.</summary>
    public const int Capacity = 10;

    private readonly List<KeyValuePair<Guid, PreparedFeedbackReport>> _reports = new();

    /// <summary>Stores a freshly prepared payload.</summary>
    public void Add(FeedbackPayload payload)
    {
        _reports.RemoveAll(entry => entry.Key == payload.ReportId);
        _reports.Add(new(payload.ReportId, new PreparedFeedbackReport(payload)));
        if (_reports.Count > Capacity)
            _reports.RemoveAt(0);
    }

    /// <summary>The prepared report <paramref name="id"/>, or null.</summary>
    public PreparedFeedbackReport? Find(Guid id) => _reports.FirstOrDefault(entry => entry.Key == id).Value;

    /// <summary>Records the outcome of the first successful submit.</summary>
    public void Complete(Guid id, object outcome)
    {
        var index = _reports.FindIndex(entry => entry.Key == id);
        if (index >= 0)
            _reports[index] = new(id, _reports[index].Value with { Outcome = outcome });
    }

    /// <summary>Discards the report <paramref name="id"/>; true when it existed.</summary>
    public bool Remove(Guid id) => _reports.RemoveAll(entry => entry.Key == id) > 0;
}
