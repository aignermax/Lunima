using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP_Core.Feedback;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.Services.AgentBridge.Tools.Feedback;
using CAP.Avalonia.ViewModels.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Agent;

/// <summary><c>report_issue</c>: prepare shows the exact payload, submit sends it once.</summary>
[Collection("LocalizationSingleton")]
public class ReportIssueToolTests
{
    private static ReportIssueTool Tool(FeedbackTestKit kit) => new(kit.Assembler, kit.Delivery, new PreparedFeedbackReports(), kit.ViewModel);

    private static async Task<JsonElement> Run(ReportIssueTool tool, object arguments, bool expectError = false)
    {
        var result = await tool.ExecuteAsync(JsonSerializer.SerializeToElement(arguments));
        result.IsError.ShouldBe(expectError, result.Content[0].Text);
        if (expectError)
            return JsonSerializer.SerializeToElement(result.Content[0].Text);
        using var document = JsonDocument.Parse(result.Content[0].Text!);
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task Prepare_ReturnsTheSamePayloadAsThePanel_AndSendsNothing()
    {
        var kit = new FeedbackTestKit(withRelay: true);
        var tool = Tool(kit);

        var prepared = await Run(tool, new { action = "prepare", category = "idea", text = "Add a ruler", include_diagnostics = true });

        prepared.GetProperty("delivery").GetString().ShouldBe("relay");
        prepared.GetProperty("title").GetString().ShouldBe("[Idea] Add a ruler");
        prepared.GetProperty("labels").EnumerateArray().Select(l => l.GetString()).ShouldBe(["user-feedback"]);
        var body = prepared.GetProperty("body").GetString()!;
        body.ShouldContain("**Diagnostics**");
        body.ShouldContain(prepared.GetProperty("report_id").GetString()!);
        kit.RelayTransport.Sent.ShouldBeEmpty();
        kit.DraftTransport.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Submit_SendsThePreparedReportOnce()
    {
        var kit = new FeedbackTestKit(withRelay: true);
        var tool = Tool(kit);
        var prepared = await Run(tool, new { action = "prepare", text = "Crash on export" });
        var id = prepared.GetProperty("report_id").GetString();

        var first = await Run(tool, new { action = "submit", report_id = id });
        var second = await Run(tool, new { action = "submit", report_id = id });

        first.GetProperty("status").GetString().ShouldBe("created");
        first.GetProperty("issue_url").GetString().ShouldEndWith("/issues/4242");
        second.GetProperty("already_submitted").GetBoolean().ShouldBeTrue();
        kit.RelayTransport.Sent.Count.ShouldBe(1);
        kit.RelayTransport.Sent[0].Body.ShouldBe(prepared.GetProperty("body").GetString());
        kit.RelayTransport.Sent[0].Labels.ShouldBe(["user-feedback", "bug"]);
    }

    [Fact]
    public async Task FailedSubmit_CanBeRetried()
    {
        var kit = new FeedbackTestKit(withRelay: true);
        kit.RelayTransport.Result = FeedbackSendResult.Failed(FeedbackFailure.Network, "offline");
        var tool = Tool(kit);
        var id = (await Run(tool, new { action = "prepare", text = "x" })).GetProperty("report_id").GetString();

        await Run(tool, new { action = "submit", report_id = id }, expectError: true);
        kit.RelayTransport.Result = new FeedbackSendResult(FeedbackSendStatus.Created, "https://github.com/aignermax/Lunima/issues/1");
        var retried = await Run(tool, new { action = "submit", report_id = id });

        retried.GetProperty("status").GetString().ShouldBe("created");
        kit.RelayTransport.Sent.Select(p => p.ReportId).Distinct().Count().ShouldBe(1);
    }

    [Fact]
    public async Task WithoutARelay_SubmitReturnsADraftLink_AndOpensNothing()
    {
        var kit = new FeedbackTestKit(withRelay: false);
        var tool = Tool(kit);
        var id = (await Run(tool, new { action = "prepare", text = "Bug text" })).GetProperty("report_id").GetString();

        var result = await Run(tool, new { action = "submit", report_id = id });

        result.GetProperty("status").GetString().ShouldBe("draft");
        result.GetProperty("draft_url").GetString()!.ShouldStartWith(GitHubIssueDraftUrl.NewIssueUrl);
        kit.Urls.Urls.ShouldBeEmpty("an agent must never open a browser on the user's machine");
        kit.DraftTransport.Sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SubmitWithAnAttachment_SendsNothing_AndOpensThePanelOnThatPreview(bool withRelay)
    {
        var main = UnitTests.Helpers.MainViewModelTestHelper.CreateMainViewModel();
        var kit = new FeedbackTestKit(() => main, withRelay);
        var tool = Tool(kit);
        var prepared = await Run(tool, new { action = "prepare", text = "Look at my layout", include_design = true });
        var id = prepared.GetProperty("report_id").GetString();

        var result = await Run(tool, new { action = "submit", report_id = id });

        result.GetProperty("status").GetString().ShouldBe("awaiting_user_confirmation");
        kit.RelayTransport.Sent.ShouldBeEmpty("attachments are never published without the user's Send");
        kit.DraftTransport.Sent.ShouldBeEmpty();
        kit.Urls.Urls.ShouldBeEmpty();
        kit.ViewModel.IsOpen.ShouldBeTrue();
        kit.ViewModel.Stage.ShouldBe(FeedbackStage.Preview);
        kit.ViewModel.Preview!.Payload.ReportId.ToString("D").ShouldBe(id);
        kit.ViewModel.Preview.Body.ShouldBe(prepared.GetProperty("body").GetString());
        kit.ViewModel.IncludeDesign.ShouldBeTrue();
        kit.ViewModel.ReportText.ShouldBe("Look at my layout");

        await kit.ViewModel.SendCommand.ExecuteAsync(null);
        (withRelay ? kit.RelayTransport : kit.DraftTransport).Sent.Single().ReportId.ToString("D").ShouldBe(id,
            "the user's Send delivers exactly the prepared report");
    }

    [Fact]
    public async Task Cancel_DiscardsTheReport()
    {
        var kit = new FeedbackTestKit(withRelay: true);
        var tool = Tool(kit);
        var id = (await Run(tool, new { action = "prepare", text = "x" })).GetProperty("report_id").GetString();

        await Run(tool, new { action = "cancel", report_id = id });
        await Run(tool, new { action = "submit", report_id = id }, expectError: true);

        kit.RelayTransport.Sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"action":"prepare","text":""}""")]
    [InlineData("""{"action":"prepare","text":"x","category":"rant"}""")]
    [InlineData("""{"action":"submit","report_id":"nope"}""")]
    [InlineData("""{"action":"submit","report_id":"0f8fad5b-d9cb-469f-a165-70867728950e"}""")]
    [InlineData("""{"action":"launch"}""")]
    public async Task InvalidArguments_AreToolErrors(string arguments)
    {
        var tool = Tool(new FeedbackTestKit(withRelay: true));
        using var document = JsonDocument.Parse(arguments);

        var result = await tool.ExecuteAsync(document.RootElement);

        result.IsError.ShouldBeTrue();
    }

    [AvaloniaFact]
    public async Task TheBridgeOffersReportIssue()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var request = JsonSerializer.SerializeToElement(new { jsonrpc = "2.0", id = 1, method = "tools/list" });

        var response = await session.Dispatcher.DispatchAsync(request, CancellationToken.None);

        using var document = JsonDocument.Parse(response!);
        document.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString()).ShouldContain("report_issue");
    }
}
