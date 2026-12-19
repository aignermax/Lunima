using System.Text;
using CAP_Core.Feedback;
using CAP_DataAccess.Persistence.NativeDesign;
using CAP.Avalonia.Services.Feedback;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.Feedback.Services;

/// <summary>Diagnostics and design copy: bounded, file-name free, and leaving the user's design untouched.</summary>
public class FeedbackCaptureTests
{
    [Fact]
    public void LogTail_KeepsTheLastLines_AndCapsLongMessages()
    {
        var kit = new FeedbackTestKit();
        for (var index = 0; index < 30; index++)
            kit.Console.LogInfo($"line {index}");
        kit.Console.LogError(new string('x', 1000) + "\nsecond line");

        var diagnostics = kit.Diagnostics.Collect();

        diagnostics.LogLines.Count.ShouldBe(FeedbackLimits.MaxLogLines);
        diagnostics.LogLines[0].ShouldEndWith("line 11");
        diagnostics.LogLines[^1].Length.ShouldBeLessThan(FeedbackLimits.MaxLogLineCharacters + 30);
        diagnostics.LogLines[^1].ShouldNotContain("\n");
        diagnostics.LogTruncated.ShouldBeTrue();
    }

    [Fact]
    public void LogLines_LoseFoldersAndTheUserName()
    {
        var console = new CAP_Core.ErrorConsoleService();
        console.LogError(@"Failed to save preferences to C:\Users\Jane Doe\AppData\Roaming\Lunima\user-preferences.json: denied");
        console.LogWarning("Python not found at /home/jdoe/.venv/bin/python3");
        var collector = new FeedbackDiagnosticsCollector(console, new FeedbackEnvironment("1", "x"), () => null,
            new CAP_Core.Feedback.FeedbackPathRedactor([@"C:\Users\Jane Doe", "/home/jdoe"], "jdoe"));

        var lines = collector.Collect().LogLines;

        lines[0].ShouldEndWith("Failed to save preferences to <path>/user-preferences.json: denied");
        lines[1].ShouldEndWith("Python not found at <path>");
        string.Join("\n", lines).ShouldNotContain("Jane");
        string.Join("\n", lines).ShouldNotContain("jdoe");
    }

    [Fact]
    public void NoDesignOpen_GivesAnEmptySummary()
    {
        new FeedbackTestKit().Diagnostics.Collect().DesignSummary.ShouldBeEmpty();
    }

    [Fact]
    public async Task DesignCopy_Reloads_AndLeavesTheEditorStateAlone()
    {
        var main = MainViewModelTestHelper.CreateMainViewModel();
        main.Canvas.AddComponent(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());
        var unsavedBefore = main.FileOperations.HasUnsavedChanges;
        var componentsBefore = main.Canvas.Components.Count;

        var attachment = await new FeedbackDesignSnapshot(() => main).CaptureAsync(default);

        attachment.FileName.ShouldBe("design.lun");
        attachment.MediaType.ShouldBe("application/json");
        var reloaded = NativeDesignCodec.Parse(Encoding.UTF8.GetString(attachment.Content)).ShouldNotBeNull();
        reloaded.Components.Count.ShouldBe(1);
        main.FileOperations.HasUnsavedChanges.ShouldBe(unsavedBefore, "copying for feedback is not a save");
        main.Canvas.Components.Count.ShouldBe(componentsBefore);
    }

    [Fact]
    public async Task DesignCopy_WithoutADesign_Fails()
    {
        await Should.ThrowAsync<InvalidOperationException>(() => new FeedbackDesignSnapshot(() => null).CaptureAsync(default));
    }

    [Theory]
    [InlineData("https://relay.example/report", true)]
    [InlineData("  https://relay.example/report  ", true)]
    [InlineData("http://relay.example/report", false)]
    [InlineData("relay.example", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void RelayEndpoint_AcceptsOnlyAbsoluteHttps(string? value, bool accepted) =>
        (FeedbackRelayEndpoint.Parse(value) != null).ShouldBe(accepted);

    [Fact]
    public void RelayEndpoint_EnvironmentWins_AndTheDefaultBuildHasNone()
    {
        FeedbackRelayEndpoint.Resolve(_ => "https://staging.example/report")!.Host.ShouldBe("staging.example");
        FeedbackRelayEndpoint.Resolve(_ => null).ShouldBeNull("no relay is configured until a maintainer deploys one");
    }
}
