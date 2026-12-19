using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.Feedback.Services;

/// <summary>Privacy: nothing beyond the text is captured or sent unless its box is ticked.</summary>
public class FeedbackReportAssemblerTests
{
    [Fact]
    public async Task NothingTicked_CapturesNothing_AndSendsOnlyTheText()
    {
        var main = MainViewModelTestHelper.CreateMainViewModel();
        main.Canvas.AddComponent(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        var kit = new FeedbackTestKit(() => main);
        kit.Console.LogError("secret log line");

        var assembly = await kit.Assembler.AssembleAsync(Guid.NewGuid(), new FeedbackChoices(FeedbackCategory.Bug, "only text"), default);
        var payload = FeedbackPayloadBuilder.Build(assembly.Report);

        kit.MainReads.ShouldBe(0, "the design must not even be looked at");
        assembly.Report.Diagnostics.ShouldBeNull();
        assembly.Report.Attachments.ShouldBeEmpty();
        payload.Body.ShouldNotContain("secret log line");
        payload.Body.ShouldNotContain("components");
        payload.Body.ShouldNotContain("TestOS");
        assembly.Failures.ShouldBeEmpty();
    }

    [Fact]
    public async Task DiagnosticsOnly_AddsDiagnostics_ButNoFiles()
    {
        var main = MainViewModelTestHelper.CreateMainViewModel();
        main.Canvas.AddComponent(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        var kit = new FeedbackTestKit(() => main);
        kit.Console.LogError("visible log line");

        var assembly = await kit.Assembler.AssembleAsync(Guid.NewGuid(),
            new FeedbackChoices(FeedbackCategory.Bug, "text", Diagnostics: true), default);

        assembly.Report.Attachments.ShouldBeEmpty();
        var diagnostics = assembly.Report.Diagnostics.ShouldNotBeNull();
        diagnostics.AppVersion.ShouldBe("9.9.9-test");
        diagnostics.OperatingSystem.ShouldBe("TestOS 1");
        diagnostics.DesignSummary[0].ShouldStartWith("Design: 1 components, 0 connections");
        diagnostics.LogLines.ShouldContain(line => line.Contains("ERROR visible log line"));
    }

    [Fact]
    public async Task DesignTicked_AttachesTheDesign_OnlyThat()
    {
        var main = MainViewModelTestHelper.CreateMainViewModel();
        main.Canvas.AddComponent(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        var kit = new FeedbackTestKit(() => main);

        var assembly = await kit.Assembler.AssembleAsync(Guid.NewGuid(),
            new FeedbackChoices(FeedbackCategory.Bug, "text", Design: true), default);

        assembly.Report.Diagnostics.ShouldBeNull();
        assembly.Report.Screenshot.ShouldBeNull();
        assembly.Report.Design.ShouldNotBeNull().FileName.ShouldBe(FeedbackDesignSnapshot.FileName);
    }

    [Fact]
    public async Task FailedCapture_IsReported_AndTheRestOfTheReportIsKept()
    {
        var kit = new FeedbackTestKit(() => null);

        var assembly = await kit.Assembler.AssembleAsync(Guid.NewGuid(),
            new FeedbackChoices(FeedbackCategory.Bug, "text", Diagnostics: true, Screenshot: true, Design: true), default);

        assembly.Failures.Keys.ShouldBe([FeedbackPart.Screenshot, FeedbackPart.Design], ignoreOrder: true);
        assembly.Report.Diagnostics.ShouldNotBeNull();
        assembly.Report.Attachments.ShouldBeEmpty();
        assembly.Report.Text.ShouldBe("text");
    }

    [Fact]
    public async Task Cancellation_IsNotSwallowed()
    {
        var main = MainViewModelTestHelper.CreateMainViewModel();
        var kit = new FeedbackTestKit(() => main);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Should.ThrowAsync<OperationCanceledException>(() => kit.Assembler.AssembleAsync(Guid.NewGuid(),
            new FeedbackChoices(FeedbackCategory.Bug, "text", Screenshot: true), cancelled.Token));
    }
}
