using CAP.Avalonia.ViewModels.Onboarding.LearningJourneys;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.Process;
using CAP_Core.Components.Process;

namespace CAP.Avalonia.ViewModels.Shell;

/// <summary>Sequences new-project confirmation, process choice and optional learning guidance.</summary>
internal sealed class ProjectProcessCoordinator(FileOperationsViewModel files,
    ProcessRoutingContext process, LearningGuidanceController guidance)
{
    /// <summary>Modal picker used when the shell has no in-canvas prompt (tests, legacy hosts).</summary>
    public Func<IReadOnlyList<ProcessGroup>, Task<ActiveProcessSelection?>>? ShowPicker { get; set; }

    /// <summary>
    /// In-canvas process choice. When enabled, a new design opens immediately and asks for its
    /// process with a badge on the die itself; placement onto that die stays closed until the user chooses.
    /// </summary>
    public DieProcessPromptViewModel Prompt { get; } = new();

    /// <summary>True when new designs ask for their process in the canvas instead of a dialog.</summary>
    public bool UseInlinePrompt { get; set; }

    /// <summary>
    /// Applies a confirmed in-canvas choice to the die that waits for it when the chip already
    /// became a real die; false when the die refused it (the design process is then left alone).
    /// </summary>
    public Func<ActiveProcessSelection, bool>? ApplyToDie { get; set; }

    public string? PreselectedPdkName { get; private set; }

    /// <summary>True while this coordinator's own New clears the canvas (its ProjectOpened is expected).</summary>
    public bool IsCreatingNewProject { get; private set; }

    public async Task NewProjectAsync(string? pdkName = null)
    {
        PreselectedPdkName = pdkName;
        guidance.ChoosingNewProjectProcess = true;
        var awaitingInlineChoice = false;
        try
        {
            // Cancellation must be explicit: an already-empty canvas is not proof that New succeeded.
            IsCreatingNewProject = true;
            bool created;
            try { created = await files.TryNewProjectAsync(); }
            finally { IsCreatingNewProject = false; }
            if (!created) return;
            if (UseInlinePrompt)
            {
                OpenInline(pdkName, afterNewProject: true);
                awaitingInlineChoice = true;
                return;
            }
            await PickAsync();
        }
        finally
        {
            // A card from an earlier New may still be open (e.g. this New's save prompt was cancelled).
            if (!awaitingInlineChoice && !Prompt.IsOpen) guidance.ChoosingNewProjectProcess = false;
            PreselectedPdkName = null;
        }
        guidance.AfterNewProject();
    }

    public Task PromptInitiallyAsync()
    {
        if (guidance.ChoosingNewProjectProcess || guidance.IsPreparing || files.ActiveProcess != null)
            return Task.CompletedTask;
        if (!UseInlinePrompt) return PickAsync();
        OpenInline(pdkName: null, afterNewProject: false);
        return Task.CompletedTask;
    }

    /// <summary>Closes a pending in-canvas choice, e.g. because another design was opened.</summary>
    public void CancelPendingChoice()
    {
        if (!Prompt.IsOpen) return;
        Prompt.Close();
        guidance.ChoosingNewProjectProcess = false;
    }

    /// <summary>
    /// Reopens a withdrawn in-canvas choice (e.g. undo brought the waiting die back without a
    /// process) without touching the design; false when the design has a process by now.
    /// </summary>
    public bool TryResumeChoice()
    {
        if (Prompt.IsOpen || files.ActiveProcess != null) return false;
        OpenChoice(pdkName: null, afterNewProject: false);
        return true;
    }

    private void OpenInline(string? pdkName, bool afterNewProject)
    {
        // The fresh design has no process until the user picks one; the prompt keeps placement closed.
        files.SetActiveProcess(null, markDirty: false);
        OpenChoice(pdkName, afterNewProject);
    }

    private void OpenChoice(string? pdkName, bool afterNewProject)
    {
        Prompt.Open(process.BuildCatalog(), pdkName, selected =>
        {
            // The die refused the process: ask again, the design stays without one.
            if (ApplyToDie?.Invoke(selected) == false)
            {
                OpenChoice(pdkName, afterNewProject);
                return;
            }
            files.SetActiveProcess(selected, markDirty: false);
            if (!afterNewProject) return;
            guidance.ChoosingNewProjectProcess = false;
            guidance.AfterNewProject();
        });
    }

    private async Task PickAsync()
    {
        if (ShowPicker == null) return;
        var selected = await ShowPicker(process.BuildCatalog());
        // Choosing the baseline of a fresh design must not create a spurious save prompt.
        files.SetActiveProcess(selected ?? ActiveProcessSelection.Playground(), markDirty: false);
    }
}
