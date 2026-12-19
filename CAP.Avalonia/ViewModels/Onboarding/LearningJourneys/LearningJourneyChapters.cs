using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Onboarding.FirstStepsTutorial;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.Shell;
using CAP.Avalonia.ViewModels.Workspaces;

namespace CAP.Avalonia.ViewModels.Onboarding.LearningJourneys;

/// <summary>Owns the chapter engines and their attachment to the editor's actual panels.</summary>
public sealed class LearningJourneyChapters(
    TutorialViewModel tutorial,
    ConnectChipletsTourViewModel chiplets)
{
    public TutorialViewModel Tutorial { get; } = tutorial;
    public ConnectChipletsTourViewModel Chiplets { get; } = chiplets;

    public static LearningJourneyChapters Create(DesignCanvasViewModel canvas, RightPanelViewModel right,
        BottomPanelViewModel bottom, CommandManager commands) => new(
            new TutorialViewModel(canvas),
            new ConnectChipletsTourViewModel(canvas, right.DesignValidation, bottom.Analysis, commands));

    public void Attach(CanvasInteractionViewModel interaction, LeftPanelViewModel library,
        WorkspaceViewModel workspace, LeftRailViewModel rail)
    {
        Tutorial.AttachInteraction(interaction, library.FilteredTemplates);
        Tutorial.AttachWorkspace(workspace);
        Chiplets.AttachVisualContext(workspace, rail);
    }

    public void Stop()
    {
        Tutorial.Skip();
        Chiplets.Skip();
    }

    public void Detach() => Stop();
}
