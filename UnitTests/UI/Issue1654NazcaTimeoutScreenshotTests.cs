using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Export;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Shell.Hosting;
using CAP_Core.Export;
using CAP_Core.Export.Contracts;
using Shouldly;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// Visual documentation for issue #1654: a Nazca check that runs past its deadline is shown
/// as "not confirmed / timed out" (with the interpreter path) on the existing Settings → GDS
/// Export page and in the existing GDS preflight dialog, in English and German, instead of
/// "no Python with Nazca found". PNGs + manifest.json land in <c>docs/pr-media/issue-1654/</c>
/// with <c>CAP_UPDATE_PR_MEDIA=1</c> (a temp folder otherwise).
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class Issue1654NazcaTimeoutScreenshotTests
{
    private static readonly PythonProbeTimeout SlowProbe =
        new("/Users/you/nazca-venv/bin/python3", "nazca", TimeSpan.FromSeconds(20));

    private sealed record ManifestEntry(string File, string Caption);

    [AvaloniaFact]
    public async Task CaptureTimeoutStatusAndPreflight_InEnglishAndGerman()
    {
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1654");
        Directory.CreateDirectory(dir);
        foreach (var stale in Directory.GetFiles(dir, "*.png"))
            File.Delete(stale);

        var manifest = new List<ManifestEntry>();
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            var shot = 1;
            foreach (var language in new[] { SupportedLanguage.English, SupportedLanguage.German })
            {
                LocalizationService.Instance.SetLanguage(language.Code);
                await using var gds = new GdsExportViewModel(new TimedOutProbeService(), new PythonDiscoveryService());
                gds.GenerateGdsEnabled = true;
                await gds.CheckEnvironmentAsync();
                gds.NazcaStatus.ShouldContain(SlowProbe.PythonPath);

                var settings = new SettingsWindow
                {
                    DataContext = new SettingsWindowViewModel(new ISettingsPage[] { new GdsPage(gds) }),
                };
                Capture(settings, dir, $"{shot++:00}-settings-gds-export-{language.Code}.png",
                    $"Settings → GDS Export ({language.EnglishName}): Python answered, the Nazca check timed out after 20 s; the status says so and names the interpreter instead of claiming Nazca is missing.",
                    manifest);

                var box = new CapturingMessageBox();
                await gds.PreflightGdsAsync(box);
                var (content, _) = MessageBoxService.BuildChoiceContent(box.Message!, box.Buttons!, _ => { },
                    Avalonia.Layout.HorizontalAlignment.Right);
                var dialog = WindowDialogPresenter.CreateWindow(new ShellDialogRequest(box.Title!, content) { Width = 480 });
                Capture(dialog, dir, $"{shot++:00}-export-preflight-{language.Code}.png",
                    $"Export preflight dialog ({language.EnglishName}) after the same timeout: localized title, text and buttons; the Python and Nazca lines carry the actual check result.",
                    manifest);
            }
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previous);
        }

        ScreenshotArtifacts.WriteText(Path.Combine(dir, "manifest.json"),
            System.Text.Json.JsonSerializer.Serialize(manifest, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Capture(Window window, string dir, string file, string caption, List<ManifestEntry> manifest)
    {
        window.Show();
        try
        {
            // Headless layout and composition need explicit frames before capture.
            for (var frame = 0; frame < 5; frame++)
            {
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }
            var bitmap = window.CaptureRenderedFrame();
            bitmap.ShouldNotBeNull($"render miss for {file}");
            using (bitmap)
                ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(dir, file)).Length.ShouldBeGreaterThan(0);
            manifest.Add(new ManifestEntry(file, caption));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>The probe result the service reports when Python answers but the Nazca check times out.</summary>
    private sealed class TimedOutProbeService : GdsExportService
    {
        protected override Task<PythonEnvironmentInfo> ProbeEnvironmentAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new PythonEnvironmentInfo
            {
                PythonAvailable = true, PythonVersion = "3.12.4",
                ProbeError = SlowProbe.Message, ProbeTimeout = SlowProbe,
            });
    }

    /// <summary>The real Settings → GDS Export page title, with an ASCII icon (headless frames render emoji as boxes).</summary>
    private sealed class GdsPage(GdsExportViewModel viewModel)
        : LocalizedSettingsPage("Settings.Section.GdsExport", LocalizationService.Instance)
    {
        public override string Icon => "-";
        public override object ViewModel { get; } = viewModel;
    }

    private sealed class CapturingMessageBox : IMessageBoxService
    {
        public string? Message { get; private set; }
        public string? Title { get; private set; }
        public IReadOnlyList<string>? Buttons { get; private set; }

        public Task<SavePromptResult> ShowSavePromptAsync(string message, string title) =>
            Task.FromResult(SavePromptResult.Cancel);

        public Task<int> ShowChoicePromptAsync(string message, string title, IReadOnlyList<string> buttonLabels)
        {
            (Message, Title, Buttons) = (message, title, buttonLabels);
            return Task.FromResult(2);
        }
    }
}
