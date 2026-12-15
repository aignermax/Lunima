using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Import;
using CAP.Avalonia.Services.PinGeometry;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Source;

/// <summary>Runs a short-lived editor session for automation without opening a window.</summary>
public sealed class ComponentSourceWriter(AgentDesignSession session, ComponentGeometryExtractor extractor,
    IUserPdkLibrary store, ISParameterImportCatalog imports, IPdkReader reader,
    CAP.Avalonia.ViewModels.Panels.LeftPanelViewModel library, ComponentSourceDiagnostics diagnostics)
{
    internal ComponentSourceTarget Resolve(System.Text.Json.JsonElement arguments) =>
        ComponentSourceTarget.Resolve(session, arguments, library, store);

    internal async Task<AgentToolResult> WriteAsync(ComponentSourceTarget target, string code, AgentToolContext context)
    {
        var findings = new List<EditorDiagnostic>();
        try
        {
            var result = await WriteCoreAsync(target, code, context, findings);
            context.Commit(() => diagnostics.Set(target, code, !result.IsError,
                result.Content[0].Text!, findings));
            return result.IsError ? result : AgentToolResult.Json(new
            {
                Applied = true, Persistence = target.Instance is null ? "user_pdk_saved" : "design_save_required",
                Source = (target.Instance is not null ? target :
                    ComponentSourceTarget.Resolve(session, System.Text.Json.JsonSerializer.SerializeToElement(
                        new { type = target.Template.Name, pdk = target.Template.PdkSource }))).Describe(diagnostics)
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            context.Commit(() => diagnostics.Set(target, code, false, ex.Message, findings));
            return AgentToolResult.Error(ex.Message);
        }
    }

    private async Task<AgentToolResult> WriteCoreAsync(ComponentSourceTarget target, string code, AgentToolContext context,
        List<EditorDiagnostic> findings)
    {
        context.ThrowIfStopped();
        if (target.Instance is not null)
            return await new InstanceSourceWriter(session, extractor, reader, library).WriteAsync(target, code, context, findings);
        var rows = library.PdkManager.LoadedPdks.Where(p => p.Name == target.Template.PdkSource).ToList();
        if (rows.Count != 1 || rows[0].IsBundled)
            return AgentToolResult.Error("Bundled or ambiguous definition: use the component editor's normal fork path first.");
        if (target.Template.RawCodeBackend is not ("nazca" or "gdsfactory"))
            return AgentToolResult.Error("No explicit source backend is available; configure it in the component editor first.");
        var choices = target.Recovery is { } recovery ? new List<UserPdkInfo> { recovery.Pdk }
            : store.ListCustomPdks().Where(p => p.Name == target.Template.PdkSource).ToList();
        if (choices.Count != 1 || rows[0].FilePath != choices[0].FilePath)
            return AgentToolResult.Error("Definition must belong to one unambiguous managed user PDK.");
        var pdk = choices[0];
        if (target.Recovery is null)
        {
            var stored = reader.LoadFromFileForEditing(pdk.FilePath);
            if (stored.Components.Count(c => c.Name == target.Template.Name) != 1)
                return AgentToolResult.Error("The component definition no longer exists uniquely in its PDK.");
        }
        await using var editor = new NewComponentViewModel(imports, extractor, null, store,
            pdk.Process is null ? [] : [pdk.Process]);
        var loaded = target.Recovery is { } recoveryTarget
            ? editor.LoadForRecovery(recoveryTarget) : editor.LoadForEdit(target.Template, pdk.FilePath);
        if (!loaded) return AgentToolResult.Error(editor.StatusText);
        editor.Saved += (_, _) => library.RegisterSavedCustomComponent(editor.SavedDraft!, pdk.Name, pdk.FilePath);
        editor.Code = code;
        try { await editor.SaveSourceAsync(context, context.CancellationToken); }
        finally { findings.AddRange(editor.Diagnostics); }
        context.ThrowIfStopped();
        if (editor.SavedDraft is null) return AgentToolResult.Error(editor.StatusText);
        if (target.Recovery is not null)
            context.Commit(() =>
            {
                rows[0].Recovery = null;
                rows[0].ComponentCount = library.AllTemplates.Count(t => t.PdkSource == pdk.Name);
            });
        return AgentToolResult.Text(editor.StatusText);
    }
}
