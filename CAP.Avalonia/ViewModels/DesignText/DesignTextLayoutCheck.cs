using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.DesignText;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>
/// Checks the parts a text edit placed, moved or rotated against the final layout: inside the
/// chip or die and clear of every other part, by the same rule as dragging. Runs after all steps
/// executed, so parts that trade places are judged where they end up, not where they started.
/// </summary>
internal static class DesignTextLayoutCheck
{
    /// <summary>The parts of <paramref name="changes"/> whose final footprint is not allowed.</summary>
    public static IReadOnlyList<DesignTextDiagnostic> Find(DesignCanvasViewModel canvas, DesignTextChangeSet changes)
    {
        var placed = changes.AddedInstances
            .Concat(changes.ChangedInstances.Where(c => c.Moved || c.Rotated).Select(c => c.Desired));
        var problems = new List<DesignTextDiagnostic>();
        foreach (var instance in placed)
        {
            var vm = canvas.Components.FirstOrDefault(c => c.Component is not ComponentGroup
                && c.Component.Identifier == instance.Name);
            if (vm != null && !canvas.CanPlaceComponent(vm.X, vm.Y, vm.Width, vm.Height, vm))
                problems.Add(DesignTextDiagnostic.Error(instance.PlacementLine, DesignTextMessages.NoRoom, instance.Name));
        }
        return problems;
    }
}
