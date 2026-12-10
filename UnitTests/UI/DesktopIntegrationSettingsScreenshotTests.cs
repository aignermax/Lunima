using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.ViewModels.Settings.DesktopIntegration;
using CAP.Avalonia.Views;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Visual documentation of Settings → Links and files (docs/DESKTOP-HANDOFF.md): this copy
/// registered, another copy registered, and a partial registration. PNGs land in
/// <c>docs/pr-media/desktop-handoff/</c> with <c>CAP_UPDATE_PR_MEDIA=1</c> (a temp folder otherwise).
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class DesktopIntegrationSettingsScreenshotTests
{
    [AvaloniaFact]
    public async Task CaptureLinksAndFilesPage()
    {
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("desktop-handoff");
        Directory.CreateDirectory(dir);
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            await CaptureAsync(dir, "settings-links-this-copy-en.png", SupportedLanguage.English,
                new ShellRegistrationStatus(ShellRegistrationState.ThisCopy, "/home/you/Lunima/Lunima"));
            await CaptureAsync(dir, "settings-links-other-copy-de.png", SupportedLanguage.German,
                new ShellRegistrationStatus(ShellRegistrationState.OtherCopy, @"C:\Program Files\Lunima\CAP.Desktop.exe"));
            await CaptureAsync(dir, "settings-links-partial-en.png", SupportedLanguage.English,
                new ShellRegistrationStatus(ShellRegistrationState.ThisCopy, "/home/you/Lunima/Lunima",
                    "xdg-mime: x-scheme-handler/lunima opens with 'other.desktop'"));
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previous);
        }
    }

    private static async Task CaptureAsync(string dir, string file, SupportedLanguage language, ShellRegistrationStatus status)
    {
        LocalizationService.Instance.SetLanguage(language.Code);
        var vm = new DesktopIntegrationSettingsViewModel(new FixedRegistration(status));
        if (vm.RefreshCommand.ExecutionTask is { } loading)
            await loading;
        var window = new SettingsWindow
        {
            DataContext = new SettingsWindowViewModel(new ISettingsPage[] { new LinksPage(vm) }),
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            using var bitmap = window.CaptureRenderedFrame();
            bitmap.ShouldNotBeNull($"render miss for {file}");
            ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(dir, file)).Length.ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private sealed class LinksPage(DesktopIntegrationSettingsViewModel viewModel)
        : LocalizedSettingsPage("Settings.Section.DesktopIntegration", LocalizationService.Instance)
    {
        public override string Icon => "-";
        public override object ViewModel { get; } = viewModel;
    }

    private sealed class FixedRegistration(ShellRegistrationStatus status) : IShellRegistration
    {
        public Task<ShellRegistrationStatus> QueryAsync(CancellationToken cancellationToken = default) => Task.FromResult(status);

        public Task<ShellRegistrationStatus> RegisterAsync(CancellationToken cancellationToken = default) => Task.FromResult(status);
    }
}
