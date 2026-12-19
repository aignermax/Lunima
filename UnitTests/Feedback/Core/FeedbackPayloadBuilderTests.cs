using CAP_Core.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Core;

/// <summary>The issue text built from a report: title, body sections, labels, limits.</summary>
public class FeedbackPayloadBuilderTests
{
    private static readonly Guid Id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    [Fact]
    public void TextOnlyReport_HasTitleFromFirstLine_TypeAndIdMarker_AndNoAttachmentSections()
    {
        var payload = FeedbackPayloadBuilder.Build(new FeedbackReport(Id, FeedbackCategory.Idea, "  Snap to grid\nwould help"));

        payload.Title.ShouldBe("[Idea] Snap to grid");
        payload.Body.ShouldStartWith("Snap to grid\nwould help");
        payload.Body.ShouldContain("**Type:** Idea");
        payload.Body.ShouldContain($"<!-- {FeedbackPayloadBuilder.ReportIdMarker}: {Id:D} -->");
        payload.Body.ShouldNotContain("**Diagnostics**");
        payload.Body.ShouldNotContain("**Attachments**");
        payload.Attachments.ShouldBeEmpty();
        payload.ReportId.ShouldBe(Id);
    }

    [Theory]
    [InlineData(FeedbackCategory.Bug, new[] { "user-feedback", "bug" })]
    [InlineData(FeedbackCategory.Idea, new[] { "user-feedback" })]
    [InlineData(FeedbackCategory.Praise, new[] { "user-feedback" })]
    public void Labels_FollowTheCategory_AndNeverIncludeAgentTask(FeedbackCategory category, string[] expected)
    {
        var payload = FeedbackPayloadBuilder.Build(new FeedbackReport(Id, category, "text"));

        payload.Labels.ShouldBe(expected);
        payload.Labels.ShouldNotContain("agent-task");
    }

    [Fact]
    public void LongFirstLine_IsCutToTheTitleLimit()
    {
        var payload = FeedbackPayloadBuilder.Build(new FeedbackReport(Id, FeedbackCategory.Bug, new string('x', 300)));

        payload.Title.Length.ShouldBe(FeedbackLimits.MaxTitleCharacters);
        payload.Title.ShouldEndWith("…");
    }

    [Fact]
    public void LongEmojiTitle_IsNotCutInsideACharacter()
    {
        var payload = FeedbackPayloadBuilder.Build(new FeedbackReport(Id, FeedbackCategory.Bug, string.Concat(Enumerable.Repeat("😀", 100))));

        payload.Title.Length.ShouldBeLessThanOrEqualTo(FeedbackLimits.MaxTitleCharacters);
        char.IsHighSurrogate(payload.Title[^2]).ShouldBeFalse();
        payload.Title.ShouldEndWith("😀…");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n ")]
    public void EmptyText_IsRefused(string text) =>
        Should.Throw<ArgumentException>(() => FeedbackPayloadBuilder.Build(new FeedbackReport(Id, FeedbackCategory.Bug, text)));

    [Fact]
    public void TextOverTheLimit_IsRefused() =>
        Should.Throw<ArgumentException>(() => FeedbackPayloadBuilder.Build(
            new FeedbackReport(Id, FeedbackCategory.Bug, new string('x', FeedbackLimits.MaxTextCharacters + 1))));

    [Fact]
    public void Diagnostics_AreListed_AndLogLinesCannotCloseTheCodeBlock()
    {
        var diagnostics = new FeedbackDiagnostics("1.2.3", "TestOS", ["Design: 2 components"], ["10:00:00 ERROR boom ``` escape"], true);
        var payload = FeedbackPayloadBuilder.Build(new FeedbackReport(Id, FeedbackCategory.Bug, "crash", diagnostics));

        payload.Body.ShouldContain("**Diagnostics**");
        payload.Body.ShouldContain("1.2.3");
        payload.Body.ShouldContain("TestOS");
        payload.Body.ShouldContain("Design: 2 components");
        payload.Body.ShouldContain("boom ''' escape");
        payload.Body.Split("```").Length.ShouldBe(3, "exactly one fenced block: the log cannot break out of it");
    }

    [Fact]
    public void Attachments_AreListedWithSizes_ScreenshotFirst()
    {
        var report = new FeedbackReport(Id, FeedbackCategory.Bug, "see picture",
            Screenshot: new FeedbackAttachment("screenshot.png", "image/png", new byte[2048]),
            Design: new FeedbackAttachment("design.lun", "application/json", new byte[10]));

        var payload = FeedbackPayloadBuilder.Build(report);

        payload.Attachments.Select(a => a.FileName).ShouldBe(["screenshot.png", "design.lun"]);
        payload.Body.ShouldContain("**Attachments**");
        payload.Body.ShouldContain("screenshot.png");
        payload.Body.ShouldContain("2.0 KB");
        payload.Body.ShouldContain("10 B");
    }

    [Fact]
    public void Sizes_UseInvariantCulture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            FeedbackPayloadBuilder.FormatSize(1536).ShouldBe("1.5 KB");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }
}
