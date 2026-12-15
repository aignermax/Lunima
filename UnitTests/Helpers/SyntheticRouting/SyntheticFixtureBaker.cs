using CAP.Avalonia.ViewModels.Canvas.CrossingInsertion;
using CAP_Core.Routing.CrossingInsertion;
using UnitTests.Integration;

namespace UnitTests.Helpers.SyntheticRouting;

/// <summary>
/// Routes a synthetic fixture the way the app does — a routing pass, then the crossing pass
/// that connects blocked wires through chains of waveguide crossings — and saves it through
/// the real save path, so tests load it like any design file.
/// </summary>
internal static class SyntheticFixtureBaker
{
    /// <summary>Routing passes after which a fixture that still changes its routes counts as unsettled.</summary>
    private const int MaxSettlePasses = 4;

    /// <summary>
    /// Builds (and routes) the design on a fresh chip, lets the post-routing passes settle and
    /// saves it to <paramref name="path"/>: a shipped design reloads with routes the next pass keeps.
    /// </summary>
    public static async Task BakeAsync(string path, double chipWidth, double chipHeight, Func<SyntheticCanvas, Task> build)
    {
        var c = new SyntheticCanvas(chipWidth, chipHeight);
        await build(c);
        await SettleAsync(c);
        await MziFringeAnalysis.SaveToFileAsync(ExampleCanvasLoader.CreateFileOperations(c.Canvas), path);
    }

    /// <summary>Repeats routing passes until one leaves every route as it was.</summary>
    private static async Task SettleAsync(SyntheticCanvas c)
    {
        for (int pass = 0; pass < MaxSettlePasses; pass++)
        {
            var before = c.Canvas.ConnectionManager.Connections.ToDictionary(w => w, w => w.RoutedPath);
            await c.Canvas.RecalculateRoutesAsync();
            if (c.Canvas.ConnectionManager.Connections.All(w => before.TryGetValue(w, out var path) && ReferenceEquals(path, w.RoutedPath)))
                return;
        }
        throw new InvalidOperationException($"The synthetic fixture did not settle within {MaxSettlePasses} routing passes.");
    }

    /// <summary>A routing pass followed by the crossing pass; returns how many wires the crossings connected.</summary>
    public static async Task<int> RouteWithCrossingsAsync(SyntheticCanvas c)
    {
        await c.Canvas.RecalculateRoutesAsync();
        return ConnectBlockedThroughCrossings(c);
    }

    /// <summary>Runs the production crossing pass on the canvas; placed crossings join the canvas.</summary>
    public static int ConnectBlockedThroughCrossings(SyntheticCanvas c)
    {
        var preferred = CrossingComponentInstance.PreferredPdksOf(c.Canvas.Components.Select(vm => vm.Component), c.Templates);
        var binder = new CrossingInsertionCanvasBinder(c.Canvas,
            () => CrossingComponentInstance.CreateFromTemplates(c.Templates, preferred), action => action());
        // Offline there is time for the searches the interactive pass cannot afford (as in the example bakes).
        binder.Service.MaxChainPassNodesExpanded = CrossingInsertionService.UnlimitedChainPassNodesExpanded;
        binder.Service.FallbackChainSearches = new[] { (40_000_000, 1.0), (8_000_000, 2.5) };
        return binder.Service.ConnectBlockedWiresThroughCrossings(c.Canvas.ConnectionManager, c.Canvas.Router);
    }
}
