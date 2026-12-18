using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Commands;

/// <summary>
/// Sets the minimum bend radius of the connection between two pins and re-routes. The
/// connection is looked up by its pins when the command runs, so the command also works for a
/// connection that an earlier step of the same composite creates.
/// </summary>
public sealed class SetConnectionBendRadiusCommand : IUndoableCommand
{
    private readonly DesignCanvasViewModel _canvas;
    private readonly PhysicalPin _startPin;
    private readonly PhysicalPin _endPin;
    private readonly double _radius;
    private double? _previousRadius;
    private Dictionary<int, double> _previousBendOverrides = new();
    private Dictionary<int, double> _previousShifts = new();

    /// <summary>Creates the command.</summary>
    /// <param name="canvas">The canvas owning the connection.</param>
    /// <param name="startPin">One end of the connection.</param>
    /// <param name="endPin">The other end.</param>
    /// <param name="radiusMicrometers">New minimum bend radius in µm.</param>
    public SetConnectionBendRadiusCommand(DesignCanvasViewModel canvas, PhysicalPin startPin, PhysicalPin endPin, double radiusMicrometers)
    {
        _canvas = canvas;
        _startPin = startPin;
        _endPin = endPin;
        _radius = radiusMicrometers;
    }

    /// <inheritdoc/>
    public string Description => $"Set bend radius {_startPin.Name} → {_endPin.Name}";

    /// <inheritdoc/>
    public void Execute()
    {
        if (Find() is not { } connection || connection.IsLocked)
            return;
        _previousRadius = connection.BendRadiusMicrometers;
        _previousBendOverrides = new Dictionary<int, double>(connection.BendRadiusOverrides);
        _previousShifts = new Dictionary<int, double>(connection.StraightShiftOffsets);
        // Hand-tuned bend overrides refer to the old geometry; the new floor re-routes the wire.
        Apply(connection, _radius, new Dictionary<int, double>(), new Dictionary<int, double>());
    }

    /// <inheritdoc/>
    public void Undo()
    {
        if (_previousRadius is double previous && Find() is { } connection)
            Apply(connection, previous, _previousBendOverrides, _previousShifts);
    }

    private void Apply(WaveguideConnection connection, double radius,
        IReadOnlyDictionary<int, double> bendOverrides, IReadOnlyDictionary<int, double> shifts)
    {
        connection.BendRadiusMicrometers = radius;
        Replace(connection.BendRadiusOverrides, bendOverrides);
        Replace(connection.StraightShiftOffsets, shifts);
        _canvas.Connections.FirstOrDefault(c => c.Connection == connection)?.NotifyPathChanged();
        _ = _canvas.RecalculateRoutesAsync();
        _canvas.InvalidateSimulation();
    }

    private static void Replace(Dictionary<int, double> target, IReadOnlyDictionary<int, double> source)
    {
        target.Clear();
        foreach (var (key, value) in source)
            target[key] = value;
    }

    private WaveguideConnection? Find() =>
        _canvas.ConnectionManager.Connections.FirstOrDefault(c =>
            c.StartPin == _startPin && c.EndPin == _endPin || c.StartPin == _endPin && c.EndPin == _startPin);
}
