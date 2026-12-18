using System;
using CAP.Avalonia.Services.Localization;

namespace CAP.Avalonia.ViewModels.Panels;

/// <summary>
/// Maps the canvas <see cref="InteractionMode"/> to the short label shown next to the cursor
/// while a tool other than Select is active, so the user always sees which tool a click or a
/// drag will hit and how to leave it.
/// </summary>
public static class ActiveToolLabel
{
    /// <summary>Localization key of the "{tool} · Esc" frame around the tool name.</summary>
    public const string FormatKey = "Canvas.ToolLabel.Format";

    /// <summary>
    /// Localization key of the tool name for <paramref name="mode"/>; null for Select, which shows no
    /// label, and for a tool without a label yet, which then simply shows none.
    /// </summary>
    public static string? KeyForMode(InteractionMode mode) => mode switch
    {
        InteractionMode.PlaceComponent => "Canvas.ToolLabel.Place",
        InteractionMode.PlaceGroupTemplate => "Canvas.ToolLabel.PlaceGroup",
        InteractionMode.Connect => "Canvas.ToolLabel.Connect",
        InteractionMode.Delete => "Canvas.ToolLabel.Delete",
        InteractionMode.Probe => "Canvas.ToolLabel.Probe",
        InteractionMode.PickAnalysisOutput => "Canvas.ToolLabel.PickOutput",
        InteractionMode.Cut => "Canvas.ToolLabel.Cut",
        _ => null,
    };

    /// <summary>The label for <paramref name="mode"/> in the active UI language.</summary>
    public static string Text(InteractionMode mode) => Text(mode, LocalizationService.Instance.Translate);

    /// <summary>The localized label for <paramref name="mode"/>, or an empty string for Select.</summary>
    /// <param name="mode">The active canvas tool.</param>
    /// <param name="translate">Resolves a localization key in the active UI language.</param>
    public static string Text(InteractionMode mode, Func<string, string> translate)
    {
        var key = KeyForMode(mode);
        return key == null ? "" : string.Format(translate(FormatKey), translate(key));
    }
}
