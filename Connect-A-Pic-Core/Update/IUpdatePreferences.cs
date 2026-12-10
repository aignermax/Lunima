namespace CAP_Core.Update;

/// <summary>Only the persisted choices needed by the update workflow.</summary>
public interface IUpdatePreferences
{
    SemanticVersion? GetSkippedUpdateVersion();
    void SetSkippedUpdateVersion(SemanticVersion version);
    bool ShouldCheckToday();
    void SkipToday();

    /// <summary>Whether the updater also offers preview builds from <c>dev</c> (off by default).</summary>
    bool GetReceivePrereleaseUpdates();

    /// <summary>Persists the pre-release channel choice.</summary>
    void SetReceivePrereleaseUpdates(bool enabled);
}
