using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using CAP.Avalonia.Behaviors;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.PinGeometry;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP_Core.Export;
using CAP_Core.Solvers.Fdtd;
using CAP.Avalonia.Services.AddCustomComponent;
using Moq;
using Shouldly;
using UnitTests.ComponentSettings;
using Xunit;

namespace UnitTests.UI;

[Collection("LocalizationSingleton")]
public class Issue1782PinGeometryTests
{
    private const string Code = "import nazca as nd\n\ndef component():\n    with nd.Cell(name='my_component') as c:\n        nd.strt(length=0.5, width=0.5).put(0)\n        nd.Pin('a0').put(0, 0, 180)\n        nd.Pin('b0').put(20, 0, 0)\n    return c";
    private readonly List<object> _shots = [];

    [AvaloniaFact]
    public async Task EditorShowsPreviewDiagnosticsUnderlineAndRepair()
    {
        var language = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("en");
        try
        {
            var preview = Preview();
            var service = Service();
            service.Setup(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new FdtdCostEstimate { Success = true, EstimatedCredits = 1, SimulationCount = 2 });
            service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new FdtdSMatrixResult
                {
                    Success = true, Ports = ["a0", "b0"], Wavelengths = [1.55],
                    Entries = [new() { Key = "b0@0,a0@0", Values = [new System.Numerics.Complex(0.9, 0)] }]
                });
            await using var host = new PortWidthWarningHost(true, true, service.Object, () => preview);
            var editor = (NewComponentViewModel)host.Window.DataContext!;
            editor.SelectedBackend = GeometryBackend.Nazca;
            editor.Code = Code;
            editor.ComponentName = "Pin geometry check";
            Capture(host.Window, "initial", "The component editor is ready to preview the user's cell.");
            var work = editor.RunPreviewCommand.ExecuteAsync(null);
            work.IsCompleted.ShouldBeFalse("geometry checks yield the UI thread");
            await work;
            editor.HasPreview.ShouldBeTrue();
            var diagnostic = editor.Diagnostics.Single();
            diagnostic.Message.ShouldContain("'b0'");
            diagnostic.Message.ShouldContain("19.5 µm");
            diagnostic.Line.ShouldBe(7);
            AssertUnderline(host.Window, 7);
            Capture(host.Window, "preview-error", "The preview reports the misplaced pin below the code and underlines its declaration.");
            await host.Run.RecalculateSMatrixCommand.ExecuteAsync(null);
            host.Run.SolverStatus.ShouldBe(diagnostic.Message);
            service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(),
                It.IsAny<CancellationToken>()), Times.Never);
            service.Verify(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()), Times.Never);
            Capture(host.Window, "preflight", "FDTD stops before solving and shows the same pin diagnostic.");
            LocalizationService.Instance.SetLanguage("de");
            editor.Code = Code + "\n";
            await editor.RunPreviewCommand.ExecuteAsync(null);
            await host.Run.RecalculateSMatrixCommand.ExecuteAsync(null);
            editor.Diagnostics.Single().Message.ShouldContain("19,5 µm");
            Capture(host.Window, "german-diagnostic", "The existing editor displays the pin error and source underline in German.");
            LocalizationService.Instance.SetLanguage("en");

            editor.Code = Code.Replace("put(20, 0, 0)", "put(0.5, 0, 180)");
            editor.Diagnostics.ShouldBeEmpty();
            preview = Preview(0.5, 180);
            await editor.RunPreviewCommand.ExecuteAsync(null);
            editor.Diagnostics.Single().Message.ShouldContain("outward");
            Capture(host.Window, "inward", "The pin is now on the end face but points inward.");

            editor.Code = Code.Replace("nd.Pin('b0').put(20, 0, 0)", "nd.Pin('b0', width=0.8).put(0.5, 0, 0)");
            preview = Preview(0.5, width: 0.8);
            await editor.RunPreviewCommand.ExecuteAsync(null);
            editor.Diagnostics.Single().IsError.ShouldBeFalse();
            Capture(host.Window, "width-warning", "A declared width mismatch is shown as a warning.");

            editor.Code = Code.Replace("return c", "return missing");
            preview = NazcaPreviewResult.Fail("Traceback (most recent call last):\n  File \"<override>\", line 8, in component\nNameError: name 'missing' is not defined");
            await editor.RunPreviewCommand.ExecuteAsync(null);
            editor.Diagnostics.Single().Line.ShouldBe(8);
            AssertUnderline(host.Window, 8);
            Capture(host.Window, "python-error", "A Python traceback underlines the failing user-code line.");

            editor.Code = Code.Replace("put(20, 0, 0)", "put(0.5, 0, 0)");
            preview = Preview(0.5);
            await editor.RunPreviewCommand.ExecuteAsync(null);
            editor.Diagnostics.ShouldBeEmpty();
            AssertUnderline(host.Window, null);
            Capture(host.Window, "corrected", "After correcting the pin, the preview has no pin diagnostics.");
            await host.Run.RecalculateSMatrixCommand.ExecuteAsync(null);
            host.Run.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue(host.Run.SolverStatus);
            service.Verify(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()), Times.Once);
            service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
            Capture(host.Window, "estimate", "The repaired cell reaches one cloud estimate and waits for confirmation.");
            await host.Run.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null);
            host.HasResult().ShouldBeTrue(host.Run.SolverStatus);
            service.Verify(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()), Times.Once);
            service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
            Dispatcher.UIThread.RunJobs();
            host.Window.FindControl<ScrollViewer>("InspectorScroll")!.ScrollToEnd();
            Capture(host.Window, "solved", "Confirming the repaired cell publishes the result from exactly one solve.");
            WriteManifest();
        }
        finally { LocalizationService.Instance.SetLanguage(language); }
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task BothHostsBlockLocalAndCloudBeforeAnyExpensiveCall(bool definition, bool cloud)
    {
        var language = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("en");
        try
        {
            var service = Service();
            var local = new Mock<IFdtdSMatrixService>();
            local.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(FdtdAvailability.Available("ready"));
            await using var host = new PortWidthWarningHost(definition, cloud,
                cloud ? service.Object : local.Object, () => Preview());
            await host.Run.RecalculateSMatrixCommand.ExecuteAsync(null);
            host.Run.SolverStatus.ShouldContain("'b0'");
            host.Run.SolverStatus.ShouldContain("19.5 µm");
            host.Run.Cloud.IsAwaitingCloudConfirmation.ShouldBeFalse();
            service.Verify(s => s.EstimateCostAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<CancellationToken>()), Times.Never);
            service.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
            local.Verify(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
            if (!definition && cloud)
            {
                LocalizationService.Instance.SetLanguage("de");
                await host.Run.RecalculateSMatrixCommand.ExecuteAsync(null);
                host.Run.SolverStatus.ShouldContain("19,5 µm");
                Capture(host.Window, "instance-preflight", "The instance FDTD dialog blocks cloud estimation with a German pin diagnostic.", "11");
            }
        }
        finally { LocalizationService.Instance.SetLanguage(language); }
    }

    [AvaloniaTheory]
    [InlineData("en", "19.5")]
    [InlineData("de", "19,5")]
    [InlineData("es", "19,5")]
    [InlineData("ja", "19.5")]
    [InlineData("zh-Hans", "19.5")]
    public void DiagnosticsAreTranslatedInEverySupportedLanguage(string language, string distance)
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            LocalizationService.Instance.SetLanguage(language);
            var diagnostic = EditorDiagnostic.FromPreview(Code, Preview()).Single();
            diagnostic.Message.ShouldContain(distance + " µm");
            diagnostic.Message.ShouldContain("b0");
            foreach (var key in new[] { "Away", "NoEnd", "Inward", "Width" })
                LocalizationService.Instance.Translate("PinGeometry." + key).ShouldNotBe("PinGeometry." + key);
        }
        finally { LocalizationService.Instance.SetLanguage(previous); }
    }

    private static Mock<ComponentSettingsDialogCloudFlowTests.CloudService> Service()
    {
        var service = new Mock<ComponentSettingsDialogCloudFlowTests.CloudService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Available("ready"));
        return service;
    }

    private static Mock<IFdtdSMatrixService> LocalService()
    {
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(FdtdAvailability.Available("ready"));
        return service;
    }

    [AvaloniaFact]
    public async Task EditingDuringPreviewDoesNotPublishStaleDiagnostics()
    {
        await using var host = new PortWidthWarningHost(true, false, LocalService().Object, () => Preview());
        var editor = (NewComponentViewModel)host.Window.DataContext!;
        editor.Code = Code;
        var pending = editor.RunPreviewCommand.ExecuteAsync(null);
        pending.IsCompleted.ShouldBeFalse();
        editor.Code = Code.Replace("put(20, 0, 0)", "put(0.5, 0, 0)");
        await pending;
        editor.Diagnostics.ShouldBeEmpty();
        editor.HasPreview.ShouldBeFalse();
        editor.PreviewBitmap.ShouldBeNull();
    }

    private static NazcaPreviewResult Preview(double end = 20, double direction = 0, double? width = null) => new()
    {
        Success = true, XMin = 0, XMax = 0.5, YMin = -0.25, YMax = 0.25,
        Pins = [new() { Name = "a0", Angle = 180 }, new() { Name = "b0", X = end, Angle = direction, Width = width }],
        Polygons = [new() { Layer = 1, Vertices = [(0, -0.25), (0.5, -0.25), (0.5, 0.25), (0, 0.25)] }]
    };

    private static void AssertUnderline(Window window, int? line)
    {
        Dispatcher.UIThread.RunJobs();
        var editor = window.GetVisualDescendants().OfType<TextEditor>().Single();
        var marked = EditorDiagnosticsBehavior.GetDiagnostics(editor)!;
        if (line == null) marked.ShouldBeEmpty();
        else marked.Single().Line.ShouldBe(line);
    }

    private void Capture(Window window, string name, string caption, string? number = null)
    {
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var directory = Path.Combine(root, "issue-1782");
        Directory.CreateDirectory(directory);
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var file = $"{number ?? (_shots.Count + 1).ToString("00")}-{name}.png";
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, file)).Length.ShouldBeGreaterThan(0);
        _shots.Add(new { file, caption });
    }

    private void WriteManifest()
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        _shots.Add(new { file = "11-instance-preflight.png", caption = "The instance FDTD dialog blocks cloud estimation with a German pin diagnostic." });
        File.WriteAllText(Path.Combine(root, "issue-1782", "manifest.json"),
            JsonSerializer.Serialize(_shots, new JsonSerializerOptions { WriteIndented = true }));
    }
}
