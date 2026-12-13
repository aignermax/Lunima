using Avalonia;
using CAP.Avalonia.Controls.Canvas.GateView;
using CAP.Avalonia.ViewModels.Logic.GateView.Layout;
using CAP_Core.Analysis.LogicAnalysis.GateView;
using CAP_Core.Components.Core;
using Shouldly;

namespace UnitTests.Logic.GateView;

public class GateTerminalHitTestingTests
{
    [Theory]
    [InlineData(0.25)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(10)]
    public void BubbleCircle_HitsOutputAtTip(double zoom)
    {
        foreach (var kind in new[] { GateSymbolKind.Not, GateSymbolKind.Nand, GateSymbolKind.Nor, GateSymbolKind.Xnor })
        {
            var symbol = Symbol(kind);
            var center = symbol.OutputBubbleCenter(0);
            foreach (var offset in new[] { new Vector(), new Vector(-symbol.BubbleRadius, 0), new Vector(0, symbol.BubbleRadius) })
                AssertTerminal(symbol, center + offset, zoom, true, 0);
        }
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(10)]
    public void EntireStub_HitsItsTerminal(double zoom)
    {
        foreach (var kind in new[] { GateSymbolKind.Nand, GateSymbolKind.Or, GateSymbolKind.Buffer })
        {
            var symbol = Symbol(kind);
            foreach (var output in new[] { false, true })
            {
                var tip = (output ? symbol.OutputPins : symbol.InputPins)[0];
                var end = symbol.StubEnd(output, 0);
                AssertTerminal(symbol, end, zoom, output, 0);
                AssertTerminal(symbol, tip + (end - tip) / 2, zoom, output, 0);
            }
        }
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(10)]
    public void Tip_HasSixteenPixelRadius_AndFarAwayMisses(double zoom)
    {
        var symbol = Symbol(GateSymbolKind.Nand);
        var tip = symbol.OutputPins[0];
        AssertTerminal(symbol, tip + new Vector(15.9 / zoom, 0), zoom, true, 0);
        Hit(symbol, tip + new Vector(17 / zoom, 0), zoom).ShouldBeNull();
        Hit(symbol, tip + new Vector(1000 / zoom, 1000 / zoom), zoom).ShouldBeNull();
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(1)]
    public void OverlappingInputs_ChooseNearestTip(double zoom)
    {
        var symbol = Symbol(GateSymbolKind.Nand, inputs: 6);
        var midpoint = symbol.InputPins[0] + (symbol.InputPins[1] - symbol.InputPins[0]) / 2;
        AssertTerminal(symbol, midpoint + new Vector(0, -1), zoom, false, 0);
        AssertTerminal(symbol, midpoint + new Vector(0, 1), zoom, false, 1);
    }

    private static void AssertTerminal(GateSymbolPlacement symbol, Point point, double zoom, bool output, int index)
    {
        var hit = Hit(symbol, point, zoom).ShouldNotBeNull();
        hit.Pin.ShouldBe(symbol.Node.Group.PhysicalPins.Single(p => p.Name == (output ? "O" : "I") + index));
        hit.Position.ShouldBe((output ? symbol.OutputPins : symbol.InputPins)[index]);
        hit.IsOutput.ShouldBe(output);
    }

    private static GateTerminal? Hit(GateSymbolPlacement symbol, Point point, double zoom) =>
        GateTerminalHitTesting.HitTest(new GateViewScene([symbol], [], []), point, zoom);

    private static GateSymbolPlacement Symbol(GateSymbolKind kind, int inputs = 2)
    {
        var group = new ComponentGroup("G");
        var ports = Enumerable.Range(0, inputs).Select(i => new GateViewPin($"I{i}", null)).ToArray();
        foreach (var port in ports.Append(new GateViewPin("O0", null)))
            group.PhysicalPins.Add(new PhysicalPin { Name = port.Name, ParentComponent = group });
        var node = new GateViewNode("G", group, group, ports, [new GateViewPin("O0", null)], false) { Kind = kind };
        return GateSymbolGeometry.Place(node, new Rect(100, 100, 300, 200));
    }
}
