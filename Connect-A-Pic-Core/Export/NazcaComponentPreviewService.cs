using System.Text.Json;
using CAP_Core.Export.Contracts;
using CAP_Core.Export.Processes;

namespace CAP_Core.Export;

/// <summary>Polygon data returned by the Nazca preview script.</summary>
public class NazcaPreviewPolygon
{
    /// <summary>GDS layer number.</summary>
    public int Layer { get; init; }
    /// <summary>Coordinate export grid in µm; defaults to the legacy 1 nm GDS grid.</summary>
    public double CoordinateResolutionUm { get; init; } = 0.001;

    /// <summary>Polygon vertices in Nazca coordinate space (µm).</summary>
    public IReadOnlyList<(double X, double Y)> Vertices { get; init; } = Array.Empty<(double, double)>();
}

/// <summary>Pin stub data returned by the Nazca preview script.</summary>
public class NazcaPreviewPin
{
    /// <summary>Pin name (e.g. "a0").</summary>
    public string Name { get; init; } = "";
    /// <summary>Pin X in Nazca space (µm).</summary>
    public double X { get; init; }
    /// <summary>Pin Y in Nazca space (µm).</summary>
    public double Y { get; init; }
    /// <summary>Pin angle in degrees.</summary>
    public double Angle { get; init; }
    /// <summary>Declared waveguide width in µm, or null when the cell does not supply one.</summary>
    public double? Width { get; init; }
    /// <summary>Stub far endpoint X (µm).</summary>
    public double StubX1 { get; init; }
    /// <summary>Stub far endpoint Y (µm).</summary>
    public double StubY1 { get; init; }
}

/// <summary>Result from <see cref="NazcaComponentPreviewService.RenderAsync"/>.</summary>
public class NazcaPreviewResult
{
    /// <summary>True when the script ran successfully.</summary>
    public bool Success { get; init; }
    /// <summary>Error description when <see cref="Success"/> is false.</summary>
    public string? Error { get; init; }
    /// <summary>Nazca bounding-box extents (µm).</summary>
    public double XMin { get; init; }
    /// <inheritdoc cref="XMin"/>
    public double YMin { get; init; }
    /// <inheritdoc cref="XMin"/>
    public double XMax { get; init; }
    /// <inheritdoc cref="XMin"/>
    public double YMax { get; init; }
    /// <summary>GDS polygons (empty when gdstk/gdspy is not installed).</summary>
    public IReadOnlyList<NazcaPreviewPolygon> Polygons { get; init; } = Array.Empty<NazcaPreviewPolygon>();
    /// <summary>
    /// Non-fatal warning from the preview script — typically reports that
    /// gdstk/gdspy is missing so the polygon overlay couldn't be populated.
    /// Surfaces in the editor's status text alongside the success message.
    /// </summary>
    public string? PolygonWarning { get; init; }
    /// <summary>
    /// Real PDK source for the rendered component — the actual Nazca cell
    /// function body via <c>inspect.getsource</c>, or the SiEPIC PCell
    /// Python file content. <c>null</c> when the script could not retrieve it.
    /// </summary>
    public string? Source { get; init; }
    /// <summary>Pin stubs.</summary>
    public IReadOnlyList<NazcaPreviewPin> Pins { get; init; } = Array.Empty<NazcaPreviewPin>();

    /// <summary>Returns a failure result with the given error message.</summary>
    public static NazcaPreviewResult Fail(string error) =>
        new() { Success = false, Error = error };
}

/// <summary>
/// Invokes <c>scripts/render_component_preview.py</c> to render a Nazca component
/// cell and returns bounding-box, polygon and pin data for the PDK Offset Editor overlay.
/// Results are cached by (module, function, parameters) key.
/// </summary>
public class NazcaComponentPreviewService : IPdkPreviewBackend
{
    /// <summary>Default subprocess timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(90);

    private readonly ProcessLaunchFactory _launchFactory;
    private readonly string _pythonExecutable;
    /// <summary>Optional live interpreter selection; resolved for each subprocess launch.</summary>
    public Func<string>? PythonExecutableResolver { get; set; }
    private readonly string _scriptPath;
    private readonly TimeSpan _timeout;
    /// <summary>Shared bounded owner; DI supplies the same cache to both preview backends.</summary>
    public PreviewGeometryCache GeometryCache { get; init; } = new();
    /// <summary>Revision of the loaded PDK/code sources, provided by the composition root.</summary>
    public Func<string>? EnvironmentRevisionResolver { get; set; }
    private readonly object _environmentGate = new();
    private string? _environmentIdentity;

    /// <summary>Stable disk-cache identity, excluding process-local cache generations.</summary>
    public string EnvironmentIdentity => ResolveEnvironment().Identity;

    /// <summary>Discards successes and prevents running renders from repopulating them.</summary>
    public void InvalidateCache() => GeometryCache.Clear();

    bool IPreviewGeometryStore.TryGet(string key, out NazcaPreviewResult? result) => GeometryCache.TryGet(key, out result);
    void IPreviewGeometryStore.Set(string key, NazcaPreviewResult? result, long? expectedGeneration) =>
        GeometryCache.Set(key, result, expectedGeneration);
    void IPreviewGeometryStore.Clear() => GeometryCache.Clear();
    int IPreviewGeometryStore.Count => GeometryCache.Count;
    long IPreviewGeometryStore.Generation => GeometryCache.Generation;

    /// <summary>
    /// Initializes the service.
    /// </summary>
    /// <param name="launchFactory">Factory used to build process start info.</param>
    /// <param name="pythonExecutable">Path to Python 3 executable.</param>
    /// <param name="scriptPath">Absolute path to render_component_preview.py.</param>
    /// <param name="timeout">Optional subprocess timeout.</param>
    public NazcaComponentPreviewService(string pythonExecutable, string scriptPath, TimeSpan? timeout = null, ProcessLaunchFactory? launchFactory = null)
    {
        _launchFactory = launchFactory ?? ProcessLaunchFactory.CreateDefault();
        _pythonExecutable = pythonExecutable ?? throw new ArgumentNullException(nameof(pythonExecutable));
        _scriptPath = scriptPath ?? throw new ArgumentNullException(nameof(scriptPath));
        _timeout = timeout ?? DefaultTimeout;
    }

    /// <summary>
    /// Renders the component preview, using a cached result when available.
    /// Never throws — returns a failure result instead.
    /// </summary>
    public virtual async Task<NazcaPreviewResult> RenderAsync(
        string? moduleName, string nazcaFunction, string? nazcaParameters,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested) return NazcaPreviewResult.Fail("Operation was cancelled.");
        var key = JsonSerializer.Serialize(new[] { moduleName ?? "", nazcaFunction, nazcaParameters ?? "" });
        return await RenderCachedAsync(key,
            python => RunScriptAsync(python, moduleName, nazcaFunction, nazcaParameters, ct));
    }

    /// <summary>
    /// Renders a preview by executing raw, user-supplied Nazca cell code (issue #556).
    /// The code is written to a temporary <c>.py</c> file and passed to the preview
    /// script in <c>--code-file</c> mode, where its <c>component()</c> callable (or a
    /// module-level <c>cell</c> variable) builds the geometry. Results are cached by a
    /// hash of the code. Never throws — returns a failure result instead. The subprocess
    /// timeout/kill guards against syntax errors hanging or infinite loops.
    /// </summary>
    /// <param name="code">Complete Nazca cell code to execute.</param>
    /// <param name="ct">Cancellation token.</param>
    public virtual async Task<NazcaPreviewResult> RenderRawCodeAsync(string code, CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested) return NazcaPreviewResult.Fail("Operation was cancelled.");
        var key = "rawcode|" + ComputeCodeHash(code);
        return await RenderCachedAsync(key, python => RunRawCodeScriptAsync(python, code, ct));
    }

    private (string Identity, string Python) ResolveEnvironment()
    {
        var python = PythonExecutableResolver?.Invoke() ?? _pythonExecutable;
        python = _launchFactory.ResolveExecutable(python) ?? python;
        return (PreviewEnvironmentIdentity.Create(python, _scriptPath, EnvironmentRevisionResolver?.Invoke()), python);
    }

    private async Task<NazcaPreviewResult> RenderCachedAsync(string requestKey,
        Func<string, Task<NazcaPreviewResult>> render)
    {
        try
        {
            var environment = ResolveEnvironment();
            var key = environment.Identity + "|" + requestKey;
            long generation;
            lock (_environmentGate)
            {
                if (_environmentIdentity != environment.Identity)
                {
                    // A first use must not clear another backend's entries in the shared owner.
                    if (_environmentIdentity != null) GeometryCache.Clear();
                    _environmentIdentity = environment.Identity;
                }
                if (GeometryCache.TryGet(key, out var cached) && cached != null) return cached;
                generation = GeometryCache.Generation;
            }
            var result = await render(environment.Python);
            lock (_environmentGate)
            {
                if (result.Success && ResolveEnvironment().Identity == environment.Identity)
                    GeometryCache.Set(key, result, generation);
            }
            return result;
        }
        catch (Exception ex) { return NazcaPreviewResult.Fail($"Unexpected error: {ex.Message}"); }
    }

    private static string ComputeCodeHash(string code)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(code ?? string.Empty));
        return Convert.ToHexString(bytes);
    }

    private async Task<NazcaPreviewResult> RunRawCodeScriptAsync(string python, string code, CancellationToken ct)
    {
        if (!File.Exists(_scriptPath))
            return NazcaPreviewResult.Fail($"Preview script not found: {_scriptPath}");

        var tempFile = Path.Combine(Path.GetTempPath(), $"lunima_rawcode_{Guid.NewGuid():N}.py");
        try
        {
            await File.WriteAllTextAsync(tempFile, code ?? string.Empty, ct);
            return await RunProcessAsync(python,
                new[] { _scriptPath, "--code-file", tempFile }, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return NazcaPreviewResult.Fail("Operation was cancelled.");
        }
        catch (Exception ex)
        {
            return NazcaPreviewResult.Fail($"Unexpected error: {ex.Message}");
        }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); }
            catch { /* best-effort temp cleanup */ }
        }
    }

    private async Task<NazcaPreviewResult> RunScriptAsync(
        string python, string? moduleName, string nazcaFunction, string? nazcaParameters, CancellationToken ct)
    {
        if (!File.Exists(_scriptPath))
            return NazcaPreviewResult.Fail($"Preview script not found: {_scriptPath}");

        var module = string.IsNullOrWhiteSpace(moduleName) ? "demo" : moduleName;
        var args = new List<string> { _scriptPath, module, nazcaFunction };
        if (!string.IsNullOrWhiteSpace(nazcaParameters))
            args.Add(nazcaParameters);
        return await RunProcessAsync(python, args, ct);
    }

    /// <summary>
    /// Shared subprocess plumbing: starts Python on the script with the given
    /// arguments (first element must be the script path), enforces the timeout/kill,
    /// and parses stdout. Construction is delegated to <see cref="_launchFactory"/>
    /// so that WorkingDirectory and augmented PATH are applied consistently.
    /// </summary>
    protected virtual async Task<NazcaPreviewResult> RunProcessAsync(
        string pythonExecutable, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var workingDir = Path.GetDirectoryName(_scriptPath);
            // PYTHONSAFEPATH: stray sibling files next to the script must not shadow
            // stdlib/Nazca modules (see PythonModuleShadowing).
            if (!_launchFactory.TryBuild(pythonExecutable, arguments, workingDir,
                    PythonModuleShadowing.SafePathEnvironment, out var psi, out var launchError))
                return NazcaPreviewResult.Fail($"Could not start Python '{pythonExecutable}': {launchError}");

            var result = await OwnedProcessCapture.RunAsync(psi, _timeout, ct);
            return result.TimedOut
                ? NazcaPreviewResult.Fail($"Preview script timed out after {_timeout.TotalSeconds:F0}s.")
                : ParseOutput(result.Output);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return NazcaPreviewResult.Fail("Operation was cancelled.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return NazcaPreviewResult.Fail($"Could not start Python '{pythonExecutable}': {ex.Message}");
        }
        catch (Exception ex)
        {
            return NazcaPreviewResult.Fail($"Unexpected error: {ex.Message}");
        }
    }

    /// <summary>
    /// Parses the JSON document the Python helper script writes on stdout.
    /// Exposed as <c>internal</c> so unit tests can exercise the JSON path
    /// without spawning a real subprocess (which the CI Linux box may lack).
    /// </summary>
    internal static NazcaPreviewResult ParseOutput(string stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
            return NazcaPreviewResult.Fail("Preview script produced no output.");

        // Nazca writes log lines (e.g. "INFO   : pin2pin drc: True") on stdout
        // through sys.__stdout__, which bypasses Python's contextlib.redirect_stdout
        // in the helper script. Pick the LAST line that parses as JSON instead
        // of trying to parse the whole stdout — that's the result line we wrote.
        var jsonLine = ExtractTrailingJsonLine(stdout);
        if (jsonLine == null)
            return NazcaPreviewResult.Fail(
                $"failed to parse preview output, no JSON object found in stdout: {Truncate(stdout, 200)}");

        try
        {
            // 'using' returns the rented buffer to ArrayPool eagerly; without
            // it Check-All on a 40-component PDK keeps ~40 buffers out of the
            // pool until the next GC pass.
            using var doc = JsonDocument.Parse(jsonLine);
            var root = doc.RootElement;

            if (root.TryGetProperty("success", out var sp) && !sp.GetBoolean())
            {
                var msg = root.TryGetProperty("error", out var ep) ? ep.GetString() : null;
                return NazcaPreviewResult.Fail(msg ?? "Unknown error");
            }

            var bbox = root.GetProperty("bbox");
            return new NazcaPreviewResult
            {
                Success = true,
                XMin = bbox.GetProperty("xmin").GetDouble(),
                YMin = bbox.GetProperty("ymin").GetDouble(),
                XMax = bbox.GetProperty("xmax").GetDouble(),
                YMax = bbox.GetProperty("ymax").GetDouble(),
                Polygons = ParsePolygons(root),
                Pins = ParsePins(root),
                PolygonWarning = root.TryGetProperty("polygon_warning", out var pw)
                    ? pw.GetString() : null,
                Source = root.TryGetProperty("source", out var sourceEl) ? sourceEl.GetString() : null,
            };
        }
        catch (Exception ex)
        {
            return NazcaPreviewResult.Fail($"Failed to parse preview output: {ex.Message}");
        }
    }

    /// <summary>
    /// Walks the stdout from the bottom up and returns the first line that
    /// parses as a JSON object. Nazca's logging chatter ("INFO : ...") never
    /// produces a JSON-shaped line, so the last line that does is our payload.
    /// </summary>
    private static string? ExtractTrailingJsonLine(string stdout)
    {
        var lines = stdout.Split('\n');
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.Length == 0) continue;
            if (!trimmed.StartsWith('{')) continue;
            try
            {
                using var _ = JsonDocument.Parse(trimmed);
                return trimmed;
            }
            catch (JsonException)
            {
                // Not valid JSON — keep looking upwards
            }
        }
        return null;
    }

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..max] + "…";

    private static List<NazcaPreviewPolygon> ParsePolygons(JsonElement root)
    {
        var list = new List<NazcaPreviewPolygon>();
        if (!root.TryGetProperty("polygons", out var arr)) return list;
        foreach (var poly in arr.EnumerateArray())
        {
            var layer = poly.TryGetProperty("layer", out var lp) ? lp.GetInt32() : 0;
            var verts = new List<(double, double)>();
            if (poly.TryGetProperty("vertices", out var va))
                foreach (var v in va.EnumerateArray())
                {
                    var c = v.EnumerateArray().ToArray();
                    if (c.Length >= 2) verts.Add((c[0].GetDouble(), c[1].GetDouble()));
                }
            list.Add(new NazcaPreviewPolygon
            {
                Layer = layer, Vertices = verts,
                CoordinateResolutionUm = poly.TryGetProperty("coordinate_resolution_um", out var grid)
                    ? grid.GetDouble() : 0.001
            });
        }
        return list;
    }

    private static List<NazcaPreviewPin> ParsePins(JsonElement root)
    {
        var list = new List<NazcaPreviewPin>();
        if (!root.TryGetProperty("pins", out var arr)) return list;
        foreach (var p in arr.EnumerateArray())
        {
            list.Add(new NazcaPreviewPin
            {
                Name   = p.TryGetProperty("name",   out var n)  ? n.GetString() ?? "" : "",
                X      = p.TryGetProperty("x",      out var xp) ? xp.GetDouble() : 0,
                Y      = p.TryGetProperty("y",      out var yp) ? yp.GetDouble() : 0,
                Angle  = p.TryGetProperty("angle",  out var ap) ? ap.GetDouble() : 0,
                Width = p.TryGetProperty("width", out var wp) && wp.ValueKind == JsonValueKind.Number
                    && wp.TryGetDouble(out var width)
                    && double.IsFinite(width) && width > 0 ? width : null,
                StubX1 = p.TryGetProperty("stubX1", out var sx) ? sx.GetDouble() : 0,
                StubY1 = p.TryGetProperty("stubY1", out var sy) ? sy.GetDouble() : 0,
            });
        }
        return list;
    }

}
