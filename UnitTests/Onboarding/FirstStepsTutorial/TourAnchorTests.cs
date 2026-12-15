using Avalonia;
using CAP.Avalonia.Controls.TourAnchor;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Onboarding.FirstStepsTutorial;
using Shouldly;

namespace UnitTests.Onboarding.FirstStepsTutorial;

/// <summary>
/// Tests for the anchored guided-tour overlay (issue #1167): the card-placement
/// geometry helper and the per-step anchor targets both tours expose, so every
/// actionable step spotlights a real named control instead of only describing it.
/// </summary>
public class TourAnchorTests
{
    private static readonly Size Viewport = new(1200, 800);
    private static readonly Size Card = new(340, 160);

    [Fact]
    public void Place_NoTarget_FallsBackToBottomCenter()
    {
        var pos = TourCardPlacement.Place(Viewport, default, Card, out var side);

        side.ShouldBe(TourCardSide.FloatingBottomCenter);
        pos.X.ShouldBe((Viewport.Width - Card.Width) / 2);
        pos.Y.ShouldBeLessThan(Viewport.Height - Card.Height);
    }

    [Fact]
    public void Place_TargetMidScreen_CardGoesBelow()
    {
        var target = new Rect(400, 300, 100, 40);

        var pos = TourCardPlacement.Place(Viewport, target, Card, out var side);

        side.ShouldBe(TourCardSide.Bottom);
        pos.Y.ShouldBe(target.Bottom + TourCardPlacement.CardGap);
        pos.X.ShouldBe(target.Center.X - Card.Width / 2);
    }

    [Fact]
    public void Place_TargetNearBottom_CardGoesAbove()
    {
        var target = new Rect(400, 720, 100, 40);

        var pos = TourCardPlacement.Place(Viewport, target, Card, out var side);

        side.ShouldBe(TourCardSide.Top);
        pos.Y.ShouldBe(target.Top - TourCardPlacement.CardGap - Card.Height);
    }

    [Fact]
    public void Place_TargetFillsHeight_CardGoesRight()
    {
        // Tall target: no room below or above, room on the right.
        var target = new Rect(100, 20, 200, 760);

        var pos = TourCardPlacement.Place(Viewport, target, Card, out var side);

        side.ShouldBe(TourCardSide.Right);
        pos.X.ShouldBe(target.Right + TourCardPlacement.CardGap);
    }

    [Fact]
    public void Place_TargetAtRightEdge_CardGoesLeft()
    {
        var target = new Rect(1000, 20, 180, 760);

        var pos = TourCardPlacement.Place(Viewport, target, Card, out var side);

        side.ShouldBe(TourCardSide.Left);
        pos.X.ShouldBe(target.Left - TourCardPlacement.CardGap - Card.Width);
    }

    [Fact]
    public void Place_TargetNearRightEdge_CardStaysInsideViewport()
    {
        var target = new Rect(900, 300, 100, 40);

        var pos = TourCardPlacement.Place(Viewport, target, Card, out _);

        (pos.X + Card.Width).ShouldBeLessThanOrEqualTo(Viewport.Width - TourCardPlacement.ViewportMargin);
        pos.X.ShouldBeGreaterThanOrEqualTo(TourCardPlacement.ViewportMargin);
    }

    [Fact]
    public void LearnTour_EveryStep_AnchorsToANamedControl()
    {
        var tutorial = new TutorialViewModel(new DesignCanvasViewModel());

        tutorial.Steps.ShouldAllBe(s => !string.IsNullOrEmpty(s.TargetName));
    }

    [Fact]
    public void LearnTour_StepTargets_MatchTheControlsTheStepTextNames()
    {
        var tutorial = new TutorialViewModel(new DesignCanvasViewModel());

        tutorial.Steps[0].TargetName.ShouldBe("ComponentLibraryList");
        tutorial.Steps[1].TargetName.ShouldBe("DesignCanvasControl");
        tutorial.Steps[2].TargetName.ShouldBe("ComponentLibraryList");
        tutorial.Steps[3].TargetName.ShouldBe("DesignCanvasControl");
        tutorial.Steps[4].TargetName.ShouldBe("ConnectModeButton");
        tutorial.Steps[5].TargetName.ShouldBe("DesignCanvasControl");
        tutorial.Steps[6].TargetName.ShouldBe("OpticsWorkspaceButton");
        tutorial.Steps[7].TargetName.ShouldBe("RunSimulationButton");
    }

    [Fact]
    public void LearnTour_MissingLibraryCandidate_DoesNotPointAtAnUnrelatedControl()
    {
        var canvas = new DesignCanvasViewModel();
        var tutorial = new TutorialViewModel(canvas);
        tutorial.Start();

        tutorial.CurrentTargetName.ShouldBeNull();

        canvas.AddComponent(TestComponentFactory.CreateStraightWaveGuide());

        tutorial.CurrentTargetName.ShouldBeNull();
    }

    [Fact]
    public void ConnectChipletsTour_ActionSteps_AnchorToTheirControls_ClosingStepFloats()
    {
        var steps = ConnectChipletsTourSteps();

        steps[0].TargetName.ShouldBe("DesignCanvasControl");
        steps[1].TargetName.ShouldBe("RunSimulationButton");
        steps[2].TargetName.ShouldBe("DesignCanvasControl");
        steps[3].TargetName.ShouldBe("DesignChecksRunButton");
        steps[4].TargetName.ShouldBe("AlignChipletButton");
        steps[5].TargetName.ShouldBeNull("the closing words have no control to click");
    }

    private static IReadOnlyList<TutorialStep> ConnectChipletsTourSteps() =>
        new ConnectChipletsTourViewModel(
            new DesignCanvasViewModel(),
            new CAP.Avalonia.ViewModels.Diagnostics.DesignValidationViewModel(),
            MakeDock(),
            new CAP.Avalonia.Commands.CommandManager()).Steps;

    private static CAP.Avalonia.ViewModels.Panels.AnalysisDockViewModel MakeDock() =>
        new(new CAP.Avalonia.ViewModels.Analysis.TimeDomainViewModel(),
            new CAP.Avalonia.ViewModels.Analysis.EyeDiagram.EyeDiagramViewModel(),
            new CAP.Avalonia.ViewModels.Analysis.WavelengthSpectrum.WavelengthSpectrumViewModel(new CAP_Core.Analysis.MeasuredSpectrum.MeasuredSpectrumFileSource()),
            new CAP.Avalonia.ViewModels.Analysis.AnalysisOutput.AnalysisOutputPanelViewModel(),
            new CAP.Avalonia.ViewModels.Analysis.MonteCarloAnalysis.MonteCarloViewModel(),
            new CAP.Avalonia.ViewModels.Analysis.CircuitOptimization.CircuitOptimizationViewModel(
                new CAP.Avalonia.Commands.CommandManager()));
}
