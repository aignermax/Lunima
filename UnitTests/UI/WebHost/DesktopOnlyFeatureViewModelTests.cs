using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Shell.DesktopOnly;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.UI.WebHost;

/// <summary>The web app's "only in the desktop app" prompt: download Lunima, take the design along.</summary>
[Collection("LocalizationSingleton")]
public class DesktopOnlyFeatureViewModelTests
{
    [Fact]
    public void DownloadApp_OpensTheReleasesPage()
    {
        var urls = new Mock<IUrlLauncher>();
        var model = new DesktopOnlyFeatureViewModel("GDS export", urls.Object, null);

        model.DownloadAppCommand.Execute(null);

        urls.Verify(launcher => launcher.Open(DesktopOnlyFeatureViewModel.DownloadUrl), Times.Once);
    }

    [Fact]
    public async Task DownloadDesign_ClosesThePromptBeforeDownloading()
    {
        var events = new List<string>();
        var model = new DesktopOnlyFeatureViewModel("GDS export", Mock.Of<IUrlLauncher>(),
            () => { events.Add("download"); return Task.CompletedTask; });
        model.CloseRequested += () => events.Add("close");

        await model.DownloadDesignCommand.ExecuteAsync(null);

        events.ShouldBe(["close", "download"]);
    }

    [Fact]
    public void WithoutADesignDownload_TheDownloadDesignButtonIsHidden()
    {
        new DesktopOnlyFeatureViewModel("Settings", Mock.Of<IUrlLauncher>(), null).CanDownloadDesign.ShouldBeFalse();
        new DesktopOnlyFeatureViewModel("Settings", Mock.Of<IUrlLauncher>(), () => Task.CompletedTask)
            .CanDownloadDesign.ShouldBeTrue();
    }

    [Fact]
    public void Message_NamesTheFeature()
    {
        var model = new DesktopOnlyFeatureViewModel("The GDS import", Mock.Of<IUrlLauncher>(), null);

        model.Message.ShouldContain("The GDS import");
    }

    [Fact]
    public void WhenTheDesignCanBeHandedOver_OpeningItInDesktopIsTheOffer()
    {
        var opened = 0;
        var model = new DesktopOnlyFeatureViewModel("The PDK import", Mock.Of<IUrlLauncher>(), () => Task.CompletedTask, () => opened++);

        model.CanOpenInDesktop.ShouldBeTrue();
        model.CanDownloadDesign.ShouldBeFalse("the handoff offers the file itself when the app is missing");
        model.Message.ShouldContain("Open this design there");
        model.OpenInDesktopCommand.Execute(null);
        opened.ShouldBe(1);
    }
}
