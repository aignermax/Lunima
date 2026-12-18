using CAP.Avalonia.ViewModels.Process.DieProcessBadge;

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

    private void UnwireDieProcessBadge()
    {
        _processContext.Placement.PlacementLock = _ => null;
        _projectProcess.ApplyToDie = null;
        CanvasInteraction.PlacementRefused = null;
        DieProcessBadge.Dispose();
    }
}
