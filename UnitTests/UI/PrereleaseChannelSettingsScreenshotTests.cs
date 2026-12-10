using System.Net;
using System.Net.Http;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Update;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.ViewModels.Update;
using CAP.Avalonia.Views;
using CAP_DataAccess.Updates;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Settings → Software Updates → "Receive pre-release versions": the real SettingsWindow shows
/// the switch, and flipping it persists the channel. With <c>UI_SHOT_DIR</c> set it also writes
/// the before/after frames to <c>UI_SHOT_DIR/prerelease-channel/</c> for the PR.
/// </summary>
[Collection("LocalizationSingleton")]
public class PrereleaseChannelSettingsScreenshotTests
{
    [Trait("Category", "UiScreenshots")]
    [AvaloniaFact]
    public void UpdatesPage_ShowsPrereleaseSwitch_ThatPersistsTheChannel()
    {
        var prefsPath = Path.GetTempFileName();
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage(SupportedLanguage.English.Code);
        Window? window = null;
        try
        {
            window = Open(prefsPath, out var updateVm);
            var toggle = FindPrereleaseSwitch(window);
            toggle.IsChecked.ShouldBe(false, "the pre-release channel is off by default");
            Capture(window, "01-updates-stable-channel.png");

            toggle.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            updateVm.ReceivePrereleaseUpdates.ShouldBeTrue();
            new UserPreferencesService(prefsPath).GetReceivePrereleaseUpdates().ShouldBeTrue();

            // Reopen: the switch reads the persisted channel (and the frame skips the knob animation).
            window.Close();
            window = Open(prefsPath, out _);
            FindPrereleaseSwitch(window).IsChecked.ShouldBe(true);
            Capture(window, "02-updates-prerelease-channel.png");
            WriteManifest();
        }
        finally
        {
            window?.Close();
            Dispatcher.UIThread.RunJobs();
            LocalizationService.Instance.SetLanguage(previous);
            File.Delete(prefsPath);
        }
    }

    private static Window Open(string prefsPath, out UpdateViewModel updateVm)
    {
        var http = new HttpClient(new OfflineHandler());
        updateVm = new UpdateViewModel(new UpdateChecker(http, "owner", "repo"),
            new UpdateDownloader(http), new UserPreferencesService(prefsPath),
            Mock.Of<IUrlLauncher>(), Mock.Of<IInstaller>());
        var vm = new SettingsWindowViewModel(new ISettingsPage[]
        {
            new TestPage("Settings.Section.SoftwareUpdates", updateVm),
        });
        var window = new SettingsWindow { DataContext = vm };
        window.Show();
        vm.SelectedPage = vm.Pages[0];
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static ToggleSwitch FindPrereleaseSwitch(Window window)
    {
        var label = LocalizationService.Instance.Translate("Settings.Updates.Prerelease");
        var toggle = window.GetVisualDescendants().OfType<ToggleSwitch>()
            .SingleOrDefault(t => AutomationProperties.GetName(t) == label);
        toggle.ShouldNotBeNull("Settings → Software Updates must offer the pre-release switch");
        return toggle!;
    }

    private static string? OutputDirectory()
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        return string.IsNullOrEmpty(root) ? null : Path.Combine(root, "prerelease-channel");
    }

    private static void Capture(Window window, string file)
    {
        var directory = OutputDirectory();
        if (directory == null) return;
        Directory.CreateDirectory(directory);
        var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull("render miss for settings-page capture");
        using (bitmap)
            ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file)).Length.ShouldBeGreaterThan(0);
    }

    private static void WriteManifest()
    {
        var directory = OutputDirectory();
        if (directory == null) return;
        ScreenshotArtifacts.WriteText(Path.Combine(directory, "manifest.json"), """
            [
              {"file": "01-updates-stable-channel.png", "caption": "Settings → Software Updates: 'Receive pre-release versions' is off by default (stable channel)."},
              {"file": "02-updates-prerelease-channel.png", "caption": "The switch on: the next update check also offers signed preview builds from dev."}
            ]
            """);
    }

    /// <summary>Settings page with a localized title and an ASCII icon (headless frames render emoji as tofu).</summary>
    private sealed class TestPage : LocalizedSettingsPage
    {
        public TestPage(string titleKey, object viewModel)
            : base(titleKey, LocalizationService.Instance) => ViewModel = viewModel;

        public override string Icon => "-";
        public override object ViewModel { get; }
    }

    private sealed class OfflineHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("") });
    }
}
