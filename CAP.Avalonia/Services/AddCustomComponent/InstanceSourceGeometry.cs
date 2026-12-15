using CAP_Core.Components.Core;

namespace CAP.Avalonia.Services.AddCustomComponent;

/// <summary>Applies validated source geometry while retaining existing pin objects and connections.</summary>
public static class InstanceSourceGeometry
{
    /// <summary>Applies unrotated geometry before placement or while the instance has its original pose.</summary>
    public static void Apply(Component component, ComponentSource source)
    {
        if (component.PhysicalPins.Count != source.Pins.Count
            || !component.PhysicalPins.Select(p => p.Name).Order().SequenceEqual(source.Pins.Select(p => p.Name).Order()))
            throw new InvalidOperationException("Instance source must preserve pin names; edit the definition to change ports.");
        component.SourceOverride = source;
        component.OutlinePolygons = null;
        component.WidthMicrometers = source.WidthUm;
        component.HeightMicrometers = source.HeightUm;
        component.UnrotatedWidthMicrometers = source.WidthUm;
        component.UnrotatedHeightMicrometers = source.HeightUm;
        foreach (var pin in component.PhysicalPins)
        {
            var value = source.Pins.Single(p => p.Name == pin.Name);
            pin.OffsetXMicrometers = value.XUm;
            pin.OffsetYMicrometers = value.YUm;
            pin.AngleDegrees = value.AngleDegrees;
            pin.WaveguideWidthMicrometers = value.WidthUm;
            pin.Layer = value.Layer;
        }
        component.WaveLengthToSMatrixMap = new();
    }
}
