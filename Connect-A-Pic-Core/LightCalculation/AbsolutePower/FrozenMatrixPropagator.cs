using System.Numerics;
using Vector = MathNet.Numerics.LinearAlgebra.Vector<System.Numerics.Complex>;

namespace CAP_Core.LightCalculation.AbsolutePower;

/// <summary>
/// Propagates an input through a system S-matrix held fixed in its current state. Absolute
/// power for sources with different laser powers uses it right after the normalized run: the
/// field-dependent (non-linear) entries keep the operating point the normalized run converged
/// to, so the absolute result is a per-source rescaling of the normalized physics, never a
/// different solution. For a linear circuit it equals a regular solve of the same input.
/// </summary>
public static class FrozenMatrixPropagator
{
    /// <summary>
    /// Runs the Neumann series E = S·E + input with the normalized solver's iteration cap,
    /// reducing its convergence tolerance for sub-unit inputs so weak sources reach downstream pins.
    /// </summary>
    /// <returns>The field per pin flow id of <paramref name="matrix"/>.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> fired.</exception>
    public static Dictionary<Guid, Complex> Propagate(SMatrix matrix, Vector input,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var inputScale = input.Select(value => value.Magnitude).Where(value => value > 0)
            .DefaultIfEmpty(1.0).Min();
        var convergenceEpsilon = SMatrix.DefaultConvergenceEpsilon * Math.Min(1.0, inputScale);
        var transfer = matrix.SMat;
        var field = transfer * input + input;
        for (int step = 1; step < SMatrix.DefaultMaxIterations; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var next = transfer * field + input;
            bool converged = (next - field).L2Norm() <= convergenceEpsilon;
            field = next;
            if (converged)
                break;
        }
        return matrix.PinReference.ToDictionary(pin => pin.Key, pin => field[pin.Value]);
    }
}
