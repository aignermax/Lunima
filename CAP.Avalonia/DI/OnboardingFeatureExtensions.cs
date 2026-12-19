using CAP.Avalonia.ViewModels.Onboarding.FirstStepsTutorial;
using Microsoft.Extensions.DependencyInjection;

namespace CAP.Avalonia.DI;

/// <summary>
/// Registers the onboarding feature: the guided first-steps tour started from
/// the Home screen's "Learn Lunima" card (issue #1080, slice 1 of #769).
/// </summary>
internal static class OnboardingFeatureExtensions
{
    /// <summary>Adds the guided tours as singletons: the first-steps tour over the shared canvas and the 'Connect two chiplets' tour.</summary>
    public static IServiceCollection AddOnboardingFeature(this IServiceCollection services)
    {
        services.AddSingleton<TutorialViewModel>();
        // The chiplet tour observes the canvas, the Design Checks the window shows
        // and the shared undo history (its helper move is undoable).
        services.AddSingleton(sp => new ConnectChipletsTourViewModel(
            sp.GetRequiredService<ViewModels.Canvas.DesignCanvasViewModel>(),
            sp.GetRequiredService<ViewModels.Panels.RightPanelViewModel>().DesignValidation,
            sp.GetRequiredService<ViewModels.Panels.BottomPanelViewModel>().Analysis,
            sp.GetRequiredService<Commands.CommandManager>()));
        services.AddSingleton<ViewModels.Onboarding.LearningJourneys.LearningJourneyChapters>();

        return services;
    }
}
