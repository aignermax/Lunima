using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Views.Panels;
using CAP.Avalonia.Services.Localization;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Simulation.AbsolutePower;
using Xunit;

namespace UnitTests.UI;

public class ReceiverNoiseScreenshotTests
{
    [AvaloniaFact]
    public async Task CaptureReceiverAssumptionsInExistingEyePanel()
    {
        var directory = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        LocalizationService.Instance.SetLanguage("en");
        var fixture = new AbsolutePowerCircuit();
        var source = fixture.AddSource(0.01);
        var receiver = fixture.AddSource(1);
        receiver.Name = "Receiver A";
        receiver.LaserEnabled = false;
        receiver.Photodetector = new(0.8, 10, -20, 25e9, 1e-12, 1550, "custom", "Measured receiver A");
        fixture.Connect(source, 1, receiver, 0);
        var unrelated = fixture.AddSource(1);
        fixture.Canvas.Components.Single(vm => vm.Component == unrelated).LaserConfig!.RinDbPerHz = -100;
        var main = MainViewModelTestHelper.CreateMainViewModel();
        var eye = main.BottomPanel.Analysis.Eye;
        eye.Configure(fixture.Canvas);
        var window = new Window { Width = 1040, Height = 720,
            Content = new EyeDiagramPanel { DataContext = main } };
        window.Show();
        try
        {
            await eye.RunEyeAnalysisCommand.ExecuteAsync(null);
            eye.HasResult.ShouldBeTrue(eye.StatusText);
            eye.ReceiverText.ShouldContain("-145.00 dB/Hz");
            Capture("02-receiver-assumptions.png");
            fixture.Canvas.Components.Single(vm => vm.Component == source).LaserConfig!.OutputPowerMw = 1;
            await eye.RunEyeAnalysisCommand.ExecuteAsync(null);
            eye.HasResult.ShouldBeTrue(eye.StatusText);
            eye.ReceiverText.ShouldContain("1.000E-003 W");
            Capture("03-increased-received-power.png");
            File.WriteAllText(Path.Combine(directory, "manifest.json"), """
                [
                  {"file":"02-receiver-assumptions.png","caption":"Receiver A shows absolute power and the assumptions used for BER."},
                  {"file":"03-increased-received-power.png","caption":"Increasing received power opens the eye with the same receiver assumptions."}
                ]
                """);
        }
        finally { window.Close(); await eye.StopAsync(); }

        void Capture(string name)
        {
            ScreenshotArtifacts.SettleAnimations();
            using var bitmap = window.CaptureRenderedFrame();
            bitmap.ShouldNotBeNull();
            ScreenshotArtifacts.SavePng(bitmap, Path.Combine(directory, name));
        }
    }
}
