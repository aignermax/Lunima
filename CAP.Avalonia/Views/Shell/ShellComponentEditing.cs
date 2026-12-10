using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Components.Core;

namespace CAP.Avalonia.Views.Shell;

/// <summary>Shared routing for the shell's component edit and delete entry points.</summary>
internal static class ShellComponentEditing
{
    /// <summary>
    /// Shared routing for both component context-menu entry points (canvas and hierarchy): an
    /// editable PDK template opens the unified "Edit Component" editor via the same command as the
    /// library's ✏ button, so fork-on-edit and window dedup apply automatically; otherwise
    /// (ComponentGroups, template-less legacy instances) falls back to the per-instance Component
    /// Settings dialog instead of a misleading error.
    /// </summary>
    public static void OpenEditorOrSettings(ComponentViewModel? compVm, Component component, MainViewModel vm,
        ComponentSettingsWindowHost? settingsWindows)
    {
        var template = compVm is null
            ? null
            : CanvasComponentTemplateResolver.ResolveEditable(
                compVm, vm.LeftPanel.AllTemplates,
                vm.CanvasInteraction.PlacementContext.ResolveComponentPdkSource,
                vm.LeftPanel.CanEditTemplate);
        if (template is not null)
        {
            vm.LeftPanel.EditCustomComponentCommand.Execute(template);
            return;
        }

        settingsWindows?.Show(component.Identifier, component.HumanReadableName ?? component.Identifier, component);
    }

    /// <summary>
    /// Confirms, then moves a custom component out of its user PDK file into <c>.trash</c> (backing
    /// up the pre-edit file) and out of the library. On a fork of a bundled PDK, a component the
    /// built-in original also has is reverted to the foundry definition instead. Placed components
    /// on the canvas are never touched (Design Checks flag any resulting conflict).
    /// </summary>
    public static async Task ConfirmAndDeleteTemplateAsync(ComponentTemplate template, MainViewModel vm)
    {
        if (!vm.LeftPanel.CanDeleteTemplate(template))
            return;

        var isRevertToBundled = vm.LeftPanel.IsComponentRevertToBundled(template);
        var prompt = isRevertToBundled
            ? $"Remove your customized copy of '{template.Name}' and restore the built-in original?\n\n"
              + "A full backup of your customized PDK file is saved to user-pdks/.trash first. "
              + "Placed instances on the canvas are kept."
            : $"Move component '{template.Name}' to trash?\n\n"
              + "The PDK file is rewritten without this component; a full pre-edit backup "
              + "(including any hand-added JSON comments, which the rewrite does not preserve) is "
              + "saved to user-pdks/.trash first. Placed instances on the canvas are kept.";
        var choice = await new MessageBoxService().ShowChoicePromptAsync(
            prompt, "Delete Component?", new[] { "Cancel", isRevertToBundled ? "Restore Original" : "Move to Trash" });
        if (choice != 1)
            return;

        vm.LeftPanel.RemoveCustomComponentCommand.Execute(template);
    }
}
