using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.DesktopHandoff;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Sharing;
using CAP.Avalonia.ViewModels.Shell.DesktopOnly;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Sharing;
using CAP.Avalonia.Views.Shell.DesktopOnly;
using CAP_Core.Update;
using Moq;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using UnitTests.Services.DesktopHandoff;
using UnitTests.ViewModels.Sharing;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Visual documentation of "Open in Lunima Desktop" (docs/DESKTOP-HANDOFF.md §3): the editor with
/// the toolbar entry and the shared-design banner, every handoff state, and the "only in the desktop
/// app" prompt. PNGs land in <c>docs/pr-media/desktop-handoff/</c> with <c>CAP_UPDATE_PR_MEDIA=1</c>.
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class OpenInDesktopScreenshotTests
{
    private const double CardMargin = 28;

    [AvaloniaFact]
    public async Task CaptureEditorWithEntryPoints()
    {
        var dir = Directory();
        await WithLanguageAsync(SupportedLanguage.English, () => CaptureEditorAsync(dir, "web-editor-shared-design-en.png"));
        await WithLanguageAsync(SupportedLanguage.German, () => CaptureEditorAsync(dir, "web-editor-shared-design-de.png"));
    }

    [AvaloniaFact]
    public async Task CaptureHandoffStates()
    {
        var dir = Directory();
        await WithLanguageAsync(SupportedLanguage.English, async () =>
        {
            await CaptureCardAsync(dir, "card-1-opening-en.png", _ => { });
            await CaptureCardAsync(dir, "card-2-opened-en.png", launcher => launcher.Report(DesktopLaunchOutcome.Opened));
            await CaptureCardAsync(dir, "card-3-get-the-app-en.png", launcher => launcher.Report(DesktopLaunchOutcome.NotDetected));
            await CaptureCardAsync(dir, "card-4-failed-en.png", launcher => launcher.Report(DesktopLaunchOutcome.ClipboardFailed));
        });
        await WithLanguageAsync(SupportedLanguage.German, async () =>
        {
            await CaptureCardAsync(dir, "card-3-get-the-app-de.png", launcher => launcher.Report(DesktopLaunchOutcome.NotDetected));
            await CaptureCardAsync(dir, "card-4-failed-de.png", launcher => launcher.Report(DesktopLaunchOutcome.ClipboardFailed));
        });
    }

    [AvaloniaFact]
    public async Task CaptureDesktopOnlyPrompt()
    {
        var dir = Directory();
        await WithLanguageAsync(SupportedLanguage.English, () => CapturePromptAsync(dir, "desktop-only-prompt-en.png"));
        await WithLanguageAsync(SupportedLanguage.German, () => CapturePromptAsync(dir, "desktop-only-prompt-de.png"));
    }

    private static Task CapturePromptAsync(string dir, string file)
    {
        var (handoff, _) = ConnectedFlow(ClientPlatform.MacOS);
        var view = new DesktopOnlyFeatureView
        {
            DataContext = new DesktopOnlyFeatureViewModel(
                LocalizationService.Instance.Translate("DesktopOnly.Feature.PdkImport"), Mock.Of<IUrlLauncher>(),
                () => Task.CompletedTask, () => handoff.OpenCommand.Execute(null)),
        };
        Capture(Framed(view, 520), Path.Combine(dir, file), 520 + 2 * CardMargin);
        return Task.CompletedTask;
    }

    private static async Task CaptureEditorAsync(string dir, string file)
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var example = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "EBeam Mach-Zehnder Interferometer.lun");
        (await vm.Launches.OpenAsync(new LaunchRequest.DesignFile(example))).ShouldBeTrue();
        vm.OpenInDesktop.Connect(new OpenInDesktopViewModelTests.FakeLauncher(ClientPlatform.Windows), Mock.Of<IReleaseCatalog>());
        vm.OpenInDesktop.OfferForSharedDesign();
        var window = new MainWindow { Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.DataContext = vm;
        Dispatcher.UIThread.RunJobs();
        Save(window, Path.Combine(dir, file));
    }

    private static async Task CaptureCardAsync(string dir, string file, Action<OpenInDesktopViewModelTests.FakeLauncher> reach)
    {
        var (handoff, launcher) = ConnectedFlow(ClientPlatform.Windows);
        handoff.OpenCommand.Execute(null);
        reach(launcher);
        await handoff.WhenDownloadKnownAsync();
        Capture(Framed(new OpenInDesktopCard { DataContext = handoff }, null), Path.Combine(dir, file), 340 + 2 * CardMargin + 24);
    }

    private static (OpenInDesktopViewModel Handoff, OpenInDesktopViewModelTests.FakeLauncher Launcher) ConnectedFlow(ClientPlatform platform)
    {
        var releases = new Mock<IReleaseCatalog>();
        releases.Setup(r => r.GetLatestReleaseAsync(It.IsAny<CancellationToken>())).ReturnsAsync(DesktopDownloadsTests.Release());
        var launcher = new OpenInDesktopViewModelTests.FakeLauncher(platform);
        var handoff = new OpenInDesktopViewModel(() => new CAP_DataAccess.Persistence.NativeDesign.DesignFileData(),
            () => DesignShareLink.PublicAppUrl, Mock.Of<IUrlLauncher>(), () => Task.CompletedTask);
        handoff.Connect(launcher, releases.Object);
        return (handoff, launcher);
    }

    /// <summary>The content on the editor background, in a flyout-like surface.</summary>
    private static Control Framed(Control content, double? width) => new Border
    {
        Background = Brush("Brush.Surface.Base"),
        Padding = new Thickness(CardMargin),
        Child = new Border
        {
            Width = width ?? double.NaN,
            Background = Brush("Brush.Surface.Overlay"),
            BorderBrush = Brush("Brush.Border.Default"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            BoxShadow = BoxShadows.Parse("0 8 24 0 #66000000"),
            Child = content,
        },
    };

    private static IBrush? Brush(string key) =>
        Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) ? value as IBrush : null;

    private static void Capture(Control content, string path, double width)
    {
        var window = new Window { Width = width, SizeToContent = SizeToContent.Height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Save(window, path);
    }

    private static void Save(Window window, string path)
    {
        try
        {
            ScreenshotArtifacts.SettleAnimations();
            using var bitmap = window.CaptureRenderedFrame();
            bitmap.ShouldNotBeNull($"render miss for {Path.GetFileName(path)}");
            ScreenshotArtifacts.SavePng(bitmap!, path).Length.ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static string Directory()
    {
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("desktop-handoff");
        System.IO.Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task WithLanguageAsync(SupportedLanguage language, Func<Task> capture)
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage(language.Code);
        try
        {
            await capture();
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previous);
        }
    }
}
