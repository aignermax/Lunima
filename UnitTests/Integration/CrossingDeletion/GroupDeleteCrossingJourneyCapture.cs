using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.Views.Shell;
using Shouldly;
using UnitTests.UI;

namespace UnitTests.Integration;

internal sealed class GroupDeleteCrossingJourneyCapture(MainViewModel main)
{
    private readonly List<object> _manifest = [];

    internal async Task CaptureAsync(string file, string caption)
    {
        var directory = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        main.Home.IsHomeVisible = false;
        await main.RunDesignChecksCommand.ExecuteAsync(null);
        main.BottomPanel.Analysis.OpenChecks();
        main.BottomPanel.Analysis.SetDockHeight(260);
        var window = new Window
        {
            Width = 1920, Height = 1080,
            Content = new MainShellView { DataContext = main }
        };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            main.ZoomToFit(1400, 620);
            ScreenshotArtifacts.SettleAnimations();
            using var bitmap = window.CaptureRenderedFrame();
            bitmap.ShouldNotBeNull();
            ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file));
            _manifest.Add(new { file, caption });
            ScreenshotArtifacts.WriteText(Path.Combine(directory, "manifest.json"),
                JsonSerializer.Serialize(_manifest, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
