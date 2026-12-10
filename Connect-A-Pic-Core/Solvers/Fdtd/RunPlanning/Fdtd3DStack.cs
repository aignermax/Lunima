namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>
/// Vertical layer stack of a 3D run: a silicon core in SiO2 cladding with cladding and
/// PML above and below. The values are the recipe of the 3D bend-loss reference
/// benchmark (<c>scripts/bend_reference_3d/experiment.json</c>), copied here so the app's
/// 3D runs and the benchmark simulate the same structure.
/// </summary>
public sealed record Fdtd3DStack
{
    /// <summary>The benchmark recipe: 220 nm Si core, SiO2 cladding, 1 µm padding and 1 µm PML.</summary>
    public static Fdtd3DStack Default { get; } = new();

    /// <summary>Core thickness in µm.</summary>
    public double CoreHeightUm { get; init; } = 0.22;

    /// <summary>Refractive index of the silicon core near 1550 nm.</summary>
    public double CoreIndex { get; init; } = 3.476;

    /// <summary>Refractive index of the SiO2 cladding near 1550 nm.</summary>
    public double CladdingIndex { get; init; } = 1.444;

    /// <summary>Cladding between the core and the PML, above and below, in µm.</summary>
    public double VerticalPaddingUm { get; init; } = 1.0;

    /// <summary>PML thickness on every face of the cell in µm.</summary>
    public double PmlUm { get; init; } = 1.0;

    /// <summary>Full cell height in µm: core, padding and PML on both sides.</summary>
    public double CellHeightUm => CoreHeightUm + 2 * (VerticalPaddingUm + PmlUm);
}
