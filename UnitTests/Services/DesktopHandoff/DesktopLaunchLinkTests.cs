using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using Shouldly;
using Xunit;

namespace UnitTests.Services.DesktopHandoff;

/// <summary>
/// The <c>lunima://</c> links the web app opens: small designs ride in the link, larger ones on the
/// clipboard behind a hash, so no link exceeds what browsers hand to an app.
/// </summary>
public class DesktopLaunchLinkTests
{
    private const string AppUrl = "https://lunima.org/app/";

    [Fact]
    public void SmallDesign_TravelsInTheLinkItself()
    {
        var shareLink = DesignShareLink.Create(AppUrl, """{"components":[]}""");

        var launch = DesktopLaunchLink.Create(shareLink);

        launch.ClipboardText.ShouldBeNull();
        launch.Url.ShouldStartWith("lunima://open#design=");
        DesignShareLink.ReadDesign(launch.Url).ShouldBe("""{"components":[]}""");
    }

    [Fact]
    public void LargeDesign_GoesOnTheClipboard_AndTheLinkStaysShort()
    {
        var shareLink = DesignShareLink.Create(AppUrl, LargeDesignJson());

        var launch = DesktopLaunchLink.Create(shareLink);

        launch.ClipboardText.ShouldBe(shareLink);
        launch.Url.Length.ShouldBeLessThanOrEqualTo(DesktopLaunchLink.MaxDirectLength);
        DesktopLaunchLink.ReadHandoffHash(launch.Url).ShouldBe(DesktopLaunchLink.HashOf(shareLink));
    }

    [Fact]
    public void LinkWithoutDesign_FallsBackToTheClipboard()
    {
        var launch = DesktopLaunchLink.Create(AppUrl);

        launch.ClipboardText.ShouldBe(AppUrl);
        DesktopLaunchLink.ReadHandoffHash(launch.Url).ShouldNotBeNull();
    }

    [Fact]
    public void Hash_IsSixteenLowercaseHexDigits_AndDependsOnTheText()
    {
        var hash = DesktopLaunchLink.HashOf("a");

        hash.Length.ShouldBe(16);
        hash.ShouldBe(hash.ToLowerInvariant());
        hash.ShouldNotBe(DesktopLaunchLink.HashOf("b"));
    }

    [Theory]
    [InlineData("lunima://open")]
    [InlineData("lunima://open?handoff=clipboard")]
    [InlineData("lunima://open?handoff=clipboard&sha=123")]
    [InlineData("lunima://open?handoff=clipboard&sha=zzzzzzzzzzzzzzzz")]
    [InlineData("lunima://open?sha=0123456789abcdef")]
    [InlineData("https://lunima.org/app/?handoff=clipboard&sha=0123456789abcdef")]
    public void MalformedHandoff_HasNoHash(string link)
    {
        DesktopLaunchLink.ReadHandoffHash(link).ShouldBeNull();
    }

    [Fact]
    public void HandoffHash_IsReadCaseInsensitively_AndIgnoresTrailingSlashOrFragment()
    {
        DesktopLaunchLink.ReadHandoffHash("LUNIMA://open/?handoff=clipboard&sha=0123456789ABCDEF#x")
            .ShouldBe("0123456789abcdef");
    }

    /// <summary>Text that compresses poorly enough to need more than 2,000 link characters.</summary>
    private static string LargeDesignJson()
    {
        var random = new Random(7);
        var names = Enumerable.Range(0, 400).Select(_ => $"\"c{random.Next():x8}\"");
        return $"{{\"components\":[{string.Join(',', names)}]}}";
    }
}
