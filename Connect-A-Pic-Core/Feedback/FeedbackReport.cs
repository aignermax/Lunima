namespace CAP_Core.Feedback;

/// <summary>Builds a draft using only text and explicitly allowed environment fields.</summary>
public static class FeedbackReport
{
    /// <summary>Creates editable fields, without reading any document or diagnostic data.</summary>
    public static FeedbackDraft Create(string category, string text, string? version, string? operatingSystem)
    {
        var body = text;
        if (version != null) body += $"\n\nLunima: {version}";
        if (operatingSystem != null) body += $"\nOS: {operatingSystem}";
        return new FeedbackDraft($"Lunima — {category}", body);
    }
}
