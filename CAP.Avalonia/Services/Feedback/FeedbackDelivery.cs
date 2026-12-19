using CAP_Core.Feedback;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>
/// The two ways a report can leave the app: the relay (creates the issue) when one is configured,
/// and the GitHub draft link, which is always available as the fallback.
/// </summary>
public sealed class FeedbackDelivery
{
    private readonly IFeedbackTransport? _relay;

    /// <summary>Creates the delivery with an optional relay.</summary>
    /// <param name="draft">The browser-draft transport (always available).</param>
    /// <param name="relay">The relay transport, or null when no relay is configured.</param>
    public FeedbackDelivery(IFeedbackTransport draft, IFeedbackTransport? relay = null)
    {
        Draft = draft;
        _relay = relay;
    }

    /// <summary>True when reports are filed by the relay rather than as a browser draft.</summary>
    public bool UsesRelay => _relay != null;

    /// <summary>The transport Send uses.</summary>
    public IFeedbackTransport Primary => _relay ?? Draft;

    /// <summary>The browser-draft transport, offered when the relay fails.</summary>
    public IFeedbackTransport Draft { get; }

    /// <summary>True when the draft hands files over as browser downloads (web app) instead of a folder.</summary>
    public bool DraftOffersDownloads => Draft is GitHubFeedbackTransport { OffersDownloads: true };
}
