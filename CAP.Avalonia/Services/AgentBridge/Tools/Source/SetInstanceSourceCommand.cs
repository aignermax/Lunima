using CAP.Avalonia.Commands;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Source;

internal sealed class SetInstanceSourceCommand : IUndoableCommand
{
    private readonly ComponentViewModel _view;
    private readonly DesignCanvasViewModel _canvas;
    private readonly ComponentSource _next;
    private readonly ComponentSource _previousGeometry;
    private readonly ComponentSource? _previousSource;
    private readonly Dictionary<int, SMatrix> _previousMatrices;
    private readonly IReadOnlyList<OutlinePolygon>? _previousOutline;
    private readonly double _previousUnrotatedWidth;
    private readonly double _previousUnrotatedHeight;

    public SetInstanceSourceCommand(DesignCanvasViewModel canvas, ComponentViewModel view, ComponentSource next)
    {
        _canvas = canvas;
        _view = view;
        _next = next;
        var component = view.Component;
        _previousSource = component.SourceOverride;
        _previousMatrices = component.WaveLengthToSMatrixMap;
        _previousOutline = component.OutlinePolygons;
        _previousUnrotatedWidth = component.UnrotatedWidthMicrometers;
        _previousUnrotatedHeight = component.UnrotatedHeightMicrometers;
        _previousGeometry = new("", next.Backend, component.WidthMicrometers, component.HeightMicrometers,
            component.PhysicalPins.Select(p => new ComponentSourcePin(p.Name, p.OffsetXMicrometers,
                p.OffsetYMicrometers, p.AngleDegrees, p.WaveguideWidthMicrometers, p.Layer,
                p.LogicalPin?.MatterType ?? MatterType.Light,
                p.LogicalPin?.Polarization ?? PolarizationKind.TE, p.PortType)).ToArray());
    }

    public string Description => "Update instance component source";
    public void Execute() => Apply(_next, false);
    public void Undo() => Apply(_previousGeometry, true);

    private void Apply(ComponentSource source, bool undo)
    {
        InstanceSourceGeometry.Apply(_view.Component, source);
        if (undo)
        {
            _view.Component.SourceOverride = _previousSource;
            _view.Component.WaveLengthToSMatrixMap = _previousMatrices;
            _view.Component.OutlinePolygons = _previousOutline;
            _view.Component.UnrotatedWidthMicrometers = _previousUnrotatedWidth;
            _view.Component.UnrotatedHeightMicrometers = _previousUnrotatedHeight;
        }
        _view.NotifyDimensionsChanged();
        _canvas.Router.UpdateComponentObstacle(_view.Component);
        if (_canvas.Surface.DieOf(_view) is { } die) _canvas.RealignDiePins(die);
        _canvas.InvalidateSimulation();
        _ = _canvas.RecalculateRoutesAsync();
    }
}
