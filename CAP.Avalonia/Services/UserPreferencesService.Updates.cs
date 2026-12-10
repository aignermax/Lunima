namespace CAP.Avalonia.Services;

public partial class UserPreferencesService
{
    /// <inheritdoc/>
    public bool GetReceivePrereleaseUpdates() => _preferences.ReceivePrereleaseUpdates;

    /// <inheritdoc/>
    public void SetReceivePrereleaseUpdates(bool enabled)
    {
        if (_preferences.ReceivePrereleaseUpdates == enabled) return;
        _preferences.ReceivePrereleaseUpdates = enabled;
        Save();
    }
}
