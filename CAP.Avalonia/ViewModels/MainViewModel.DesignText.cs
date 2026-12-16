using System.Collections.Specialized;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.GdsFactoryExport;
using CAP.Avalonia.ViewModels.DesignText;
using CAP_Core.Analysis;
using CAP_Core.Components.Core;
using CAP_Core.Preferences;

namespace CAP.Avalonia.ViewModels;

/// <summary>The live code pane beside the canvas (design text, gdsfactory, Nazca).</summary>
public partial class MainViewModel
{
    /// <summary>Longest wait for routing to settle before the post-apply design checks run anyway.</summary>
    private static readonly TimeSpan DesignTextRoutingWait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DesignTextRoutingPoll = TimeSpan.FromMilliseconds(100);

    /// <summary>The code pane beside the canvas.</summary>
    public DesignTextPaneViewModel DesignText { get; private set; } = null!;

    private void InitializeDesignText(SimpleNazcaExporter nazcaExporter, IDesignTextPanePreferences? preferences)
    {
        var applier = new DesignTextApplier(Canvas, CommandManager,
            () => LeftPanel.AllTemplates.ToList(), () => CanvasInteraction.PlacementContext);
        var gdsFactory = new GdsFactoryExporter();
        var generators = new DesignTextGenerators(
            PrepareGdsFactory: () =>
            {
                var metal = _processContext.MetalSpec();
                return () => gdsFactory.Export(Canvas, new GdsFactoryExportOptions(GdsFactoryComponentMode.UbcPdkCells), metal);
            },
            PrepareNazca: () =>
            {
                var metal = _processContext.MetalSpec();
                var library = LeftPanel.AllTemplates.ToList();
                return () => nazcaExporter.Export(Canvas, metalSpec: metal, library: library);
            },
            CheckDesignAsync: CheckDesignAfterTextApplyAsync);
        DesignText = new DesignTextPaneViewModel(applier, generators, preferences);

        CommandManager.StateChanged += OnDesignTextHistoryChanged;
        CommandManager.HistoryCleared += DesignText.NotifyDesignChanged;
        Canvas.Components.CollectionChanged += OnDesignTextCollectionChanged;
        Canvas.Connections.CollectionChanged += OnDesignTextCollectionChanged;
        Canvas.Routing.StateChanged += DesignText.NotifyDesignChanged;
    }

    private void UnwireDesignText()
    {
        CommandManager.StateChanged -= OnDesignTextHistoryChanged;
        CommandManager.HistoryCleared -= DesignText.NotifyDesignChanged;
        Canvas.Components.CollectionChanged -= OnDesignTextCollectionChanged;
        Canvas.Connections.CollectionChanged -= OnDesignTextCollectionChanged;
        Canvas.Routing.StateChanged -= DesignText.NotifyDesignChanged;
        DesignText.Dispose();
    }

    private void OnDesignTextHistoryChanged(object? sender, EventArgs e) => DesignText.NotifyDesignChanged();

    private void OnDesignTextCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => DesignText.NotifyDesignChanged();

    /// <summary>
    /// DRC-lite over the visible design once routing settled after an applied text edit:
    /// geometry, overlaps, bounds and process findings (open pins are left to the Checks tab).
    /// </summary>
    private async Task<IReadOnlyList<string>> CheckDesignAfterTextApplyAsync()
    {
        var waited = TimeSpan.Zero;
        while (Canvas.Routing.IsRouting && waited < DesignTextRoutingWait)
        {
            await Task.Delay(DesignTextRoutingPoll);
            waited += DesignTextRoutingPoll;
        }
        var components = Canvas.Components.Select(c => c.Component).ToList();
        var issues = new DesignValidator().Validate(
            Canvas.ConnectionManager.Connections,
            components.OfType<ComponentGroup>(),
            components.Where(c => c is not ComponentGroup));
        return issues
            .Where(issue => issue.Type != DesignIssueType.UnconnectedPin)
            .Select(DesignIssueFormatter.Format)
            .Distinct()
            .ToList();
    }
}
