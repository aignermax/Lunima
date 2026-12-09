using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Sharing;
using CAP_DataAccess.Persistence.NativeDesign;
using Shouldly;
using Xunit;

namespace UnitTests.ViewModels.Sharing;

/// <summary>"Copy share link" copies a link that carries the design, or explains why it cannot.</summary>
[Collection("LocalizationSingleton")]
public class ShareLinkViewModelTests
{
    [Fact]
    public async Task CopyLink_PutsALinkCarryingTheDesignOnTheClipboard()
    {
        var statuses = new List<string>();
        string? copied = null;
        var model = new ShareLinkViewModel(() => new DesignFileData { FormatVersion = "2.0" }, statuses.Add)
        {
            AppUrl = () => "http://localhost:8080/",
            CopyToClipboard = text => { copied = text; return Task.CompletedTask; },
        };

        await model.CopyLinkCommand.ExecuteAsync(null);

        copied.ShouldNotBeNull().ShouldStartWith("http://localhost:8080/#design=");
        DesignShareLink.ReadDesign(copied).ShouldNotBeNull().ShouldContain("\"FormatVersion\":\"2.0\"");
        model.LastLink.ShouldBe(copied);
        statuses.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task CopyLink_DefaultsToThePublicWebApp()
    {
        string? copied = null;
        var model = new ShareLinkViewModel(() => new DesignFileData(), _ => { })
        {
            CopyToClipboard = text => { copied = text; return Task.CompletedTask; },
        };

        await model.CopyLinkCommand.ExecuteAsync(null);

        copied.ShouldNotBeNull().ShouldStartWith(DesignShareLink.PublicAppUrl + "#design=");
    }

    [Fact]
    public async Task CopyLink_TooLargeForALink_CopiesNothingAndSaysSo()
    {
        var statuses = new List<string>();
        var copied = false;
        var huge = new DesignFileData { FormatVersion = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(DesignShareLink.MaxLinkLength)) };
        var model = new ShareLinkViewModel(() => huge, statuses.Add)
        {
            CopyToClipboard = _ => { copied = true; return Task.CompletedTask; },
        };

        await model.CopyLinkCommand.ExecuteAsync(null);

        copied.ShouldBeFalse();
        model.LastLink.ShouldBeNull();
        statuses.ShouldHaveSingleItem().ShouldContain(".lun");
    }

    [Fact]
    public async Task CopyLink_WithoutAClipboard_ReportsIt()
    {
        var statuses = new List<string>();
        var model = new ShareLinkViewModel(() => new DesignFileData(), statuses.Add);

        await model.CopyLinkCommand.ExecuteAsync(null);

        model.LastLink.ShouldBeNull();
        statuses.ShouldHaveSingleItem();
    }
}
