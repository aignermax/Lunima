using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.ViewModels.Sharing;
using CAP_Core.Update;
using CAP_DataAccess.Persistence.NativeDesign;
using Moq;
using Shouldly;
using UnitTests.Services.DesktopHandoff;
using Xunit;

namespace UnitTests.ViewModels.Sharing;

/// <summary>
/// "Open in Lunima Desktop" in the web app: the click hands the design over at once, the states
/// follow what the page saw, and the installer is looked up only when nothing answered.
/// </summary>
[Collection("LocalizationSingleton")]
public class OpenInDesktopViewModelTests
{
    private readonly Mock<IUrlLauncher> _urls = new();
    private readonly Mock<IReleaseCatalog> _releases = new();
    private readonly FakeLauncher _launcher = new(ClientPlatform.Windows);
    private int _designDownloads;

    private OpenInDesktopViewModel Create(bool connect = true)
    {
        var vm = new OpenInDesktopViewModel(() => new DesignFileData(), () => DesignShareLink.PublicAppUrl, _urls.Object,
            () => { _designDownloads++; return Task.CompletedTask; });
        if (connect)
            vm.Connect(_launcher, _releases.Object);
        return vm;
    }

    [Fact]
    public void WithoutTheWebHost_NothingIsOffered()
    {
        var vm = Create(connect: false);

        vm.IsAvailable.ShouldBeFalse();
        vm.OfferForSharedDesign();
        vm.IsBannerVisible.ShouldBeFalse();
        vm.OpenCommand.Execute(null);
        vm.State.ShouldBe(OpenInDesktopState.Idle);
    }

    [Fact]
    public void OnAPhone_TheEntryPointsStayHidden()
    {
        var vm = Create(connect: false);

        vm.Connect(new FakeLauncher(ClientPlatform.Other), _releases.Object);

        vm.IsAvailable.ShouldBeFalse();
    }

    [Fact]
    public void Click_LaunchesASmallDesignDirectly_WithoutTheClipboard()
    {
        var vm = Create();

        vm.OpenCommand.Execute(null);

        vm.State.ShouldBe(OpenInDesktopState.Opening);
        var launch = _launcher.Launches.ShouldHaveSingleItem();
        launch.Url.ShouldStartWith(DesktopLaunchLink.OpenAddress + "#design=");
        launch.ClipboardText.ShouldBeNull();
    }

    [Fact]
    public void FocusLost_MeansOpened_AndDoneClosesAndHidesTheBanner()
    {
        var vm = Create();
        vm.OfferForSharedDesign();
        var closed = 0;
        vm.CloseRequested += () => closed++;

        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.Opened);
        vm.State.ShouldBe(OpenInDesktopState.Opened);
        vm.IsOpened.ShouldBeTrue();
        vm.DoneCommand.Execute(null);

        closed.ShouldBe(1);
        vm.IsBannerVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task NothingAnswered_OffersTheInstallerForThisPlatform()
    {
        _releases.Setup(r => r.GetLatestReleaseAsync(It.IsAny<CancellationToken>())).ReturnsAsync(DesktopDownloadsTests.Release());
        var vm = Create();

        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.NotDetected);
        await vm.WhenDownloadKnownAsync();

        vm.State.ShouldBe(OpenInDesktopState.NotDetected);
        vm.DownloadLabel.ShouldBe("Download for Windows (.msi)");
        vm.DownloadDetail.ShouldBe("v0.22.0 · 84 MB");
        vm.DownloadAppCommand.Execute(null);
        _urls.Verify(u => u.Open(It.Is<string>(url => url.EndsWith("/Lunima-Setup-0.22.0.msi"))));
    }

    [Fact]
    public async Task ReleaseLookupFails_TheGenericButtonOpensTheReleasePage()
    {
        _releases.Setup(r => r.GetLatestReleaseAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("offline"));
        var vm = Create();

        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.NotDetected);
        await vm.WhenDownloadKnownAsync();
        vm.DownloadAppCommand.Execute(null);

        vm.DownloadLabel.ShouldBe("Download Lunima Desktop");
        vm.HasDownloadDetail.ShouldBeFalse();
        _urls.Verify(u => u.Open(DesktopDownloads.ReleasesPage));
    }

    [Fact]
    public void AVisitThatNeverMissesTheApp_NeverAsksGitHub()
    {
        var vm = Create();

        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.Opened);

        _releases.Verify(r => r.GetLatestReleaseAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void AppTakingFocusLate_StillCountsAsOpened()
    {
        var vm = Create();

        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.NotDetected);
        _launcher.Report(DesktopLaunchOutcome.Opened);

        vm.State.ShouldBe(OpenInDesktopState.Opened);
    }

    [Fact]
    public void OutcomeOfAnEarlierClick_IsIgnored()
    {
        var vm = Create();
        vm.OpenCommand.Execute(null);
        var first = _launcher.Callbacks[0];
        first(DesktopLaunchOutcome.NotDetected);

        vm.OpenCommand.Execute(null);
        first(DesktopLaunchOutcome.Opened);

        vm.State.ShouldBe(OpenInDesktopState.Opening);
    }

    [Fact]
    public void ClickWhileOpening_DoesNotLaunchASecondTime()
    {
        var vm = Create();

        vm.OpenCommand.Execute(null);
        vm.OpenCommand.Execute(null);

        _launcher.Launches.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("download")]
    [InlineData("other-platforms")]
    [InlineData("design-file")]
    public async Task OnceTheUserActsOnTheInstallOffer_ALateFocusLossIsNotTheApp(string action)
    {
        var vm = Create();
        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.NotDetected);

        await (action switch
        {
            "download" => Run(vm.DownloadAppCommand),
            "other-platforms" => Run(vm.OtherPlatformsCommand),
            _ => vm.DownloadDesignCommand.ExecuteAsync(null),
        });
        _launcher.Report(DesktopLaunchOutcome.Opened);

        vm.State.ShouldBe(OpenInDesktopState.NotDetected);
    }

    [Fact]
    public void NothingOpened_IsNotOverturnedByTheSameLaunch()
    {
        var vm = Create();
        vm.OpenCommand.Execute(null);

        vm.ShowInstallCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.Opened);

        vm.State.ShouldBe(OpenInDesktopState.NotDetected);
    }

    [Fact]
    public void ALaunchThePageRejects_EndsInFailed_NotInAnEndlessSpinner()
    {
        var vm = Create();
        _launcher.Throws = new InvalidCastException("page went away");

        vm.OpenCommand.Execute(null);

        vm.State.ShouldBe(OpenInDesktopState.Failed);
        vm.FailureText.ShouldContain("page went away");
    }

    [Fact]
    public async Task ReleaseLookupWithoutAnswer_IsAskedAgainOnTheNextMiss()
    {
        _releases.SetupSequence(r => r.GetLatestReleaseAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((GitHubReleaseInfo?)null)
            .ReturnsAsync(DesktopDownloadsTests.Release());
        var vm = Create();
        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.NotDetected);
        await vm.WhenDownloadKnownAsync();
        vm.Download.ShouldBeNull();

        vm.ShowInstallCommand.Execute(null);
        await vm.WhenDownloadKnownAsync();

        vm.Download.ShouldNotBeNull();
        _releases.Verify(r => r.GetLatestReleaseAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private static Task Run(System.Windows.Input.ICommand command)
    {
        command.Execute(null);
        return Task.CompletedTask;
    }

    [Fact]
    public void NothingOpened_SwitchesToTheInstallOffer()
    {
        var vm = Create();
        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.Opened);

        vm.ShowInstallCommand.Execute(null);

        vm.State.ShouldBe(OpenInDesktopState.NotDetected);
    }

    [Fact]
    public async Task ClipboardRefused_OffersTheDesignAsAFile()
    {
        var vm = Create();

        vm.OpenCommand.Execute(null);
        _launcher.Report(DesktopLaunchOutcome.ClipboardFailed);
        await vm.DownloadDesignCommand.ExecuteAsync(null);

        vm.State.ShouldBe(OpenInDesktopState.Failed);
        vm.FailureText.ShouldContain("clipboard");
        _designDownloads.ShouldBe(1);
    }

    [Fact]
    public void BannerAppearsForSharedDesigns_AndCanBeDismissed()
    {
        var vm = Create();

        vm.OfferForSharedDesign();
        vm.IsBannerVisible.ShouldBeTrue();
        vm.DismissBannerCommand.Execute(null);

        vm.IsBannerVisible.ShouldBeFalse();
    }

    /// <summary>Records launches; tests report outcomes like the page would.</summary>
    internal sealed class FakeLauncher(ClientPlatform platform) : IDesktopLauncher
    {
        public List<DesktopLaunch> Launches { get; } = [];

        public List<Action<DesktopLaunchOutcome>> Callbacks { get; } = [];

        public ClientPlatform Platform => platform;

        public Exception? Throws { get; set; }

        public void Launch(DesktopLaunch launch, Action<DesktopLaunchOutcome> onOutcome)
        {
            if (Throws != null)
                throw Throws;
            Launches.Add(launch);
            Callbacks.Add(onOutcome);
        }

        public void Report(DesktopLaunchOutcome outcome) => Callbacks[^1](outcome);
    }
}
