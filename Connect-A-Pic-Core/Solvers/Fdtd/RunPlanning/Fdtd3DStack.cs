namespace CAP_Core.Solvers.Fdtd.RunPlanning;

/// <summary>
/// Vertical layer stack of a 3D run: a silicon core in SiO2 cladding with cladding and
/// PML above and below. The material, thickness and padding values are taken from the
/// 3D bend-loss reference benchmark (<c>scripts/bend_reference_3d/experiment.json</c>).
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

    /// <summary>
    /// True when the stack is mirror-symmetric about the core mid-plane z = 0: the core is
    /// centred there and one cladding material with equal padding fills above and below.
    /// A symmetric stack lets the solver simulate only the upper half (z-mirror, even
    /// parity for TE), which halves run time and memory. This stack has a single cladding
    /// index, so it is always symmetric; a stack with a different upper cladding must not be.
    /// </summary>
    public bool IsZSymmetric => true;

    /// <summary>Full cell height in µm: core, padding and PML on both sides.</summary>
    public double CellHeightUm => CoreHeightUm + 2 * (VerticalPaddingUm + PmlUm);
}
