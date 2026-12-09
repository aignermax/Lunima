using System.Text.Json;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Commands.Dies;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Analysis.Hierarchy;
using CAP_Core.Components.Connections.Ownership;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Author;

/// <summary>Places and attaches a part as one reversible edit in the target pin's die.</summary>
internal static class AttachedComponentPlacement
{
    private const double PositionToleranceMicrometers = 0.001;

    /// <summary>Validates ownership and commits placement, naming and the requested wire atomically.</summary>
    public static async Task<AgentToolResult> PlaceAsync(AgentDesignSession session, ComponentTemplate template,
        AttachedPose pose, PhysicalPin target, string ownPin, JsonElement arguments, AgentToolContext? context)
    {
        target = DesignHierarchy.ResolveToLeafPin(target);
        var die = ConnectionOwnership.DieOf(target);
        var (allowed, reason) = die == null ? session.Placement.CheckPlacement(template.PdkSource)
            : session.Placement.CheckPlacementOnDie(template.PdkSource, die);
        if (!allowed) return AgentToolResult.Error(reason!);

        var exact = PlaceComponentCommand.CreateExact(session.Canvas, template, pose.X, pose.Y, pose.QuarterTurns);
        var component = exact.PlacedComponent!;
        IUndoableCommand? placement = die == null ? exact
            : PlaceComponentInDieCommand.TryCreateExact(session.Canvas, die, component, template.Name);
        if (die == null)
        {
            var free = session.Canvas.FindValidPlacement(pose.X, pose.Y, component.WidthMicrometers,
                component.HeightMicrometers, new ComponentViewModel(component));
            if (free == null || Math.Abs(free.Value.x - pose.X) > PositionToleranceMicrometers
                || Math.Abs(free.Value.y - pose.Y) > PositionToleranceMicrometers)
                placement = null;
        }
        if (placement == null)
            return AgentToolResult.Error("The exact attachment position is occupied or off the target die.");

        var steps = new List<IUndoableCommand> { placement };
        var name = ToolArguments.GetString(arguments, "name");
        if (!string.IsNullOrWhiteSpace(name)) steps.Add(new RenameComponentCommand(component, name));
        var wire = ToolArguments.GetBool(arguments, "connect", fallback: true)
            ? new CreateConnectionCommand(session.Canvas, target, ComponentPins.Find(component, ownPin)!.Pin) : null;
        if (wire != null) steps.Add(wire);
        var transaction = new AttachmentCommand(steps, wire);
        await using var edit = new AgentDocumentOperation(session.Canvas, context);
        try { edit.Commit(() => session.Commands.ExecuteCommand(transaction)); }
        catch (AttachmentRefusedException) { return AgentToolResult.Error("The requested attachment could not be created; placement was rolled back."); }
        bool? routed = null;
        if (wire != null)
        {
            await wire.HomingCompletion;
            routed = await edit.RouteAsync();
        }
        edit.Commit(session.Canvas.InvalidateSimulation);
        return AgentToolResult.Json(new
        {
            Placed = ComponentDescriber.Describe(session, die == null ? exact.CreatedViewModel!
                : session.Canvas.Surface.ViewModelFor(component)),
            RoutingComplete = routed, Nudged = false,
        });
    }

    private sealed class AttachmentRefusedException : Exception;

    private sealed class AttachmentCommand(IReadOnlyList<IUndoableCommand> steps, CreateConnectionCommand? wire) : IUndoableCommand
    {
        private readonly CompositeCommand _composite = new("Place attached component", steps);
        public string Description => _composite.Description;
        public void Execute()
        {
            var executed = 0;
            try
            {
                foreach (var step in steps) { step.Execute(); executed++; }
                if (wire != null && !wire.WasCreated) throw new AttachmentRefusedException();
            }
            catch
            {
                for (var i = executed - 1; i >= 0; i--) steps[i].Undo();
                throw;
            }
        }
        public void Undo() => _composite.Undo();
    }
}
