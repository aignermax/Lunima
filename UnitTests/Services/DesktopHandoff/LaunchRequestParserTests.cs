using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using Shouldly;
using Xunit;

namespace UnitTests.Services.DesktopHandoff;

/// <summary>
/// What the app makes of its start arguments: <c>.lun</c> files (as before), <c>lunima://</c> links
/// from the web app and share links passed by scripts or "Open with".
/// </summary>
public class LaunchRequestParserTests : IDisposable
{
    private const string Json = """{"components":[]}""";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"launch-args-{Guid.NewGuid():N}");
    private readonly string _design;

    public LaunchRequestParserTests()
    {
        Directory.CreateDirectory(_folder);
        _design = Path.Combine(_folder, "chip.lun");
        File.WriteAllText(_design, "{}");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void PlainStart_IsNoRequest()
    {
        LaunchRequestParser.Parse([], _folder).ShouldBeNull();
        LaunchRequestParser.Parse(["--verbose", "readme.txt"], _folder).ShouldBeNull();
        LaunchRequestParser.HasRequest(["--verbose"], _folder).ShouldBeFalse();
    }

    [Fact]
    public void ExistingDesignFile_IsOpenedByFullPath()
    {
        LaunchRequestParser.Parse([_design], Path.GetPathRoot(_folder)!).ShouldBe(new LaunchRequest.DesignFile(Path.GetFullPath(_design)));
    }

    [Fact]
    public void RelativeDesignFile_ResolvesAgainstTheWorkingDirectory()
    {
        LaunchRequestParser.Parse(["chip.lun"], _folder).ShouldBe(new LaunchRequest.DesignFile(Path.GetFullPath(_design)));
    }

    [Fact]
    public void ExtensionMatch_IsCaseInsensitive()
    {
        var upper = Path.Combine(_folder, "UPPER.LUN");
        File.WriteAllText(upper, "{}");

        LaunchRequestParser.Parse([upper], _folder).ShouldBe(new LaunchRequest.DesignFile(upper));
    }

    [Fact]
    public void FileUri_AsLinuxDesktopsPassFiles_OpensThatFile()
    {
        var spaced = Path.Combine(_folder, "my chip.lun");
        File.WriteAllText(spaced, "{}");

        LaunchRequestParser.Parse([new Uri(spaced).AbsoluteUri], Path.GetPathRoot(_folder)!).ShouldBe(new LaunchRequest.DesignFile(spaced));
    }

    [Fact]
    public void MissingOrInvalidDesignFiles_AreSkipped_AndTheFirstExistingWins()
    {
        var missing = Path.Combine(_folder, "missing.lun");

        LaunchRequestParser.Parse(["--flag", missing, "\0bad.lun", _design], _folder)
            .ShouldBe(new LaunchRequest.DesignFile(_design));
    }

    [Fact]
    public void DirectLaunchLink_CarriesTheDesign()
    {
        var link = DesktopLaunchLink.Create(DesignShareLink.Create(DesignShareLink.PublicAppUrl, Json)).Url;

        LaunchRequestParser.Parse([link], _folder).ShouldBe(new LaunchRequest.SharedDesign(Json));
        LaunchRequestParser.HasRequest([link], _folder).ShouldBeTrue();
    }

    [Theory]
    [InlineData("%23design=")]
    [InlineData("?design=")]
    public void LaunchLinkWithEscapedFragment_StillCarriesTheDesign(string marker)
    {
        var link = DesktopLaunchLink.Create(DesignShareLink.Create(DesignShareLink.PublicAppUrl, Json)).Url
            .Replace("#design=", marker, StringComparison.Ordinal);

        LaunchRequestParser.Parse([link], _folder).ShouldBe(new LaunchRequest.SharedDesign(Json));
    }

    [Fact]
    public void ClipboardHandoff_CarriesOnlyTheHash()
    {
        LaunchRequestParser.Parse(["lunima://open?handoff=clipboard&sha=0123456789abcdef"], _folder)
            .ShouldBe(new LaunchRequest.ClipboardHandoff("0123456789abcdef"));
    }

    [Fact]
    public void WebShareLink_PassedAsArgument_CarriesTheDesign()
    {
        var link = DesignShareLink.Create("https://example.org/lunima/", Json);

        LaunchRequestParser.Parse([link], _folder).ShouldBe(new LaunchRequest.SharedDesign(Json));
    }

    [Fact]
    public void DamagedLink_IsReported_NotIgnored()
    {
        LaunchRequestParser.Parse(["lunima://open#design=AAAA"], _folder).ShouldBe(new LaunchRequest.DamagedLink());
    }

    [Theory]
    [InlineData("lunima://open")]
    [InlineData("https://lunima.org/app/")]
    public void LinkWithoutDesign_IsAPlainStart(string link)
    {
        LaunchRequestParser.Parse([link], _folder).ShouldBeNull();
    }

    [Fact]
    public void LinkWithoutDesign_DoesNotHideALaterFile()
    {
        LaunchRequestParser.Parse(["lunima://open", null!, "", _design], _folder).ShouldBe(new LaunchRequest.DesignFile(_design));
    }

    [Fact]
    public void FirstRequest_Wins()
    {
        var link = DesktopLaunchLink.Create(DesignShareLink.Create(DesignShareLink.PublicAppUrl, Json)).Url;

        LaunchRequestParser.Parse([_design, link], _folder).ShouldBeOfType<LaunchRequest.DesignFile>();
    }
}
