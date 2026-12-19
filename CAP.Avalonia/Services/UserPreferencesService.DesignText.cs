namespace CAP.Avalonia.Services;

public partial class UserPreferencesService
{
    /// <summary>Smallest pane width that is stored; narrower values fall back to the default.</summary>
    private const double MinDesignTextPaneWidth = 240;

    /// <inheritdoc/>
    public bool GetDesignTextPaneOpen() => _preferences.DesignTextPaneOpen;

    /// <inheritdoc/>
    public void SetDesignTextPaneOpen(bool isOpen)
    {
        if (_preferences.DesignTextPaneOpen == isOpen)
            return;
        _preferences.DesignTextPaneOpen = isOpen;
        Save();
    }

    /// <inheritdoc/>
    public double GetDesignTextPaneWidth() =>
        _preferences.DesignTextPaneWidth >= MinDesignTextPaneWidth ? _preferences.DesignTextPaneWidth : new UserPreferences().DesignTextPaneWidth;

    /// <inheritdoc/>
    public void SetDesignTextPaneWidth(double width)
    {
        _preferences.DesignTextPaneWidth = Math.Max(MinDesignTextPaneWidth, width);
        Save();
    }
}
