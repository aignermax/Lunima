using System.Numerics;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;

namespace CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation;

internal static class PassiveGateValidation
{
    // Floating point factorization tolerance, not an optical threshold or allowed amplifier gain.
    private const double PassivityTolerance = 1e-12;

    internal static void ValidateGroup(ComponentGroup group, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (group.TruthTablePinAssignment?.IsRegister == true)
            throw new NotSupportedException("Registers are not isolated passive gates.");
        var leaves = group.GetAllComponentsRecursive().Where(child => child is not ComponentGroup).ToArray();
        var pins = leaves.SelectMany(child => child.PhysicalPins).ToHashSet();
        if (pins.Any(pin => pin.LogicalPin == null || pin.LogicalPin.MatterType != MatterType.Light))
            throw new NotSupportedException("Only optical component ports are supported.");
        if (group.ExternalPins.Any(pin => pin.InternalPin == null || !pins.Contains(pin.InternalPin)))
            throw new ArgumentException("External pins must belong to children of the isolated group.");
        foreach (var path in group.InternalPaths)
            if (path.StartPin?.LogicalPin == null || path.EndPin?.LogicalPin == null
                || !pins.Contains(path.StartPin) || !pins.Contains(path.EndPin) || path.Path == null)
                throw new ArgumentException("Internal paths must have geometry and endpoints inside the group.");
        foreach (var child in group.ChildComponents)
        {
            token.ThrowIfCancellationRequested();
            if (child is ComponentGroup nested) ValidateGroup(nested, token);
            else ValidateComponent(child);
        }
    }

    private static void ValidateComponent(Component component)
    {
        foreach (var matrix in component.WaveLengthToSMatrixMap.Values)
        {
            ValidateLinear(matrix);
            if (component.PhysicalPins.Any(pin => !matrix.PinReference.ContainsKey(pin.LogicalPin!.IDInFlow)
                || !matrix.PinReference.ContainsKey(pin.LogicalPin.IDOutFlow)))
                throw new InvalidDataException("Component optical ports are missing from its simulation matrix.");
        }
    }

    internal static void ValidateLinear(SMatrix matrix)
    {
        if (matrix.NonLinearConnections.Values.Any(connection => connection.IsInnerLoopFunction
            || connection.UsedParameterGuids.Any(matrix.PinReference.ContainsKey)))
            throw new NotSupportedException("Field-dependent/nonlinear models have no supported absolute-power calibration.");
    }

    internal static void ValidateMatrix(SMatrix matrix, CancellationToken token)
    {
        var count = matrix.SMat.RowCount;
        var outgoing = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        var incoming = new int[count];
        foreach (var (row, column, value) in matrix.SMat.EnumerateIndexed(MathNet.Numerics.LinearAlgebra.Zeros.AllowSkip))
        {
            token.ThrowIfCancellationRequested();
            if (!double.IsFinite(value.Real) || !double.IsFinite(value.Imaginary))
                throw new InvalidDataException("Non-finite optical transfer.");
            if (value == Complex.Zero) continue;
            outgoing[column].Add(row);
            incoming[row]++;
        }
        var ready = new Queue<int>(Enumerable.Range(0, count).Where(index => incoming[index] == 0));
        var visited = 0;
        while (ready.TryDequeue(out var index))
        {
            token.ThrowIfCancellationRequested();
            visited++;
            foreach (var next in outgoing[index]) if (--incoming[next] == 0) ready.Enqueue(next);
        }
        if (visited != count) throw new NotSupportedException("Only feed-forward optical flow graphs are supported.");
        if (count == 0) throw new ArgumentException("The gate has no optical matrix.");
        token.ThrowIfCancellationRequested();
        var norm = matrix.SMat.Svd(computeVectors: false).S.Select(value => value.Magnitude).Max();
        token.ThrowIfCancellationRequested();
        if (!double.IsFinite(norm) || norm > 1 + PassivityTolerance)
            throw new NotSupportedException("The gate contains gain or non-passive connections.");
    }
}
