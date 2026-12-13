using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd.PinGeometry;

namespace CAP.Avalonia.Services.PinGeometry;

/// <summary>A display message and optional one-based source line.</summary>
public sealed record EditorDiagnostic(string Message, int? Line, bool IsError)
{
    /// <summary>Pin identity when the finding concerns a preview port.</summary>
    public string? PinName { get; init; }

    /// <summary>Builds editor diagnostics from the completed raw preview.</summary>
    public static IReadOnlyList<EditorDiagnostic> FromPreview(string code, NazcaPreviewResult preview)
    {
        if (!preview.Success)
            return [new(preview.Error ?? "", PythonDiagnosticLocation.TracebackLine(code, preview.Error ?? ""), true)];
        return PreviewPinGeometry.Check(preview).Select(d => new EditorDiagnostic(
            PinDiagnosticText.Format(d), PythonDiagnosticLocation.PinLine(code, d.PinName), d.IsError)
            { PinName = d.PinName }).ToArray();
    }
}
