using System.IO.Compression;
using CAP.Avalonia.Services;
using Shouldly;
using Xunit;

namespace UnitTests.Services;

/// <summary>A design survives the trip through a share link; damaged or hostile links do not open.</summary>
public class DesignShareLinkTests
{
    private const string Design = """{"FormatVersion":"2.0","Components":[{"TemplateName":"Grating Coupler","X":526,"Y":344.5}]}""";

    [Fact]
    public void Create_ThenReadDesign_ReturnsTheSameJson()
    {
        var link = DesignShareLink.Create("https://lunima.org/app/", Design);

        link.ShouldStartWith("https://lunima.org/app/#design=");
        DesignShareLink.ReadDesign(link).ShouldBe(Design);
    }

    [Fact]
    public void Create_ReplacesAnExistingFragment_SoLinksMadeFromASharedPageStayClean()
    {
        var link = DesignShareLink.Create("http://localhost:8080/#design=old", Design);

        link.ShouldStartWith("http://localhost:8080/#design=");
        link.ShouldNotContain("old");
        DesignShareLink.ReadDesign(link).ShouldBe(Design);
    }

    [Fact]
    public void Create_UsesOnlyUrlSafeCharacters()
    {
        var link = DesignShareLink.Create("https://lunima.org/app/", Design + new string('x', 5000));
        var payload = link[(link.IndexOf('=') + 1)..];

        payload.ShouldAllBe(character => char.IsAsciiLetterOrDigit(character) || character == '-' || character == '_');
    }

    [Theory]
    [InlineData("https://lunima.org/app/")]
    [InlineData("https://lunima.org/app/#other")]
    public void ReadDesign_WithoutADesignFragment_ReturnsNull(string url) =>
        DesignShareLink.ReadDesign(url).ShouldBeNull();

    [Theory]
    [InlineData("https://lunima.org/app/#design=")]
    [InlineData("https://lunima.org/app/#design=%%%not-base64")]
    [InlineData("https://lunima.org/app/#design=aGVsbG8")]
    [InlineData("https://lunima.org/app/#design=H4sIAAAAAAAAbroken")]
    public void ReadDesign_DamagedPayload_ReturnsNull(string url) =>
        DesignShareLink.ReadDesign(url).ShouldBeNull();

    [Fact]
    public void ReadDesign_LinkCutShort_ReturnsNull()
    {
        var link = DesignShareLink.Create("https://lunima.org/app/", Design + new string(' ', 2000) + Design);

        DesignShareLink.ReadDesign(link[..(link.Length * 2 / 3)]).ShouldBeNull();
    }

    [Fact]
    public void ReadDesign_PayloadThatInflatesBeyondAnyLinkDesign_IsRefused()
    {
        var payload = CompressedPayload(new byte[DesignShareLink.MaxDesignBytes + 1]);

        payload.Length.ShouldBeLessThan(DesignShareLink.MaxLinkLength, "the bomb must pass the length check to reach the inflate cap");
        DesignShareLink.ReadDesign("https://lunima.org/app/#design=" + payload).ShouldBeNull();
    }

    [Fact]
    public void ReadDesign_PayloadLongerThanAnyLink_ReturnsNull()
    {
        var link = DesignShareLink.Create("https://lunima.org/app/", Design) + new string('A', DesignShareLink.MaxLinkLength);

        DesignShareLink.ReadDesign(link).ShouldBeNull();
    }

    [Fact]
    public void TryCreate_DesignOverTheCap_IsRefusedEvenIfItWouldCompressWell()
    {
        var huge = "{\"Name\":\"" + new string('x', DesignShareLink.MaxDesignBytes) + "\"}";

        DesignShareLink.TryCreate("https://lunima.org/app/", huge).ShouldBeNull();
    }

    [Fact]
    public void TryCreate_SmallDesign_ReturnsTheLink()
    {
        var link = DesignShareLink.TryCreate("https://lunima.org/app/", Design).ShouldNotBeNull();

        DesignShareLink.ReadDesign(link).ShouldBe(Design);
    }

    [Theory]
    [InlineData("https://lunima.org/app/#design=", true)]
    [InlineData("https://lunima.org/app/#design=broken", true)]
    [InlineData("https://lunima.org/app/", false)]
    public void CarriesDesign_DetectsShareLinks(string url, bool expected) =>
        DesignShareLink.CarriesDesign(url).ShouldBe(expected);

    private static string CompressedPayload(byte[] content)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.SmallestSize))
            gzip.Write(content);
        return Convert.ToBase64String(compressed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
