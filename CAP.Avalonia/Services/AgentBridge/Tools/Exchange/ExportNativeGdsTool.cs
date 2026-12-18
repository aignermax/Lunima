using System.Text.Json;
using CAP.Avalonia.Services.NativeGdsExport;
using CAP_Core.Routing.InterconnectRouting;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Exchange;

/// <summary>
/// <c>export_gds_native</c>: the experimental native GDS export without dialogs — writes GDSII
/// straight from the design model in C#, no Python or Nazca. Reports placeholder components
/// (no GDS available), embedded imported cells, skipped routes and warnings.
/// </summary>
public sealed class ExportNativeGdsTool : IAgentBridgeTool
{
    private const string GdsExtension = ".gds";

    private readonly AgentDesignSession _session;
    private readonly NativeGdsExportService _service;
    private readonly SimpleNazcaExporter _nazcaExporter;

    /// <summary>Creates the tool.</summary>
    public ExportNativeGdsTool(AgentDesignSession session, NativeGdsExportService service, SimpleNazcaExporter nazcaExporter)
    {
        _session = session;
        _service = service;
        _nazcaExporter = nazcaExporter;
    }

    /// <inheritdoc/>
    public string Name => "export_gds_native";

    /// <inheritdoc/>
    public string Description =>
        "Experimental: write the layout as GDSII directly from the design (no Python/Nazca needed). Same coordinates " +
        "and units as export_gds (µm, 1 nm grid). Components with imported GDS are embedded; others become placeholder " +
        "boxes with pin labels. Returns the path, counts, placeholder components, skipped routes and warnings.";

    /// <inheritdoc/>
    public object InputSchema => new
    {
        type = "object",
        properties = new
        {
            path = new { type = "string", description = "Output path ending in .gds." },
        },
        required = new[] { "path" },
    };

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) => ExecuteCoreAsync(arguments, null);

    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context) => ExecuteCoreAsync(arguments, context);

    private async Task<AgentToolResult> ExecuteCoreAsync(JsonElement arguments, AgentToolContext? context)
    {
        if (_session.Canvas.Components.Count == 0)
            return AgentToolResult.Error("The design is empty.");
        var path = ToolArguments.GetString(arguments, "path");
        if (path == null || !path.EndsWith(GdsExtension, StringComparison.OrdinalIgnoreCase))
            return AgentToolResult.Error("Pass path ending in .gds (e.g. /tmp/chip.gds).");

        // The catalog runs ExecuteAsync on the UI thread, so the capture below reads the live
        // design there; the build after the first await only sees the immutable snapshot.
        var snapshot = NativeGdsSnapshotFactory.Capture(
            _session.Canvas, _session.Templates,
            _nazcaExporter.SettingsSource?.Invoke() ?? new InterconnectSettings(),
            _session.FileOperations?.MetalRoutingSpecProvider?.Invoke(),
            _session.FileOperations?.WaveguideCoreLayerProvider?.Invoke());
        var result = await _service.ExportAsync(snapshot, Path.GetFullPath(path), context?.CancellationToken ?? default);
        var report = result.Report;
        return AgentToolResult.Json(new
        {
            GdsPath = result.Path,
            Bytes = result.ByteCount,
            Cells = report.CellCount,
            Components = report.ComponentCount,
            RoutePolygons = report.RoutePolygonCount,
            PlaceholderComponents = report.PlaceholderComponents.ToList(),
            EmbeddedComponents = report.EmbeddedComponents.ToList(),
            SkippedConnections = report.SkippedConnections,
            Warnings = report.Warnings,
        });
    }
}
