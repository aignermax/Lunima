using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Canvas.DieSurface;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;

namespace CAP.Avalonia.ViewModels.Process.DieProcessBadge;

/// <summary>
/// Answers which die still waits for its fabrication process while a new design's process
/// choice is pending: the chip of a single-die design, or "Die 1" of an assembly the chip
/// became before a process was chosen. Only that die is closed for placement; every other die
/// stays open. Holds no event subscriptions, so the placement context may keep it alive.
/// </summary>
public sealed class AwaitingProcessDies
{
    private readonly DesignCanvasViewModel _canvas;
    private readonly DieProcessPromptViewModel _prompt;

    /// <summary>Creates the resolver over the canvas and the pending process choice.</summary>
    public AwaitingProcessDies(DesignCanvasViewModel canvas, DieProcessPromptViewModel prompt)
    {
        _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
        _prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
    }

    /// <summary>True when <paramref name="die"/> is the die whose process choice is pending.</summary>
    public bool IsAwaiting(ComponentGroup? die) => _prompt.IsOpen && IsFirstDieWithoutProcess(die);

    /// <summary>
    /// Why placement onto <paramref name="targetDie"/> is refused, or null when it is open.
    /// A null target means the current canvas scope: the die being edited, else the chip of a
    /// single-die design; at the root of an assembly only an explicit die can be locked.
    /// </summary>
    public string? LockReason(ComponentGroup? targetDie)
    {
        if (!_prompt.IsOpen)
            return null;
        var die = targetDie ?? _canvas.Dies.ActiveDie;
        if (die != null)
            return IsAwaiting(die) ? _prompt.PlacementBlockReason : null;
        return _canvas.Dies.IsAssemblyRoot ? null : _prompt.PlacementBlockReason;
    }

    /// <summary>
    /// The outline (µm) the badge sits on: the awaiting die at the assembly root, the chip of a
    /// single-die design, or the current scope while editing inside the awaiting die. Null when
    /// no die waits for its process.
    /// </summary>
    public DieOutline? BadgeOutline()
    {
        if (!_prompt.IsOpen)
            return null;
        if (_canvas.IsInGroupEditMode)
            return LockReason(null) != null ? _canvas.Dies.CurrentBounds() : null;
        if (_canvas.Dies.IsAssemblyRoot)
            return AssemblyDieWithoutProcess() is { } die ? DieAssembly.OutlineOf(die) : null;
        return _canvas.ChipDie.Outline;
    }

    /// <summary>
    /// The real die of an assembly that the chip became while its process was still open
    /// ("Die 1" without a process), or null. Does not depend on the choice being pending, so a
    /// confirmed choice can still find the die it belongs to.
    /// </summary>
    public ComponentGroup? AssemblyDieWithoutProcess() =>
        _canvas.Dies.IsAssemblyRoot ? _canvas.Dies.RootDies.FirstOrDefault(IsFirstDieWithoutProcess) : null;

    /// <summary>
    /// True when a pending choice no longer has a die to belong to at the assembly root, e.g.
    /// "Die 1" got its process in Properties or was deleted.
    /// </summary>
    public bool IsPendingWithoutDie =>
        _prompt.IsOpen && _canvas.Dies.IsAssemblyRoot && AssemblyDieWithoutProcess() == null;

    private static bool IsFirstDieWithoutProcess(ComponentGroup? die) =>
        die is { IsDie: true, ProcessBinding: null }
        && string.Equals(die.GroupName, ChipDieService.Name, StringComparison.Ordinal);
}
