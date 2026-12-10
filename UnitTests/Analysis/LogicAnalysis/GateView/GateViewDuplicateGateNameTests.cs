using UnitTests.Helpers;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.GateView;
using CAP_Core.Components.Core;
using Shouldly;

namespace UnitTests.Analysis.LogicAnalysis.GateView;

/// <summary>
/// Gates that share a name — a legacy paste kept the original's group name, and two
/// library gates are both called NAND — are still separate gates in the gate view: each
/// one is identified by its group identifier and gets its own node, pins and nets.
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
        graph.NodesById[original.Identifier].Group.ShouldBeSameAs(original, "a gate is identified by its group identifier");
        graph.NodesById[pasted.Identifier].Group.ShouldBeSameAs(pasted);
        graph.Nodes.Select(n => n.Label).ShouldBe([original.GroupName, $"{original.GroupName}#2"],
            "the shared name stays readable; only the repeat gets a #n display suffix");
    }

    [Fact]
    public async Task PastedGate_HasItsOwnOutputNet()
    {
        var (components, connections) = await GateViewGraphExtractorTests.LoadAsync(Example);
        var original = components.OfType<ComponentGroup>().Single(g => g.TruthTablePinAssignment != null);
        var pasted = original.DeepCopy();

        var graph = new GateViewGraphExtractor().Extract([.. components, pasted], connections);

        var originalNode = graph.Nodes.Single(n => ReferenceEquals(n.Group, original));
        var pastedNode = graph.Nodes.Single(n => ReferenceEquals(n.Group, pasted));
        graph.Nets.Count(net => net.Driver != null).ShouldBe(2, "each gate's output is its own net");
        var originalOutputs = graph.Nets.Where(net => net.Driver?.GateId == originalNode.GateId).ToList();
        var pastedOutputs = graph.Nets.Where(net => net.Driver?.GateId == pastedNode.GateId).ToList();
        pastedOutputs.Count.ShouldBe(pastedNode.Outputs.Count, "every output of the pasted gate drives a net");
        pastedOutputs.ShouldNotBeEmpty();
        foreach (var net in pastedOutputs)
            originalOutputs.ShouldNotContain(net, "the pasted gate's output net is not the original's");
    }

    [Fact]
    public async Task PastedGate_SameNamedUnconnectedInputs_ShareThePrimaryInputNet()
    {
        var (components, connections) = await GateViewGraphExtractorTests.LoadAsync(Example);
        var original = components.OfType<ComponentGroup>().Single(g => g.TruthTablePinAssignment != null);
        var pasted = original.DeepCopy();

        var graph = new GateViewGraphExtractor().Extract([.. components, pasted], connections);

        var originalNode = graph.Nodes.Single(n => ReferenceEquals(n.Group, original));
        var pastedNode = graph.Nodes.Single(n => ReferenceEquals(n.Group, pasted));
        var namedInputs = pastedNode.Inputs.Where(input => input.SignalName != null).ToList();
        namedInputs.ShouldNotBeEmpty("the example gate has named primary inputs");
        foreach (var input in namedInputs)
        {
            var net = graph.Nets.Single(n => n.Driver == null && n.Name == input.SignalName);
            net.Loads.ShouldContain(new LogicPinRef(originalNode.GateId, input.Name));
            net.Loads.ShouldContain(new LogicPinRef(pastedNode.GateId, input.Name),
                "same-named primary inputs are one signal, as in the logic network");
        }
    }

    [Fact]
    public async Task DuplicateLabel_DoesNotShadowAGateAlreadyCarryingTheSuffixedName()
    {
        var (components, connections) = await GateViewGraphExtractorTests.LoadAsync(Example);
        var original = components.OfType<ComponentGroup>().Single(g => g.TruthTablePinAssignment != null);
        var pasted = original.DeepCopy();
        var renamed = original.DeepCopy();
        renamed.GroupName = $"{original.GroupName}#2";

        var graph = new GateViewGraphExtractor().Extract([.. components, pasted, renamed], connections);

        graph.Nodes.Count.ShouldBe(3);
        graph.NodeLabeled(renamed.GroupName).Group.ShouldBeSameAs(renamed);
        graph.Nodes.Select(n => n.Label).Distinct().Count().ShouldBe(3);
    }
}
