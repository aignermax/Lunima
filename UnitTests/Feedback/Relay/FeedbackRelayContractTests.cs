using System.Text.Json;
using CAP_Core.Feedback;
using CAP_Core.Feedback.Relay;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Relay;

/// <summary>The app and the relay source agree on the wire format and the limits.</summary>
public class FeedbackRelayContractTests
{
    private static string RelayFile(params string[] parts) =>
        Path.Combine([RepositoryRoot(), "Tools", "feedback-relay", .. parts]);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Tools", "feedback-relay")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Tools/feedback-relay not found above the test output.");
    }

    [Fact]
    public void ExampleRequest_ParsesIntoTheAppContract()
    {
        var request = JsonSerializer.Deserialize<FeedbackRelayRequest>(File.ReadAllText(RelayFile("contract", "example-request.json")),
            FeedbackRelayContract.Json)!;

        request.Schema.ShouldBe(FeedbackRelayContract.SchemaVersion);
        Guid.TryParse(request.ReportId, out _).ShouldBeTrue();
        request.Category.ShouldBe("bug");
        request.Attachments.Select(a => a.FileName).ShouldBe(["screenshot.png", "design.lun"]);
        request.Attachments[0].ContentBase64.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void AppRequest_UsesExactlyThePropertyNamesOfTheExample()
    {
        var payload = FeedbackPayloadBuilder.Build(new FeedbackReport(Guid.NewGuid(), FeedbackCategory.Idea, "x",
            Screenshot: new FeedbackAttachment("screenshot.png", "image/png", [1])));
        using var app = JsonDocument.Parse(JsonSerializer.Serialize(FeedbackRelayContract.ToRequest(payload, "Lunima"), FeedbackRelayContract.Json));
        using var example = JsonDocument.Parse(File.ReadAllText(RelayFile("contract", "example-request.json")));

        Names(app.RootElement).ShouldBe(Names(example.RootElement), ignoreOrder: true);
        Names(app.RootElement.GetProperty("attachments")[0]).ShouldBe(Names(example.RootElement.GetProperty("attachments")[0]), ignoreOrder: true);
    }

    [Theory]
    [InlineData("MAX_TITLE_CHARACTERS", FeedbackLimits.MaxTitleCharacters)]
    [InlineData("MAX_BODY_CHARACTERS", FeedbackLimits.MaxBodyCharacters)]
    [InlineData("SCHEMA_VERSION", FeedbackRelayContract.SchemaVersion)]
    public void RelayLimits_MatchTheApp(string constant, int expected)
    {
        var source = File.ReadAllText(RelayFile("src", "limits.js"));
        var line = source.Split('\n').Single(l => l.Contains($"export const {constant} ="));
        int.Parse(line.Split('=')[1].Trim().TrimEnd(';').Replace("_", "")).ShouldBe(expected);
    }

    [Fact]
    public void RelayLimits_MatchTheAppAttachmentLimits()
    {
        var source = File.ReadAllText(RelayFile("src", "limits.js"));
        source.ShouldContain($"MAX_ATTACHMENT_BYTES = {FeedbackLimits.MaxAttachmentBytes / (1024 * 1024)} * 1024 * 1024;");
        source.ShouldContain($"MAX_TOTAL_ATTACHMENT_BYTES = {FeedbackLimits.MaxTotalAttachmentBytes / (1024 * 1024)} * 1024 * 1024;");
        source.ShouldContain($"FEEDBACK_LABEL = \"{FeedbackLimits.FeedbackLabel}\"");
        source.ShouldContain($"BUG_LABEL = \"{FeedbackLimits.BugLabel}\"");
    }

    [Fact]
    public void RelaySource_NeverAddsTheAgentTaskLabel()
    {
        foreach (var file in Directory.GetFiles(RelayFile("src"), "*.js"))
            File.ReadAllText(file).ShouldNotContain("agent-task", customMessage: Path.GetFileName(file));
    }

    private static IEnumerable<string> Names(JsonElement element) => element.EnumerateObject().Select(p => p.Name);
}
