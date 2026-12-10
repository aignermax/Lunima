using System.Numerics;
using CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.Snapshots;
using static CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation.PassiveNetworkSnapshot;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation;

/// <summary>
/// Single-hop view of a captured network, rebuilt from private snapshot data for one solve.
/// <see cref="Transfers"/> keeps every validated coefficient for the exact field solve. The
/// two edge lists describe logic wiring only: <see cref="DrivingEdges"/> are all transfers but
/// same-port reflections (does light from a gate reach this input at all?), and
/// <see cref="LogicEdges"/> retain every splitter/coupler branch and only the declared axes
/// of crossings. Gate internals are never logic edges.
/// </summary>
internal sealed class PassiveNetworkTransfers
{
    internal Dictionary<(Guid From, Guid To), Complex> Transfers { get; } = new();
    internal List<Edge> LogicEdges { get; } = new();
    internal List<Edge> DrivingEdges { get; } = new();
    internal Dictionary<Guid, string> OwnerNames { get; } = new();
    internal Dictionary<Guid, Guid> OwnerInstances { get; } = new();

    /// <summary>Validates and samples every component and gate at the captured wavelength.</summary>
    internal static PassiveNetworkTransfers Build(Topology topology, CancellationToken token)
    {
        var network = new PassiveNetworkTransfers();
        foreach (var wire in topology.Wires)
        {
            network.Add(wire);
            network.LogicEdges.Add(wire);
            network.DrivingEdges.Add(wire);
        }
        for (var index = 0; index < topology.Components.Length; index++)
            network.AddComponent(topology, index, token);
        foreach (var gate in topology.Gates)
        {
            var matrix = gate.Physics.BuildValidatedMatrix(token, requireFeedForward: false);
            foreach (var edge in Edges(matrix)) network.Add(edge);
            network.Own(matrix, new(gate.Id, gate.Instance));
        }
        return network;
    }

    private void AddComponent(Topology topology, int index, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var component = topology.Components[index];
        var sample = Sample(component.Physics, topology.Wavelength, token);
        var edges = Edges(sample).ToList();
        foreach (var edge in edges) Add(edge);
        var carrying = edges.Where(edge => !topology.Reflections.Contains((edge.From, edge.To))).ToList();
        DrivingEdges.AddRange(carrying);
        LogicEdges.AddRange(PassiveComponentSignalPaths.Select(component.Physics, carrying,
            component.CrossingPaths, topology.ComponentOwners[index].Name));
        Own(sample, topology.ComponentOwners[index]);
    }

    private static SMatrix Sample(ComponentMatrixSnapshot component, int wavelength, CancellationToken token)
    {
        var matrices = component.Rebuild();
        foreach (var matrix in matrices.Values)
        {
            PassiveGateValidation.ValidateLinear(matrix);
            matrix.EvaluateParameterOnlyConnections();
            matrix.NonLinearConnections.Clear();
            PassiveGateValidation.ValidateMatrix(matrix, token, requireFeedForward: false);
        }
        var sample = OpticalCircuitSnapshot.SampleComponents([matrices], wavelength).Single();
        PassiveGateValidation.ValidateMatrix(sample, token, requireFeedForward: false);
        return sample;
    }

    private void Add(Edge edge) =>
        Transfers[(edge.From, edge.To)] = Transfers.GetValueOrDefault((edge.From, edge.To)) + edge.Transfer;

    private void Own(SMatrix matrix, Owner owner)
    {
        foreach (var id in matrix.PinReference.Keys)
        {
            OwnerNames[id] = owner.Name;
            OwnerInstances[id] = owner.Instance;
        }
    }

    private static IEnumerable<Edge> Edges(SMatrix matrix)
    {
        var ids = matrix.PinReference.ToDictionary(pair => pair.Value, pair => pair.Key);
        foreach (var (row, column, value) in matrix.SMat.EnumerateIndexed(MathNet.Numerics.LinearAlgebra.Zeros.AllowSkip))
            if (value != Complex.Zero) yield return new(ids[column], ids[row], value);
    }
}
