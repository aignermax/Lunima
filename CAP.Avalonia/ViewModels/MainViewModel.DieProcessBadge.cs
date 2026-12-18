using CAP.Avalonia.ViewModels.Process.DieProcessBadge;
using CAP.Avalonia.ViewModels.Canvas;

namespace CAP.Avalonia.ViewModels;

/// <summary>
/// Die-process badge half of <see cref="MainViewModel"/>: a die without a fabrication process
/// closes placement onto itself only, and the refusal hint, the choice and its withdrawal are
/// routed between the badge, the placement actions and the project-process coordinator.
/// </summary>
public partial class MainViewModel
{
    private void InitializeDieProcessBadge()
    {
        var badge = new DieProcessBadgeViewModel(Canvas, CommandManager, _projectProcess.Prompt);
        DieProcessBadge = badge;
        // Capture the resolver, not this view model: the placement context outlives the shell in shared services.
        var awaiting = badge.Dies;
        _processContext.Placement.PlacementLock = awaiting.LockReason;
        _projectProcess.ApplyToDie = badge.ApplyToAwaitingDie;
        badge.PendingWithoutDie = _projectProcess.CancelPendingChoice;
        badge.ResumeRequested = _projectProcess.TryResumeChoice;
        CanvasInteraction.PlacementRefused = badge.ShowRefusalHint;
    }

    /// <summary>
    /// A part dragged from its die and released over a die that waits for its process is
    /// refused like a placement there: the hint shows at that die and in the status bar.
    /// </summary>
    /// <param name="dragged">The dragged part.</param>
    /// <param name="x">Where the part was released (top-left, µm).</param>
    /// <param name="y">Where the part was released (top-left, µm).</param>
    public void ExplainRefusedDrop(ComponentViewModel dragged, double x, double y)
    {
        if (Canvas.Surface.DieOf(dragged) is not { } ownDie)
            return;
        var (footX, footY, width, height) = CAP_Core.Components.Dies.DiePlacement.FootprintOf(dragged.Component);
        var target = CAP_Core.Components.Dies.DieAssembly.DieAt(Canvas.Components.Select(c => c.Component),
            footX + x - dragged.X + width / 2, footY + y - dragged.Y + height / 2);
        if (target == null || ReferenceEquals(target, ownDie) || DieProcessBadge.Dies.LockReason(target) is not { } reason)
            return;
        UpdateStatusText(reason);
        DieProcessBadge.ShowRefusalHint(reason);
    }

    private void UnwireDieProcessBadge()
    {
        _processContext.Placement.PlacementLock = _ => null;
        _projectProcess.ApplyToDie = null;
        CanvasInteraction.PlacementRefused = null;
        DieProcessBadge.Dispose();
    }
}
