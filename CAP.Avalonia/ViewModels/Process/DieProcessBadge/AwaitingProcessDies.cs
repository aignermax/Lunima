using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.Components.Dies;

namespace CAP.Avalonia.ViewModels.Process.DieProcessBadge;

/// <summary>
/// Answers which die still waits for its fabrication process while a new design's process
/// choice is pending: the chip of a single-die design, or — tracked by reference, so renaming
/// it changes nothing — the real die the chip became (a second die was added or Die 1 was
/// edited). Only that die is closed for placement; every other die stays open. Holds no event
/// subscriptions, so the placement context may keep it alive.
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

    /// <summary>
    /// The real die the waiting chip became, or null while the chip itself waits. Set by
    /// <see cref="DieProcessBadgeViewModel"/> when the chip turns into a die and back.
    /// </summary>
    public ComponentGroup? WaitingDie { get; internal set; }

    /// <summary>True when <paramref name="die"/> is the die whose process choice is pending.</summary>
    public bool IsAwaiting(ComponentGroup? die) =>
        _prompt.IsOpen && die is { IsDie: true, ProcessBinding: null }
        && (WaitingDie == null ? _canvas.ChipDie.IsProxy(die) : ReferenceEquals(die, WaitingDie));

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
        return WaitingDie == null && !_canvas.Dies.IsAssemblyRoot ? _prompt.PlacementBlockReason : null;
    }

    /// <summary>
    /// The outline (µm) the badge sits on: the waiting die at the assembly root, the chip of a
    /// single-die design, or the current scope while editing inside the waiting die. Null when
    /// no shown die waits for its process.
    /// </summary>
    public DieOutline? BadgeOutline()
    {
        if (!_prompt.IsOpen)
            return null;
        if (_canvas.IsInGroupEditMode)
            return LockReason(null) != null ? _canvas.Dies.CurrentBounds() : null;
        if (WaitingDie != null)
            return IsAwaiting(WaitingDie) && _canvas.Dies.RootDies.Contains(WaitingDie)
                ? DieAssembly.OutlineOf(WaitingDie) : null;
        return _canvas.ChipDie.IsShown ? _canvas.ChipDie.Outline : null;
    }

    /// <summary>True when <paramref name="die"/> is one of the design's dies, in any edit scope.</summary>
    public bool IsInDesign(ComponentGroup die) =>
        _canvas.Groups.RootComponents.Any(c => ReferenceEquals(c.Component, die));

    /// <summary>
    /// True when a pending choice no longer has a die to belong to: the tracked die got its
    /// process elsewhere or was removed, or the design is an assembly without a tracked die.
    /// </summary>
    public bool IsPendingWithoutDie =>
        _prompt.IsOpen && (WaitingDie is { } die
            ? die.ProcessBinding != null || !IsInDesign(die)
            : DieAssembly.IsAssembly(_canvas.Groups.RootComponents.Select(c => c.Component)));
}
