using System.Text.Json;
using CAP.Avalonia.Services.AgentBridge.Tools.Author;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Source;

internal sealed record ComponentSourceTarget(ComponentTemplate Template, ComponentViewModel? Instance,
    PdkComponentRecovery? Recovery = null)
{
    public static ComponentSourceTarget Resolve(AgentDesignSession session, JsonElement arguments,
        LeftPanelViewModel? library = null, IUserPdkLibrary? store = null)
    {
        var id = Read(arguments, "id");
        var type = Read(arguments, "type");
        var pdk = Read(arguments, "pdk");
        if ((id is null) == (type is null) || (id is not null && pdk is not null))
            throw new ArgumentException("Pass exactly one selector: id, or type with optional pdk.");
        if (id is not null && session.Canvas.Components.Count(c =>
                string.Equals(c.Component.Identifier, id, StringComparison.OrdinalIgnoreCase)) > 1)
            throw new ArgumentException($"Ambiguous instance identifier '{id}'; use its component GUID.");
        var instance = id is null ? null : session.FindComponent(id)
            ?? throw new ArgumentException($"No unique top-level component '{id}'.");
        var recoveries = library?.PdkManager.LoadedPdks
            .Where(row => row.HasRecovery && !row.IsBundled && row.FilePath is not null
                && (pdk is null || string.Equals(row.Name, pdk, StringComparison.OrdinalIgnoreCase)))
            .Select(row => store?.GetComponentRecovery(row.FilePath!))
            .OfType<PdkComponentRecovery>()
            .Select(recovery => new ComponentSourceTarget(PdkTemplateConverter.ConvertToTemplate(
                recovery.Component, recovery.Pdk.Name, null, process: recovery.Pdk.Process), null, recovery))
            .ToList() ?? [];
        var template = TemplateLookup.Find(session.Templates.Concat(recoveries.Select(r => r.Template)).ToList(),
            instance?.TemplateName ?? type, instance?.TemplatePdkSource ?? pdk, out var error);
        if (template is null) throw new ArgumentException(error);
        return new ComponentSourceTarget(template, instance, recoveries.FirstOrDefault(r => r.Template == template)?.Recovery);
    }

    public static string? Read(JsonElement arguments, string name)
    {
        if (!arguments.TryGetProperty(name, out var value)) return null;
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new ArgumentException($"{name} must be a non-empty string.");
        return value.GetString();
    }

    public object Describe(ComponentSourceDiagnostics? diagnostics = null) => new
    {
        Id = Instance?.Component.Identifier,
        Type = Template.Name,
        Pdk = Template.PdkSource,
        SourceScope = Instance?.Component.SourceOverride is null ? "definition" : "instance_override",
        SourceAvailable = !string.IsNullOrEmpty(Instance?.Component.SourceOverride?.Code ?? Template.RawCode),
        Code = Instance?.Component.SourceOverride?.Code ?? Template.RawCode,
        Backend = Instance?.Component.SourceOverride?.Backend ?? Template.RawCodeBackend,
        Pins = Instance is null ? Template.PinDefinitions.Select(p => (object)new
        {
            p.Name, XUm = p.OffsetX, YUm = p.OffsetY, p.AngleDegrees,
            WidthUm = p.WaveguideWidthMicrometers, p.Layer
        }) : Instance.Component.PhysicalPins.Select(p => (object)new
        {
            p.Name, XUm = p.OffsetXMicrometers, YUm = p.OffsetYMicrometers, p.AngleDegrees,
            WidthUm = p.WaveguideWidthMicrometers, p.Layer
        }),
        Diagnostics = diagnostics?.Get(this),
        PinDiagnostics = Recovery?.Failures ?? [],
        DiagnosticsAvailable = diagnostics?.Get(this) is not null || Recovery?.Failures.Count > 0
    };
}
