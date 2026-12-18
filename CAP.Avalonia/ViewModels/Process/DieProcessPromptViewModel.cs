using System;
using System.Collections.Generic;
using CAP.Avalonia.Services.Localization;
using CAP_Core.Components.Process;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process;

/// <summary>
/// The pending fabrication-process choice of a new design's die. While it is open the die has no
/// process yet: it shows a "Choose process" badge on the canvas, the choice opens anchored to the
/// die, and placement onto that die stays closed. Choosing a process (or Playground) closes it.
/// </summary>
public partial class DieProcessPromptViewModel : ObservableObject
{
    private Action<ActiveProcessSelection>? _onChosen;

    /// <summary>The embedded picker; null while no choice is pending.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen))]
    private ProcessSelectionViewModel? _picker;

    /// <summary>True while the die still waits for its fabrication process.</summary>
    public bool IsOpen => Picker != null;

    /// <summary>Hint (at the die and in the status bar) explaining why placement is closed, or null when it is open.</summary>
    public string? PlacementBlockReason =>
        IsOpen ? LocalizationService.Instance.Translate("ProcessPrompt.PlacementBlocked") : null;

    /// <summary>
    /// Opens the choice over the given catalog, preselecting the process that contains
    /// <paramref name="preselectedPdkName"/> when given.
    /// </summary>
    /// <param name="catalog">Processes derived from the loaded PDKs.</param>
    /// <param name="preselectedPdkName">PDK whose process is preselected, or null.</param>
    /// <param name="onChosen">Applies the chosen process to the design.</param>
    public void Open(IReadOnlyList<ProcessGroup> catalog, string? preselectedPdkName,
        Action<ActiveProcessSelection> onChosen)
    {
        Detach();
        _onChosen = onChosen;
        var picker = new ProcessSelectionViewModel(catalog, preselectedPdkName);
        picker.Confirmed += OnConfirmed;
        Picker = picker;
    }

    /// <summary>Closes the choice without applying anything, e.g. when another design is opened.</summary>
    public void Close()
    {
        Detach();
        _onChosen = null;
        Picker = null;
    }

    private void OnConfirmed(ActiveProcessSelection selection)
    {
        var apply = _onChosen;
        Close();
        apply?.Invoke(selection);
    }

    private void Detach()
    {
        if (Picker != null)
            Picker.Confirmed -= OnConfirmed;
    }
}
