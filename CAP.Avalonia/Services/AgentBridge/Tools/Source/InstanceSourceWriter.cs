using CAP.Avalonia.Services.AddCustomComponent;
using CAP_Core.Components.Core;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP.Avalonia.Services.PinGeometry;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Source;

internal sealed class InstanceSourceWriter(AgentDesignSession session, ComponentGeometryExtractor extractor,
    IPdkReader reader, CAP.Avalonia.ViewModels.Panels.LeftPanelViewModel library)
{
    public async Task<AgentToolResult> WriteAsync(ComponentSourceTarget target, string code, AgentToolContext context,
        List<EditorDiagnostic> findings)
    {
        var view = target.Instance!;
        var component = view.Component;
        if (component.IsLocked || component is ComponentGroup)
            return AgentToolResult.Error("Source updates require an unlocked leaf component.");
        if (component.RotationDegrees != 0 || component.IsMirroredHorizontally)
            return AgentToolResult.Error("Restore the instance's unrotated, unmirrored pose before editing source.");
        var backend = component.SourceOverride?.Backend ?? target.Template.RawCodeBackend;
        if (backend is not ("nazca" or "gdsfactory"))
            return AgentToolResult.Error("No explicit source backend is available for this instance.");
        await using var operation = new AgentDocumentOperation(session.Canvas, context);
        var reference = GeometryReference.RawCode(backend == "nazca" ? GeometryBackend.Nazca : GeometryBackend.GdsFactory, code);
        var preview = await extractor.ExtractAsync(reference, context.CancellationToken);
        findings.AddRange(await Task.Run(() => EditorDiagnostic.FromPreview(code, preview.Raw), context.CancellationToken));
        operation.EnsureCurrent();
        if (!preview.Success) return AgentToolResult.Error(preview.Error ?? "Preview failed.");
        var draft = CustomComponentDraftFactory.Build(target.Template.Name, reference, preview, null, code, backend);
        var process = library.GetLoadedPdkDrafts().SingleOrDefault(p => p.Name == target.Template.PdkSource);
        reader.ValidateForEditing(new PdkDraft
            { Name = target.Template.PdkSource, Process = process?.Process,
                ProcessAgnostic = process?.ProcessAgnostic ?? false, Components = [draft] });
        if (!component.PhysicalPins.Select(p => p.Name).Order().SequenceEqual(preview.Pins.Select(p => p.Name).Order()))
            return AgentToolResult.Error("Instance source must preserve pin names; edit the definition to change ports.");
        if (!session.Canvas.CanPlaceComponent(view.X, view.Y, preview.WidthUm, preview.HeightUm, view))
            return AgentToolResult.Error("The corrected footprint would collide or leave the chip.");
        var source = new ComponentSource(code, backend, preview.WidthUm, preview.HeightUm,
            preview.Pins.Select(p =>
            {
                var existing = component.PhysicalPins.Single(pin => pin.Name == p.Name);
                return new ComponentSourcePin(p.Name, p.OffsetXMicrometers, p.OffsetYMicrometers,
                    p.AngleDegrees, p.WaveguideWidthMicrometers, p.Layer,
                    existing.LogicalPin?.MatterType ?? MatterType.Light,
                    existing.LogicalPin?.Polarization ?? PolarizationKind.TE, existing.PortType);
            }).ToArray());
        operation.Commit(() =>
        {
            ComponentSourcePreviewTrust.Authorize(source);
            session.Commands.ExecuteCommand(new SetInstanceSourceCommand(session.Canvas, view, source));
        });
        await operation.RouteAsync();
        return AgentToolResult.Text(("Preview and process/pin validation succeeded. Geometry-dependent S-matrices were cleared.\n"
            + preview.Raw.PolygonWarning).TrimEnd());
    }
}
