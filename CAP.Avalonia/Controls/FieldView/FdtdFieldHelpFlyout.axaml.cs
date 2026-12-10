using Avalonia.Controls;

namespace CAP.Avalonia.Controls.FieldView;

/// <summary>
/// Plain-language explainer of the FDTD field view: what the |E|² heat map and the time
/// animation show and how to read light outside the outline. The looping
/// <see cref="HelpAnimations.FieldViewHelpAnimation"/> shows both views side by side.
/// </summary>
public partial class FdtdFieldHelpFlyout : UserControl
{
    /// <summary>Initializes the flyout content.</summary>
    public FdtdFieldHelpFlyout()
    {
        InitializeComponent();
    }
}
