using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.HelpAnimations;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.Views.Panels;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.UI;

/// <summary>
/// The Link tab of the Analysis dock, headless, on the shipped "Optical Interconnect - Chiplet
/// Link" example: the result with verdict and summary, the per-receiver loss breakdown expanded,
/// the German UI and the help flyout's power staircase. PNGs + manifest land in
/// <c>docs/pr-media/issue-1845/</c> with <c>CAP_UPDATE_PR_MEDIA=1</c> (a temp dir otherwise).
/// </summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class LinkAnalysisScreenshotTests
{
    private const int CaptureAttempts = 3;
    private const string ExampleFile = "Optical Interconnect - Chiplet Link.lun";
    private const int DockWidth = 1180;
    private const int DockHeight = 640;

    private sealed record ManifestEntry(string File, string Caption);

    [AvaloniaFact]
    public async Task CaptureLinkTab()
    {
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1845");
        Directory.CreateDirectory(dir);
        foreach (var stale in Directory.GetFiles(dir, "*.png"))
            File.Delete(stale);
        var manifest = new List<ManifestEntry>();
        try
        {
            LocalizationService.Instance.SetLanguage("en");
            var vm = await LoadExample();
            await RunLink(vm);
            CaptureDock(vm, Path.Combine(dir, "01-link-tab-result.png"), manifest, expandBreakdown: false,
                "Link tab on the shipped Optical Interconnect example: PASS verdict, summary line (bit rate, BER, Q, "
                + "margin, pJ/bit), the receiver row, energy per bit split into laser / modulator / receiver and the "
                + "required launch power.");
            CaptureDock(vm, Path.Combine(dir, "02-link-tab-loss-breakdown.png"), manifest, expandBreakdown: true,
                "Same run with the receiver's loss breakdown expanded: every element of each path with its source label.");

            LocalizationService.Instance.SetLanguage("de");
            await RunLink(vm);
            CaptureDock(vm, Path.Combine(dir, "03-link-tab-german.png"), manifest, expandBreakdown: false,
                "German UI of the Link tab.");
        }
        finally
        {
            LocalizationService.Instance.SetLanguage("en");
        }

        CaptureHelp(Path.Combine(dir, "04-link-help-flyout.png"), manifest,
            "Help (?) flyout: the power staircase from laser to detector; the dashed line is the power needed for the "
            + "target BER and the green bar the margin.");

        ScreenshotArtifacts.WriteText(Path.Combine(dir, "manifest.json"),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            }));
        manifest.Count.ShouldBe(4);
    }

    private static async Task<MainViewModel> LoadExample()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var path = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), ExampleFile);
        (await vm.FileOperations.LoadDesignFromPathAsync(path)).ShouldBeTrue();
        await vm.FileOperations.PostLoadRouting;
        vm.BottomPanel.Analysis.ShowAllTabs = true;
        vm.BottomPanel.Analysis.IsVisible = true;
        vm.BottomPanel.Analysis.DockHeight = DockHeight;
        return vm;
    }

    private static async Task RunLink(MainViewModel vm)
    {
        var link = vm.BottomPanel.Analysis.Link;
        await link.RunLinkAnalysisCommand.ExecuteAsync(null);
        link.HasResult.ShouldBeTrue(link.StatusText);
        link.IsPassing.ShouldBeTrue(link.SummaryText);
    }

    private static void CaptureDock(MainViewModel vm, string path, List<ManifestEntry> manifest,
        bool expandBreakdown, string caption)
    {
        var dock = new AnalysisDockPanel { DataContext = vm };
        var window = new Window { Width = DockWidth, Height = DockHeight, Content = dock };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var tab = window.GetLogicalDescendants().OfType<TabItem>().Single(t => t.Name == "LinkTab");
            tab.IsSelected = true;
            Dispatcher.UIThread.RunJobs();
            if (expandBreakdown)
            {
                foreach (var expander in window.GetVisualDescendants().OfType<Expander>().Where(e => e.Name == "BreakdownExpander"))
                    expander.IsExpanded = true;
                Dispatcher.UIThread.RunJobs();
            }
            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            texts.ShouldContain(t => t.Contains("pJ/bit"), string.Join(" | ", texts));
            Save(window, path);
            manifest.Add(new ManifestEntry(Path.GetFileName(path), caption));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void CaptureHelp(string path, List<ManifestEntry> manifest, string caption)
    {
        var window = new Window { Width = 440, Height = 470, Content = new LinkHelpFlyout() };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            foreach (var animation in window.GetVisualDescendants().OfType<HelpAnimationBase>())
                animation.Progress = LinkBudgetStaircaseAnimation.ShowcasePhases[^1];
            Save(window, path);
            manifest.Add(new ManifestEntry(Path.GetFileName(path), caption));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void Save(Window window, string path)
    {
        ScreenshotArtifacts.SettleAnimations();
        WriteableBitmap? bitmap = null;
        for (var attempt = 0; attempt < CaptureAttempts; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            var frame = window.CaptureRenderedFrame();
            if (frame == null)
                continue;
            bitmap?.Dispose();
            bitmap = frame;
        }

        bitmap.ShouldNotBeNull($"CaptureRenderedFrame stayed null after {CaptureAttempts} attempts for {path}");
        using (bitmap)
        {
            ScreenshotArtifacts.SavePng(bitmap, path);
        }
    }
}
