using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.FieldView;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Preferences;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.Solvers;
using CAP_Core.Solvers.Fdtd.Setup;
using Moq;
using Shouldly;
using UnitTests.Solvers.Fdtd.FieldView;
using UnitTests.Solvers.Fdtd.Setup;
using Xunit;

namespace UnitTests.UI;

[Collection("LocalizationSingleton")]
[Trait("Category", "UiScreenshots")]
public class Issue1755FdtdSetupScreenshotTests
{
    [AvaloniaFact]
    public async Task PreviewJourney_AndFieldOverlay()
    {
        var language = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("de");
        try
        {
            await CaptureBackend(false);
            await CaptureBackend(true);
            var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
            if (!string.IsNullOrEmpty(root))
                File.WriteAllText(Path.Combine(root, "issue-1755", "manifest.json"),
                    JsonSerializer.Serialize(_shots, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { LocalizationService.Instance.SetLanguage(language); }
    }

    private async Task CaptureBackend(bool cloud)
    {
        var service = new Mock<IFdtdSMatrixService>(MockBehavior.Strict);
        if (cloud) service.As<IFdtdCostEstimator>();
        var release = new TaskCompletionSource<FdtdSMatrixResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.As<IFdtdSetupService>().Setup(s => s.PreviewSetupAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
            .Returns((FdtdSMatrixRequest _, CancellationToken _) =>
            {
                Dispatcher.UIThread.CheckAccess().ShouldBeFalse();
                entered.TrySetResult();
                return release.Task;
            });
        using var selection = new FdtdBackendSelectionViewModel(new FdtdBackendRegistry(
            new Dictionary<FdtdBackendType, IFdtdSMatrixService>
            { [cloud ? FdtdBackendType.Tidy3D : FdtdBackendType.MeepDocker] = service.Object },
            Mock.Of<IFdtdPreferences>()));
        var vm = FdtdSetupCommandTests.Create(service, selection);
        var panel = FdtdRunSurfaceHost.Create(vm.FdtdRun);
        var window = new Window { Width = FdtdRunSurfaceHost.Width, Height = FdtdRunSurfaceHost.Height, Content = panel };
        window.Show();
        try
        {
            if (!cloud) Capture(window, "initial", "Aufbau prüfen ist vor dem ersten Solverlauf erreichbar.");
            var task = vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
            task.IsCompleted.ShouldBeFalse();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (!cloud) Capture(window, "busy", "Der Aufbau wird erstellt und kann abgebrochen werden.");
            release.SetResult(new FdtdSMatrixResult { Success = true, Setup = FdtdSetupTests.Setup(cloud ? "tidy3d" : "meep") });
            await task.WaitAsync(TimeSpan.FromSeconds(10));
            // The viewer only lays out (and so builds) the light-field panel once it has content.
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            // The 3D view has its own slice canvas; the setup overlay is on the light-field map.
            var canvas = panel.GetVisualDescendants().OfType<FdtdFieldCanvas>()
                .Single(c => c.FindAncestorOfType<FdtdVolumePanel>() == null);
            canvas.Setup.ShouldBeSameAs(vm.FdtdRun.FieldView.Setup);
            canvas.PreviewOutline!.Count.ShouldBeGreaterThan(0);
            Capture(window, cloud ? "tidy3d-preview" : "meep-preview", cloud
                ? "Die lokale Tidy3D-Vorschau zeigt Quelle, Monitore und PML ohne Cloud-Auftrag."
                : "Die Meep-Vorschau zeigt Quelle, Monitore und PML über der Geometrie.");
            if (cloud)
            {
                entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                service.As<IFdtdSetupService>().Setup(s => s.PreviewSetupAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
                    .Returns(async (FdtdSMatrixRequest _, CancellationToken ct) =>
                    {
                        entered.SetResult();
                        await Task.Delay(Timeout.Infinite, ct);
                        return new FdtdSMatrixResult();
                    });
                task = vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                vm.FdtdRun.CancelRunCommand.Execute(null);
                await task.WaitAsync(TimeSpan.FromSeconds(10));
                vm.FdtdRun.IsComputing.ShouldBeFalse();
                Capture(window, "cancelled", "Nach dem Abbruch bleibt die letzte erfolgreiche Vorschau sichtbar.");
                service.As<IFdtdSetupService>().Setup(s => s.PreviewSetupAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new FdtdSMatrixResult { Success = false });
                await vm.FdtdRun.PreviewSetupCommand.ExecuteAsync(null);
                vm.FdtdRun.IsComputing.ShouldBeFalse();
                vm.FdtdRun.FieldView.HasSetup.ShouldBeTrue();
                Capture(window, "unavailable", "Ein fehlgeschlagener Aufbau wird direkt im bestehenden Run-Panel erklärt.");
                return;
            }
            vm.FdtdRun.Mode.Is3DMode = true;
            vm.FdtdRun.FieldView.ShowPreview(FdtdSetupTests.Setup("meep3d"), SyntheticFieldFactory.Bend().Outline, "Meep 3D");
            Capture(window, "meep-3d-preview", "Die 3D-Vorschau zeigt den Aufbau auf der Kernebene.");
            vm.FdtdRun.Mode.Is3DMode = false;
            vm.FdtdRun.SolverStatus = string.Empty;
            await vm.FdtdRun.FieldView.ShowAsync(SyntheticFieldFactory.Bend() with { Setup = FdtdSetupTests.Setup() }, null);
            Capture(window, "meep-field", "Das Meep-Feld und der Aufbau verwenden dieselben Koordinaten.");
            vm.FdtdRun.FieldView.ShowSetup = false;
            Dispatcher.UIThread.RunJobs();
            canvas.ShowSetup.ShouldBeFalse();
            vm.FdtdRun.FieldView.ShowSetupDetails.ShouldBeFalse();
            Capture(window, "overlay-hidden", "Aufbau anzeigen blendet die Annotationen für eine klare Feldansicht aus.");
        }
        finally { await vm.StopAsync(); window.Close(); }
    }

    private readonly List<object> _shots = new();

    private void Capture(Window window, string name, string caption)
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var directory = Path.Combine(root, "issue-1755");
        Directory.CreateDirectory(directory);
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var file = $"{_shots.Count + 1:00}-{name}.png";
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file)).Length.ShouldBeGreaterThan(0);
        _shots.Add(new { file, caption });
    }
}
