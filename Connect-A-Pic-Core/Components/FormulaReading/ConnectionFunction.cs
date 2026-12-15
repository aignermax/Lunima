using System.Numerics;

namespace CAP_Core.Components.FormulaReading
{
    /// <summary>
    /// A formula-defined S-matrix entry: the delegate receives the current values of the
    /// slider parameters it uses (in the order of <paramref name="UsedParameterGuids"/>) and
    /// returns the complex transfer for the matrix cell. Formulas depend on design
    /// parameters only, never on the optical field, so the circuit stays linear.
    /// </summary>
    /// <param name="CalcConnectionWeightAsync">Evaluates the transfer for the given parameter values.</param>
    /// <param name="ConnectionsFunctionRaw">The formula text the delegate was built from.</param>
    /// <param name="UsedParameterGuids">GUIDs of the sliders the formula uses, in argument order.</param>
    public record struct ConnectionFunction(Func<List<object>, Complex> CalcConnectionWeightAsync, string ConnectionsFunctionRaw, List<Guid> UsedParameterGuids);
}
