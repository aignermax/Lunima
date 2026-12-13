using UnitTests.Helpers;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Components.Core;
using Moq;
using Shouldly;
using UnitTests.Analysis.Snapshots;
using Xunit;

namespace UnitTests.Integration;

/// <summary>
/// A copy/pasted logic gate simply works: the copy gets its own display name, and the
/// logic network keeps every gate apart by identifier, so even a legacy design whose gates
/// share one name (and one identifier) still runs Logic. The copy's signal names are its
/// own too (<c>S</c> → <c>S_2</c>), so it never collides with or silently shares the original's.
/// </summary>
public class PastedLogicGateTests : IDisposable
{
    private readonly List<string> _tempFiles = new();

    public void Dispose()
    {
        foreach (var path in _tempFiles.Where(File.Exists))
            File.Delete(path);
    }

    [Fact]
    public void Paste_Gate_GetsTheNextFreeDisplayName()
    {
        var canvas = new DesignCanvasViewModel();
        var original = LogicSnapshotFixture.Gate("NAND Gate");
        var originalVm = canvas.AddComponent(original);

        var first = PasteCopyOf(canvas, originalVm);
        var second = PasteCopyOf(canvas, originalVm);
        var copyOfCopy = PasteCopyOf(canvas, canvas.Components.Single(c => c.Component == first));

        original.GroupName.ShouldBe("NAND Gate", "the original keeps its name");
        first.GroupName.ShouldBe("NAND Gate 2");
        second.GroupName.ShouldBe("NAND Gate 3");
        copyOfCopy.GroupName.ShouldBe("NAND Gate 4", "a copy of a copy continues the numbering");
    }

    [Fact]
    public async Task Paste_Gate_LogicEvaluatesBothGatesIndependently()
    {
        var canvas = new DesignCanvasViewModel();
        var originalVm = canvas.AddComponent(LogicSnapshotFixture.Gate("NAND Gate"));
        PasteCopyOf(canvas, originalVm);

        var network = await Assemble(canvas);

        network.Gates.Count.ShouldBe(2, "the pasted gate is a gate of its own");
        network.OutputPinNames.ShouldBe(new[] { "NAND Gate.y", "NAND Gate 2.y" });
        var outputs = network.Evaluate(Bits(
            ("NAND Gate.a", true), ("NAND Gate.b", false), ("NAND Gate 2.a", false), ("NAND Gate 2.b", false)));
        outputs["NAND Gate.y"].ShouldBeTrue("the original reads its own inputs");
        outputs["NAND Gate 2.y"].ShouldBeFalse("the copy reads its own inputs, not the original's");
    }

    [Fact]
    public async Task Paste_CellWithNestedGate_NestedGateGetsItsOwnPath()
    {
        var canvas = new DesignCanvasViewModel();
        var cell = new ComponentGroup("CELL");
        cell.AddChild(LogicSnapshotFixture.Gate("G"));
        var cellVm = canvas.AddComponent(cell);
        PasteCopyOf(canvas, cellVm);

        var network = await Assemble(canvas);

        network.Gates.Keys.Select(network.GateLabelOf).ShouldBe(new[] { "CELL/G", "CELL 2/G" },
            "the renamed copy separates the nested gate paths");
    }

    [Theory]
    [InlineData("Logic Gate Full Adder.lun")]
    [InlineData("Logic Gate Bit.lun")]
    [InlineData("Logic Gate 4-Bit Adder.lun")]
    public async Task Paste_NamedOutputGateOfAnExample_LogicRunsAndTheCopyReadsOnlyItsOwnInputs(string example)
    {
        var canvas = await LogicGateHalfAdderExampleTests.LoadCanvas(ExamplePath(example));
        var sourceVm = canvas.Components.First(vm => vm.Component is ComponentGroup group
            && LogicGateCollector.Collect(new Component[] { group })
                .Any(gate => gate.Group.TruthTablePinAssignment!.OutputSignalNames?.Count > 0));
        var pasted = PasteCopyOf(canvas, sourceVm);

        var network = await Assemble(canvas);

        var copyGates = LogicGateCollector.Collect(new Component[] { pasted });
        var copyGateIds = network.Gates.Keys.Where(id => id.StartsWith(pasted.Identifier, StringComparison.Ordinal)).ToList();
        copyGateIds.Count.ShouldBe(copyGates.Count, "every gate of the copy is a gate of its own");
        var copyTaps = network.OutputTaps.Where(tap => copyGateIds.Contains(tap.Value.GateId)).Select(tap => tap.Key).ToList();
        copyTaps.ShouldNotBeEmpty();
        var copyInputs = copyGates
            .SelectMany(gate => gate.Group.TruthTablePinAssignment!.InputPinNames.Select(pin =>
                gate.Group.TruthTablePinAssignment.InputSignalNames?.GetValueOrDefault(pin) ?? $"{gate.Label}.{pin}"))
            .Where(network.InputPinNames.Contains)
            .ToHashSet();
        var quiet = network.Evaluate(network.InputPinNames.ToDictionary(name => name, _ => false));
        var originalDriven = network.Evaluate(
            network.InputPinNames.ToDictionary(name => name, name => !copyInputs.Contains(name)));
        foreach (var tap in copyTaps)
            originalDriven[tap].ShouldBe(quiet[tap], $"the copy's '{tap}' must not follow the original's inputs");
    }

    [Fact]
    public async Task Paste_SingleGate_CopyEvaluatesFromItsOwnNamedInputs()
    {
        var canvas = await LogicGateHalfAdderExampleTests.LoadCanvas(ExamplePath("Logic Gate NOT-NAND.lun"));
        var original = SingleGroup(canvas);
        var pasted = PasteCopyOf(canvas, canvas.Components.Single(vm => vm.Component == original));

        pasted.TruthTablePinAssignment!.InputSignalNames!.Values.ShouldBe(new[] { "A_2", "B_2" }, ignoreOrder: true);
        var network = await Assemble(canvas);

        var model = network.Gates[pasted.Identifier];
        foreach (var (a, b) in new[] { (false, false), (true, false), (true, true) })
        {
            var outputs = network.Evaluate(new Dictionary<string, bool>
            {
                ["A"] = a, ["B"] = b, ["A_2"] = !a, ["B_2"] = !b,
            });
            outputs[$"{original.GroupName}.Y"].ShouldBe(GateOutput(model, a, b));
            outputs[$"{pasted.GroupName}.Y"].ShouldBe(GateOutput(model, !a, !b), "the copy reads A_2/B_2, not A/B");
        }
    }

    [Fact]
    public async Task Paste_ThenUndo_LeavesTheOriginalsSignalNamesUntouched()
    {
        var canvas = await LogicGateHalfAdderExampleTests.LoadCanvas(ExamplePath("Logic Gate Full Adder.lun"));
        var before = await Assemble(canvas);
        var source = canvas.Components.First(vm => vm.Component is ComponentGroup { TruthTablePinAssignment.OutputSignalNames.Count: > 0 });
        canvas.Clipboard.Copy(new[] { source }, canvas.Connections);
        var paste = new PasteComponentsCommand(canvas, canvas.Clipboard);
        paste.Execute();

        paste.Undo();

        var after = await Assemble(canvas);
        after.InputPinNames.ShouldBe(before.InputPinNames);
        after.OutputPinNames.ShouldBe(before.OutputPinNames);
    }

    [Fact]
    public async Task LegacyFile_TwoGatesSharingNameAndIdentifier_LogicRunsBothGates()
    {
        var first = SingleGroup(await LogicGateHalfAdderExampleTests.LoadCanvas(NotNandPath()));
        var second = SingleGroup(await LogicGateHalfAdderExampleTests.LoadCanvas(NotNandPath()));
        second.GroupName.ShouldBe(first.GroupName, "a legacy paste kept the name");
        second.Identifier.ShouldBe(first.Identifier, "library instances keep one identifier");
        var canvas = new DesignCanvasViewModel();
        canvas.AddComponent(first);
        canvas.AddComponent(second);
        var reloaded = await LogicGateHalfAdderExampleTests.LoadCanvas(await Save(canvas));

        var network = await Assemble(reloaded);

        var name = first.GroupName;
        network.Gates.Count.ShouldBe(2, "two same-named gates are still two gates");
        network.Gates.Keys.Select(network.GateLabelOf).ShouldBe(new[] { name, $"{name}#2" });
        var model = network.Gates.Values.First();
        foreach (var (a, b) in new[] { (false, false), (true, false), (true, true) })
        {
            var outputs = network.Evaluate(new Dictionary<string, bool> { ["A"] = a, ["B"] = b });
            outputs[$"{name}.Y"].ShouldBe(GateOutput(model, a, b), $"the first gate for A={a}, B={b}");
            outputs[$"{name}#2.Y"].ShouldBe(GateOutput(model, a, b),
                $"the second gate shares the legacy named inputs and evaluates on its own tap for A={a}, B={b}");
        }
    }
    private static bool GateOutput(LogicGateModel gate, bool a, bool b) =>
        gate.Evaluate(new Dictionary<string, bool> { ["A"] = a, ["B"] = b })["Y"];

    private static ComponentGroup PasteCopyOf(DesignCanvasViewModel canvas, ComponentViewModel source)
    {
        canvas.Clipboard.Copy(new[] { source }, canvas.Connections);
        var paste = new PasteComponentsCommand(canvas, canvas.Clipboard);
        paste.Execute();
        return (ComponentGroup)paste.Result!.Components.Single().Component;
    }

    private static Task<LogicNetworkEvaluator> Assemble(DesignCanvasViewModel canvas) =>
        new LogicNetworkAssembler().AssembleAsync(
            canvas.Components.Select(c => c.Component).ToList(),
            canvas.Connections.Select(c => c.Connection).ToList(),
            LogicSnapshotFixture.Wavelength);

    private static Dictionary<string, bool> Bits(params (string Name, bool Bit)[] bits) =>
        bits.ToDictionary(bit => bit.Name, bit => bit.Bit);

    private static string NotNandPath() => ExamplePath("Logic Gate NOT-NAND.lun");

    private static string ExamplePath(string file) =>
        Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), file);

    private static ComponentGroup SingleGroup(DesignCanvasViewModel canvas) =>
        (ComponentGroup)canvas.Components.Single(c => c.Component is ComponentGroup).Component;

    private async Task<string> Save(DesignCanvasViewModel canvas)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pasted-gate-legacy-{Guid.NewGuid():N}.lun");
        _tempFiles.Add(path);
        var saveVm = LogicGateHalfAdderExampleTests.CreateFileOperations(canvas);
        var dialog = new Mock<IFileDialogService>();
        dialog.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(path);
        saveVm.FileDialogService = dialog.Object;
        await saveVm.SaveDesignAsCommand.ExecuteAsync(null);
        return path;
    }
}
