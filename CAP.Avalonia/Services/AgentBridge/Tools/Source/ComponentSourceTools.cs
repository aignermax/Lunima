using System.Text.Json;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Source;

/// <summary>Reads stored component source without executing it.</summary>
public sealed class GetComponentSourceTool(AgentDesignSession session, ComponentSourceDiagnostics diagnostics,
    CAP.Avalonia.ViewModels.Panels.LeftPanelViewModel library,
    CAP_DataAccess.Components.AddCustomComponent.IUserPdkLibrary store) : IAgentBridgeTool
{
    /// <inheritdoc/>
    public string Name => "get_component_source";
    /// <inheritdoc/>
    public string Description => "Read stored Nazca/gdsfactory source, backend and pins including widths. " +
        "Includes the last attempt's diagnostics.findings (pin_name, is_error severity, message, optional source line). " +
        "Select an instance id or library type and optional pdk. Missing source is explicit; reads never execute Python.";
    /// <inheritdoc/>
    public object InputSchema => ComponentSourceSchema.Create(false);
    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) =>
        Task.FromResult(AgentToolResult.Json(ComponentSourceTarget.Resolve(session, arguments, library, store).Describe(diagnostics)));
}

/// <summary>Updates source through editor validation and guarded persistence.</summary>
public sealed class SetComponentSourceTool(AgentDesignSession session, ComponentSourceWriter writer) : IAgentBridgeTool
{
    /// <inheritdoc/>
    public string Name => "set_component_source";
    /// <inheritdoc/>
    public string Description => "Replace user component source and run the editor preview/save validation. " +
        "Use type and optional pdk for a definition, id for an undoable instance override. " +
        "Returns editor pin findings in source.diagnostics.findings; findings do not change editor save/FDTD policy. " +
        "Bundled definitions require the normal editor fork path. Existing bridge authorization applies.";
    /// <inheritdoc/>
    public object InputSchema => ComponentSourceSchema.Create(true);
    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments) =>
        Task.FromResult(AgentToolResult.Error("Source writes require an admitted bridge call."));
    /// <inheritdoc/>
    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, AgentToolContext context)
    {
        var target = writer.Resolve(arguments);
        var code = ComponentSourceTarget.Read(arguments, "code")
            ?? throw new ArgumentException("code is required.");
        return writer.WriteAsync(target, code, context);
    }
}

internal static class ComponentSourceSchema
{
    public static object Create(bool write)
    {
        var properties = new Dictionary<string, object>
        {
            ["id"] = new { type = "string", description = "Unique top-level instance id." },
            ["type"] = new { type = "string", description = "Library component name." },
            ["pdk"] = new { type = "string", description = "Disambiguates library type." }
        };
        if (write) properties["code"] = new { type = "string", description = "Complete replacement source; backend is preserved." };
        return new { type = "object", properties, required = write ? new[] { "code" } : Array.Empty<string>(),
            additionalProperties = false };
    }
}
