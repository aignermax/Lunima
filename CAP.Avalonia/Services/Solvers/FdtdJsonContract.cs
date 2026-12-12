using System.Numerics;
using System.Text.Json;
using CAP_Core.Solvers.Fdtd;

namespace CAP.Avalonia.Services.Solvers;

/// <summary>
/// Translates between <see cref="FdtdSMatrixRequest"/>/<see cref="FdtdSMatrixResult"/>
/// and the JSON contract of <c>scripts/fdtd_sparams.py</c>. Kept separate from the
/// Docker driver so the contract can be unit-tested without spawning a container.
/// </summary>
public static class FdtdJsonContract
{
    /// <summary>
    /// Serialises a request to the script's stdin/spec JSON. <paramref name="gdsPathInContainer"/>
    /// is the GDS path as seen inside the container (the host file is volume-mounted).
    /// </summary>
    public static string SerialiseRequest(FdtdSMatrixRequest req, string gdsPathInContainer, bool setupOnly = false)
    {
        var obj = new
        {
            mode = setupOnly ? "setup" : "solve",
            gds_path = gdsPathInContainer,
            polygons = req.Polygons.Select(poly => new
            {
                layer = poly.Layer,
                points = poly.Points.Select(pt => new[] { pt.X, pt.Y }),
            }),
            ports = req.Ports.Select(p => new
            {
                name = p.Name,
                x = p.X,
                y = p.Y,
                orientation = p.Orientation,
                width = p.Width,
            }),
            layer = new[] { req.LayerNumber, req.LayerDatatype },
            wavelength_start = req.WavelengthStart,
            wavelength_stop = req.WavelengthStop,
            wavelength_points = req.WavelengthPoints,
            resolution = req.Resolution,
            is_3d = req.Is3D,
            ymargin = req.YMargin,
            xmargin = req.XMargin,
            capture_field = req.CaptureField,
            stack_3d = new
            {
                core_height = req.Stack3D.CoreHeightUm,
                core_index = req.Stack3D.CoreIndex,
                cladding_index = req.Stack3D.CladdingIndex,
                vertical_padding = req.Stack3D.VerticalPaddingUm,
                pml = req.Stack3D.PmlUm,
                z_symmetric = req.Stack3D.IsZSymmetric,
            },
        };
        return JsonSerializer.Serialize(obj);
    }

    /// <summary>
    /// Parses the JSON the script writes on stdout. Robust against log chatter
    /// before the result. Surfaces solver failures with their raw stderr.
    /// </summary>
    /// <param name="stdout">Solver stdout.</param>
    /// <param name="stderr">Solver stderr, attached to failures.</param>
    /// <param name="request">The request the run solved; its geometry becomes the outline of a captured field.</param>
    /// <param name="solverLabel">Origin label stored on a captured field, e.g. "Meep".</param>
    public static FdtdSMatrixResult ParseOutput(
        string stdout, string stderr = "", FdtdSMatrixRequest? request = null, string solverLabel = "")
    {
        if (string.IsNullOrWhiteSpace(stdout))
            return FdtdSMatrixResult.Fail("FDTD solver produced no output.", rawStderr: stderr);

        var jsonLine = CAP_Core.Solvers.Protocol.TrailingJsonObject.Extract(stdout);
        if (jsonLine == null)
            return FdtdSMatrixResult.Fail(
                $"No JSON found in FDTD solver output: {Truncate(stdout, 300)}", rawStderr: stderr);

        try
        {
            using var doc = JsonDocument.Parse(jsonLine);
            var root = doc.RootElement;

            if (root.TryGetProperty("success", out var sp) && !sp.GetBoolean())
            {
                var error = root.TryGetProperty("error", out var ep) ? ep.GetString() : null;
                var missing = root.TryGetProperty("missing_backend", out var mb) ? mb.GetString() : null;
                // The bridges attach the python traceback as "trace" on failure — append it
                // to the diagnostics so cloud-side failures stay debuggable from the UI.
                var trace = root.TryGetProperty("trace", out var tp) ? tp.GetString() : null;
                var diagnostics = string.IsNullOrWhiteSpace(trace) ? stderr
                    : string.IsNullOrWhiteSpace(stderr) ? trace
                    : stderr + "\n" + trace;
                return FdtdSMatrixResult.Fail(error ?? "Unknown FDTD solver error", diagnostics, missing);
            }

            var is3D = root.TryGetProperty("is_3d", out var td) && td.GetBoolean();
            var field = FdtdFieldJsonContract.TryRead(root,
                request?.Polygons ?? Array.Empty<FdtdPolygon>(),
                $"{solverLabel} {(is3D ? "3D" : "2D")}".Trim(), out var fieldError);
            if (field == null && fieldError == null && request?.CaptureField == true)
                fieldError = "Requested optional field was not returned.";
            var setup = FdtdSetupJsonContract.TryRead(root, out var setupError);
            if (field != null) field = field with { Setup = setup };
            return new FdtdSMatrixResult
            {
                Success = true,
                Is3D = is3D,
                Ports = ReadStringArray(root, "ports"),
                Wavelengths = ReadDoubleArray(root, "wavelengths"),
                Entries = ReadEntries(root),
                EnergySumPerInput = ReadEnergy(root),
                Setup = setup,
                SetupError = setupError,
                Field = field,
                FieldError = fieldError,
            };
        }
        catch (Exception ex)
        {
            return FdtdSMatrixResult.Fail($"Failed to parse FDTD output: {ex.Message}", rawStderr: stderr);
        }
    }

    private static IReadOnlyList<string> ReadStringArray(JsonElement root, string name)
    {
        var list = new List<string>();
        if (root.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var v in arr.EnumerateArray())
                if (v.GetString() is { } s) list.Add(s);
        return list;
    }

    private static IReadOnlyList<double> ReadDoubleArray(JsonElement root, string name)
    {
        var list = new List<double>();
        if (root.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var v in arr.EnumerateArray()) list.Add(v.GetDouble());
        return list;
    }

    private static IReadOnlyList<FdtdSEntry> ReadEntries(JsonElement root)
    {
        var list = new List<FdtdSEntry>();
        if (!root.TryGetProperty("s", out var s) || s.ValueKind != JsonValueKind.Object)
            return list;

        foreach (var prop in s.EnumerateObject())
        {
            var values = new List<Complex>();
            foreach (var pair in prop.Value.EnumerateArray())
            {
                values.Add(new Complex(pair[0].GetDouble(), pair[1].GetDouble()));
            }
            list.Add(new FdtdSEntry { Key = prop.Name, Values = values });
        }
        return list;
    }

    private static IReadOnlyDictionary<string, double> ReadEnergy(JsonElement root)
    {
        var dict = new Dictionary<string, double>();
        if (root.TryGetProperty("energy_sum_per_input", out var e) && e.ValueKind == JsonValueKind.Object)
            foreach (var prop in e.EnumerateObject()) dict[prop.Name] = prop.Value.GetDouble();
        return dict;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
