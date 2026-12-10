using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.GateView;
using CAP_Core.Components.Core;
using Shouldly;

namespace UnitTests.Analysis.LogicAnalysis.GateView;

/// <summary>
/// Gates that share a name — a copy/pasted gate keeps the original's group name, and two
/// library gates are both called NAND — are still separate gates in the gate view: each
/// one gets its own node, pins and nets.
/// </summary>
public class GateViewDuplicateGateNameTests
{
    private const string Example = "Logic Gate NOT-NAND.lun";

    [Fact]
    public async Task PastedGate_IsDrawnNextToTheOriginal()
    {
        var (components, connections) = await GateViewGraphExtractorTests.LoadAsync(Example);
        var original = components.OfType<ComponentGroup>().Single(g => g.TruthTablePinAssignment != null);
        var pasted = original.DeepCopy();
        pasted.GroupName.ShouldBe(original.GroupName, "a pasted gate keeps the original's name");

        var graph = new GateViewGraphExtractor().Extract([.. components, pasted], connections);

        graph.Nodes.Count.ShouldBe(2);
        graph.Nodes.Select(n => n.Group).ShouldBe([original, pasted]);
        graph.Nodes.Select(n => n.GateId).Distinct().Count().ShouldBe(2, "every gate has its own id");
        graph.NodesById[original.GroupName].Group.ShouldBeSameAs(original,
            "the original keeps its plain name, so it still matches the logic network's gate id");
    }

    [Fact]
    public async Task PastedGate_HasItsOwnOutputAndInputNets()
    {
        var (components, connections) = await GateViewGraphExtractorTests.LoadAsync(Example);
        var original = components.OfType<ComponentGroup>().Single(g => g.TruthTablePinAssignment != null);
        var pasted = original.DeepCopy();

        var graph = new GateViewGraphExtractor().Extract([.. components, pasted], connections);

        var pastedNode = graph.Nodes.Single(n => ReferenceEquals(n.Group, pasted));
        graph.Nets.Count(net => net.Driver != null).ShouldBe(2, "each gate's output is its own net");
        graph.Nets.ShouldContain(net => net.Driver != null && net.Driver.GateId == pastedNode.GateId);
        foreach (var input in pastedNode.Inputs)
            graph.Nets.ShouldContain(net => net.Loads.Contains(new LogicPinRef(pastedNode.GateId, input.Name)),
                $"the pasted gate's input {input.Name} is on a net");
    }

    [Fact]
    public async Task DuplicateId_DoesNotShadowAGateAlreadyCarryingTheSuffixedName()
    {
        var (components, connections) = await GateViewGraphExtractorTests.LoadAsync(Example);
        var original = components.OfType<ComponentGroup>().Single(g => g.TruthTablePinAssignment != null);
        var pasted = original.DeepCopy();
        var renamed = original.DeepCopy();
        renamed.GroupName = $"{original.GroupName}#2";

        var graph = new GateViewGraphExtractor().Extract([.. components, pasted, renamed], connections);

        graph.Nodes.Count.ShouldBe(3);
        graph.NodesById[renamed.GroupName].Group.ShouldBeSameAs(renamed);
        graph.Nodes.Select(n => n.GateId).Distinct().Count().ShouldBe(3);
    }
}
