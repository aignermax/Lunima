namespace CAP_Core.Components.FormulaReading;

/// <summary>
/// Thrown when an S-matrix formula references a pin field value (<c>PIN&lt;n&gt;</c>).
/// Such a formula makes the transfer depend on the optical field itself, i.e. a nonlinear
/// component; Lunima simulates linear photonic circuits only, so the formula is rejected
/// with a readable message instead of being evaluated.
/// </summary>
public sealed class FieldDependentFormulaException : InvalidOperationException
{
    /// <summary>Creates the exception for <paramref name="formula"/> referencing <paramref name="pinParameter"/>.</summary>
    /// <param name="formula">The rejected formula text.</param>
    /// <param name="pinParameter">The pin parameter the formula references, e.g. <c>PIN1</c>.</param>
    public FieldDependentFormulaException(string formula, string pinParameter)
        : base($"Formula '{formula}' references the optical field at pin '{pinParameter}'. " +
               "Field-dependent (nonlinear) S-matrix entries are not supported; " +
               "formulas may only use slider parameters (SLIDER<n>).")
    {
        Formula = formula;
        PinParameter = pinParameter;
    }

    /// <summary>The rejected formula text.</summary>
    public string Formula { get; }

    /// <summary>The pin parameter the formula references, e.g. <c>PIN1</c>.</summary>
    public string PinParameter { get; }
}
