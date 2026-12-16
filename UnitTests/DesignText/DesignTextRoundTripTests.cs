using Avalonia.Headless.XUnit;
using CAP.Avalonia.Commands;
using CAP_Core.DesignText;
using Shouldly;
using UnitTests.Helpers;
using Xunit;
using static UnitTests.DesignText.DesignTextTestDesigns;

namespace UnitTests.DesignText;

/// <summary>
/// Canvas → text → canvas on the shipped MZI example is lossless for components, positions,
/// rotation, parameters, connections and bend radii.
/// </summary>
public class DesignTextRoundTripTests
{
    [AvaloniaFact]
    public async Task Text_OfTheExample_ListsEveryPartAndWire()
    {
        var vm = await LoadExampleAsync();

        var text = ApplierOf(vm).Generate();
        var parsed = DesignTextParser.Parse(text);

        parsed.Errors.ShouldBeEmpty(text);
        var document = parsed.Document!;
        document.Instances.Count.ShouldBe(7);
        document.Connections.Count.ShouldBe(7);
        var splitter = document.Instances.Single(i => i.Name == "mzi_splitter");
        (splitter.Component, splitter.Pdk, splitter.X, splitter.Y).ShouldBe(("1x2 MMI Splitter", "Demo PDK", 260, 472.5));
        splitter.Settings[0].ShouldBe(0.3, 1e-9);
        splitter.Settings[1].ShouldBe(50, 1e-9);
        document.Connections.ShouldAllBe(c => c.BendRadius == 10);
        document.Connections.ShouldContain(c => c.Key == DesignTextConnectionKey.Of(
            new DesignTextPort("mzi_input_coupler", "waveguide"), new DesignTextPort("mzi_splitter", "in")));
        vm.ShouldMatch(document, "the reparsed text describes the canvas exactly");
    }

    [AvaloniaFact]
    public async Task Text_RebuildsTheSameDesignOnAnEmptyCanvas_AsOneUndoStep()
    {
        var source = await LoadExampleAsync();
        RotateHalfTurn(source, "mzi_input_coupler");
        var wire = source.Canvas.Connections.First().Connection;
        source.CommandManager.ExecuteCommand(new SetConnectionBendRadiusCommand(source.Canvas, wire.StartPin, wire.EndPin, 37.5));
        var expected = Document(source);
        expected.Instances.Single(i => i.Name == "mzi_input_coupler").Rotation.ShouldBe(180);

        var target = MainViewModelTestHelper.CreateMainViewModel();
        var result = ApplierOf(target).Apply(DesignTextWriter.Write(expected));

        result.Diagnostics.ShouldBeEmpty(string.Join("; ", result.Diagnostics.Select(d => d.MessageKey + " " + string.Join(",", d.Args))));
        result.Applied.ShouldBeTrue();
        target.ShouldMatch(expected, "the text rebuilds every part, pose, parameter, wire and bend radius");
        target.CommandManager.UndoCount.ShouldBe(1, "the whole build is one undo step");

        target.CommandManager.Undo();
        target.Canvas.Components.ShouldBeEmpty("one undo removes everything the text built");
        target.Canvas.Connections.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public async Task RegeneratingTheText_IsStable()
    {
        var vm = await LoadExampleAsync();
        var applier = ApplierOf(vm);

        var first = applier.Generate();

        applier.Generate().ShouldBe(first);
        applier.Check(first).EditCount.ShouldBe(0, "the design's own text asks for no edits");
    }

    private static void RotateHalfTurn(CAP.Avalonia.ViewModels.MainViewModel vm, string identifier)
    {
        var component = vm.Canvas.Components.Single(c => c.Component.Identifier == identifier);
        vm.CommandManager.ExecuteCommand(new RotateComponentCommand(vm.Canvas, component));
        vm.CommandManager.ExecuteCommand(new RotateComponentCommand(vm.Canvas, component));
    }
}
