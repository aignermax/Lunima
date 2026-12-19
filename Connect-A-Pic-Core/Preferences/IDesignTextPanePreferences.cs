namespace CAP_Core.Preferences;

/// <summary>Persisted state of the code pane beside the canvas: open or closed, and its width.</summary>
public interface IDesignTextPanePreferences
{
    /// <summary>True when the pane was open when the user last closed the app.</summary>
    bool GetDesignTextPaneOpen();

    /// <summary>Stores whether the pane is open.</summary>
    void SetDesignTextPaneOpen(bool isOpen);

    /// <summary>Last pane width in pixels.</summary>
    double GetDesignTextPaneWidth();

    /// <summary>Stores the pane width in pixels.</summary>
    void SetDesignTextPaneWidth(double width);
}
