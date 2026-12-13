using Avalonia;
using CAP.Avalonia.Controls.Rendering;
using CAP.Avalonia.ViewModels.Logic.GateView.Layout;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Controls.Canvas.GateView;

/// <summary>A displayed gate terminal and the physical port it represents.</summary>
internal sealed record GateTerminal(PhysicalPin Pin, Point Position, bool IsOutput);

/// <summary>Resolves only visible schematic terminals, never nearby hidden physical ports.</summary>
internal static class GateTerminalHitTesting
{
    internal static GateTerminal? HitTest(GateViewScene scene, Point point, double zoom)
    {
        var radius = PinScreenSize.MaxRadiusPx / Math.Max(zoom, 0.001);
        GateTerminal? nearest = null;
        var distance = double.PositiveInfinity;
        foreach (var symbol in scene.Symbols)
        {
            Check(symbol, false);
            Check(symbol, true);
        }
        return nearest;

        void Check(GateSymbolPlacement symbol, bool output)
        {
            var ports = output ? symbol.Node.Outputs : symbol.Node.Inputs;
            var positions = output ? symbol.OutputPins : symbol.InputPins;
            for (var i = 0; i < ports.Count; i++)
            {
                if (!Contains(symbol, output, i, point, radius)) continue;
                var squared = DistanceSquared(positions[i], point);
                if (squared > distance) continue;
                var name = ports[i].Name;
                var pin = symbol.Node.Group.ExternalPins.FirstOrDefault(p => p.Name == name)?.InternalPin
                    ?? symbol.Node.Group.PhysicalPins.FirstOrDefault(p => p.Name == name);
                if (pin == null) continue;
                nearest = new GateTerminal(pin, positions[i], output);
                distance = squared;
            }
        }
    }

    private static bool Contains(GateSymbolPlacement symbol, bool output, int index, Point point, double radius)
    {
        var tip = (output ? symbol.OutputPins : symbol.InputPins)[index];
        var end = symbol.StubEnd(output, index);
        var closest = new Point(Math.Clamp(point.X, Math.Min(tip.X, end.X), Math.Max(tip.X, end.X)), tip.Y);
        if (DistanceSquared(point, closest) <= radius * radius) return true;
        return output && symbol.BubbleRadius > 0
            && DistanceSquared(point, symbol.OutputBubbleCenter(index)) <= symbol.BubbleRadius * symbol.BubbleRadius;
    }

    private static double DistanceSquared(Point first, Point second)
    {
        var offset = first - second;
        return offset.X * offset.X + offset.Y * offset.Y;
    }
}
