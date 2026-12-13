namespace CAP_Core.Solvers.Fdtd.Setup;

/// <summary>Solver-built geometry in the component's micrometre coordinate frame.</summary>
public sealed record FdtdSetup(
    double[] CellMin, double[] CellMax, double[][] Pml,
    IReadOnlyList<FdtdSetupPlane> Sources, IReadOnlyList<FdtdSetupPlane> Monitors,
    double Wavelength, bool Is3D)
{
    /// <summary>Rejects malformed geometry before it reaches a drawing transform.</summary>
    public void Validate()
    {
        if (!Vector(CellMin) || !Vector(CellMax) || Pml is not { Length: 3 }
            || Sources == null || Monitors == null || Sources.Count == 0
            || !double.IsFinite(Wavelength) || Wavelength <= 0)
            throw new InvalidDataException("Invalid setup geometry.");
        for (var axis = 0; axis < 3; axis++)
        {
            var span = CellMax[axis] - CellMin[axis];
            if (!double.IsFinite(span) || span < 0 || (axis < 2 || Is3D) && span == 0
                || Pml[axis] is not { Length: 2 } sides
                || sides.Any(v => !double.IsFinite(v) || v < 0) || sides.Sum() > span)
                throw new InvalidDataException("Invalid setup cell or PML.");
        }
        foreach (var plane in Sources.Concat(Monitors))
            if (plane == null || !Vector(plane.Center) || !Vector(plane.Size)
                || !Vector(plane.Direction) || plane.Size.Any(v => v < 0)
                || string.IsNullOrWhiteSpace(plane.Port))
                throw new InvalidDataException("Invalid setup plane.");
    }

    /// <summary>Conservative, geometric hints; wavelength is the free-space centre wavelength.</summary>
    public IReadOnlyList<FdtdSetupHint> Hints()
    {
        var hints = new List<FdtdSetupHint>();
        foreach (var plane in Sources.Concat(Monitors))
        {
            bool clipped = false, close = false;
            for (var axis = 0; axis < (Is3D ? 3 : 2); axis++)
            {
                var low = plane.Center[axis] - plane.Size[axis] / 2;
                var high = plane.Center[axis] + plane.Size[axis] / 2;
                clipped |= low < CellMin[axis] || high > CellMax[axis];
                close |= Pml[axis][0] > 0 && low - CellMin[axis] - Pml[axis][0] < Wavelength;
                close |= Pml[axis][1] > 0 && CellMax[axis] - Pml[axis][1] - high < Wavelength;
            }
            if (clipped) hints.Add(new(plane.Port, "Clipped"));
            if (close) hints.Add(new(plane.Port, "NearPml"));
        }
        return hints.Distinct().ToArray();
    }

    private static bool Vector(double[]? value) => value is { Length: 3 } && value.All(double.IsFinite);
}
