using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Export.PythonEnvironmentManager;
using CAP_Core.Export.PythonEnvironmentManager;
using UnitTests.Export.PythonEnvironmentManager;
using Shouldly;

namespace UnitTests.UI.Flows;

/// <summary>The first-start Python setup is visible, cancellable and resumable from the status bar.</summary>
[Collection("LocalizationSingleton")]
public class PythonSetupStatusBarJourneyTests
{
    [AvaloniaFact]
    public async Task StatusBar_ShowsPercent_CancelThenResumeActivatesEnvironment()
    {
        var folder = Path.Combine(Path.GetTempPath(), "python-statusbar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var prefs = new UserPreferencesService(Path.Combine(folder, "prefs.json"));
            var registry = new PythonEnvironmentRegistry(Path.Combine(folder, "envs.json"));
            registry.OnActiveEnvironmentChanged = prefs.SetCustomPythonPath;
            var installer = new FakePythonProvisioner();
            var startup = new PythonStartupViewModel(registry, prefs, installer,
                new CAP_Core.Export.Contracts.ManagedPythonEnvironmentOptions(folder));
            using var host = new UiFlowTestHost(pythonStartup: startup, preferences: prefs);

            var attempt = startup.StartOnceAsync();
            ((IProgress<PythonSetupProgress>)installer.Progress!).Report(new PythonSetupProgress(45));
            UiInput.RunJobs();
            var field = UiInput.Named<StackPanel>(host.Window, "PythonSetupProgressField")!;
            field.IsEffectivelyVisible.ShouldBeTrue();
            UiInput.Descendants<TextBlock>(field)
                .Select(t => string.Concat(t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? []))
                .ShouldContain(text => text.Contains("45%"));
            SaveShot(host, "python-setup-statusbar-running");

            UiInput.Click(host.Window, UiInput.Named<Button>(host.Window, "PythonSetupCancelButton")!);
            await attempt;
            UiInput.RunJobs();
            field.IsEffectivelyVisible.ShouldBeFalse();
            var resume = UiInput.Named<Button>(host.Window, "PythonSetupResumeChip")!;
            resume.IsEffectivelyVisible.ShouldBeTrue();
            registry.GetActive().ShouldBeNull();

            installer.Completion = new();
            UiInput.Click(host.Window, resume);
            installer.Installs.ShouldBe(2);
            installer.Finish();
            await startup.RetryCommand.ExecutionTask!;
            UiInput.RunJobs();
            resume.IsEffectivelyVisible.ShouldBeFalse();
            UiInput.Named<Button>(host.Window, "PythonSetupFailedChip")!.IsEffectivelyVisible.ShouldBeFalse();
            registry.GetActive().ShouldNotBeNull();
        }
        finally { Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task StatusBar_ShowsFailureChip_ThatOpensTheEnvironmentManager()
    {
        var folder = Path.Combine(Path.GetTempPath(), "python-statusbar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var prefs = new UserPreferencesService(Path.Combine(folder, "prefs.json"));
            var registry = new PythonEnvironmentRegistry(Path.Combine(folder, "envs.json"));
            var installer = new FakePythonProvisioner();
            var startup = new PythonStartupViewModel(registry, prefs, installer,
                new CAP_Core.Export.Contracts.ManagedPythonEnvironmentOptions(folder));
            using var host = new UiFlowTestHost(pythonStartup: startup, preferences: prefs);

            var attempt = startup.StartOnceAsync();
            installer.Completion.SetException(new IOException("Offline"));
            await attempt;
            UiInput.RunJobs();
            var failed = UiInput.Named<Button>(host.Window, "PythonSetupFailedChip")!;
            failed.IsEffectivelyVisible.ShouldBeTrue();
            ToolTip.GetTip(failed).ShouldBe("Offline");
            failed.Command.ShouldBeSameAs(host.Vm.OpenPreviewPythonSettingsCommand);
            SaveShot(host, "python-setup-statusbar-failed");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void SaveShot(UiFlowTestHost host, string name)
    {
        if (Environment.GetEnvironmentVariable("UI_SHOT_DIR") is not { Length: > 0 } shots) return;
        Directory.CreateDirectory(shots);
        ScreenshotArtifacts.SettleAnimations();
        using var frame = host.Window.CaptureRenderedFrame();
        ScreenshotArtifacts.SavePng(frame!, Path.Combine(shots, name + ".png"));
    }
}
