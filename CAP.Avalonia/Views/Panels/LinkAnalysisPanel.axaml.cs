using Avalonia.Controls;

namespace CAP.Avalonia.Views.Panels;

/// <summary>
/// Link tab of the analysis dock: operating point and energy assumptions, the link verdict,
/// a per-receiver budget table with loss breakdown, the energy per bit and the required
/// launch power. Bound to <c>BottomPanel.Analysis.Link</c>.
/// </summary>
public partial class LinkAnalysisPanel : UserControl
{
    /// <summary>Initializes the panel.</summary>
    public LinkAnalysisPanel()
    {
        InitializeComponent();
    }
}
