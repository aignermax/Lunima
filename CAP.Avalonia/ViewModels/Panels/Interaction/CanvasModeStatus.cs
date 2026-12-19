using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Creation;

namespace CAP.Avalonia.ViewModels.Panels.Interaction;

/// <summary>
/// The status-bar prompt of a canvas tool ("Connect mode: Move near a pin…"). Shown when the
/// tool is chosen and again when Escape aborts a gesture of that tool, so no stale
/// "connection in progress" message outlives the gesture.
/// </summary>
internal static class CanvasModeStatus
{
    /// <summary>The prompt for <paramref name="mode"/>, naming an armed template when there is one.</summary>
    public static string For(InteractionMode mode, ComponentTemplate? template, GroupTemplate? groupTemplate) => mode switch
    {
        InteractionMode.Select => "Select mode: Click to select, drag to move",
        InteractionMode.PlaceComponent when template != null => $"Place mode: Click to place {template.Name}",
        InteractionMode.PlaceComponent => "Place mode: Select a component from the library",
        InteractionMode.PlaceGroupTemplate when groupTemplate != null => $"Place mode: Click to place group {groupTemplate.Name}",
        InteractionMode.PlaceGroupTemplate => "Place mode: Select a group from Saved Groups",
        InteractionMode.Connect => "Connect mode: Move near a pin to start connection",
        InteractionMode.Delete => "Delete mode: Click on component or connection to delete",
        InteractionMode.Probe => "Probe mode: Click a waveguide or coupler to inspect its mode slice",
        InteractionMode.PickAnalysisOutput => LocalizationService.Instance.Translate("Analysis.Output.PickPrompt"),
        InteractionMode.Cut => LocalizationService.Instance.Translate("Status.CutModePrompt"),
        _ => "Ready",
    };
}
