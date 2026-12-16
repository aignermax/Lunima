using CAP.Avalonia.Services;
using CAP.Avalonia.Services.NativeGdsExport;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Export.NativeGds;
using CAP_Core.Components.Connections;
using CAP_Core.Components.Core;
using CAP_Core.Export.NativeGds;
using CAP_Core.Routing.InterconnectRouting;
using CAP_Core.Routing.MetalRouting;
using CAP_DataAccess.Import.Gds;
using Moq;
using Shouldly;
using Xunit;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.Export.NativeGds;

/// <summary>
/// Failure handling of the native export: the menu never crashes the app, never opens two
/// save dialogs, unreadable GDS sources fall back to placeholders, and a write is atomic.
/// </summary>
public class NativeGdsExportViewModelTests
{
    private static DesignCanvasViewModel CanvasWithOnePart()
    {
        var canvas = new DesignCanvasViewModel();
        var part = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        part.NazcaFunctionName = "demo_pdk.wg";
        canvas.Components.Add(new ComponentViewModel(part));
        return canvas;
    }

    private static NativeGdsExportViewModel ViewModel(NativeGdsExportService service, DesignCanvasViewModel canvas, IFileDialogService? dialogs = null)
    {
        var vm = new NativeGdsExportViewModel(service, canvas);
        vm.Connect(() => dialogs, () => Array.Empty<CAP.Avalonia.ViewModels.Library.ComponentTemplate>(),
            () => new InterconnectSettings(), () => MetalRoutingSpec.Default, _ => { });
        return vm;
    }

    private static string TempDirectory() =>
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunima-native-vm-" + Guid.NewGuid().ToString("N"))).FullName;

    [AvaloniaFact]
    public async Task SecondClickWhileTheSaveDialogIsOpen_DoesNotOpenASecondDialog()
    {
        var pending = new TaskCompletionSource<string?>();
        var dialogs = new Mock<IFileDialogService>();
        dialogs.Setup(d => d.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(pending.Task);
        var vm = ViewModel(new NativeGdsExportService(new GdsSourceReader()), CanvasWithOnePart(), dialogs.Object);

        var first = vm.ExportOrCancelCommand.ExecuteAsync(null);
        var second = vm.ExportOrCancelCommand.ExecuteAsync(null);
        pending.SetResult(null);
        await Task.WhenAll(first, second);

        dialogs.Verify(d => d.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [AvaloniaFact]
    public async Task UnexpectedExceptionFromTheExport_IsReported_NotThrown()
    {
        var service = new Mock<NativeGdsExportService>(new GdsSourceReader());
        service.Setup(s => s.ExportAsync(It.IsAny<NativeGdsSnapshot>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NullReferenceException("boom"));
        var vm = ViewModel(service.Object, CanvasWithOnePart());

        var result = await vm.ExportToAsync(Path.Combine(Path.GetTempPath(), "never.gds"));

        result.ShouldBeNull();
        vm.IsExporting.ShouldBeFalse();
        vm.StatusText.ShouldContain("boom");
    }

    [Fact]
    public async Task AnyReaderFailure_FallsBackToAPlaceholder_WithAWarning()
    {
        var reader = new Mock<IGdsSourceReader>();
        reader.Setup(r => r.ReadBytesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NullReferenceException("reader bug"));
        var part = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        part.NazcaFunctionName = "nazca_imported";
        var input = new NativeGdsDesignInput
        {
            Components = new[] { part }, Connections = Array.Empty<WaveguideConnection>(),
            CellSources = new Dictionary<Component, GdsCellSource> { [part] = new("imported.gds", "TOP") },
        };

        var (bytes, report) = await new NativeGdsExportService(reader.Object).BuildAsync(new NativeGdsSnapshot(NativeGdsDesignCapture.Capture(input)));

        bytes.ShouldNotBeEmpty();
        report.PlaceholderComponents.ShouldBe(new[] { "nazca_imported" });
        report.Warnings.ShouldContain(w => w.Contains("reader bug") && w.Contains("placeholder"));
    }

    [Fact]
    public async Task Export_ReplacesTheTargetAtomically_AndLeavesNoTemporaryFile()
    {
        var folder = TempDirectory();
        try
        {
            var path = Path.Combine(folder, "chip.gds");
            await File.WriteAllTextAsync(path, "old content");
            var part = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
            var input = new NativeGdsDesignInput { Components = new[] { part }, Connections = Array.Empty<WaveguideConnection>() };
            var service = new NativeGdsExportService(new GdsSourceReader());

            var result = await service.ExportAsync(new NativeGdsSnapshot(NativeGdsDesignCapture.Capture(input)), path);

            File.ReadAllBytes(path).LongLength.ShouldBe(result.ByteCount);
            Directory.GetFiles(folder).ShouldBe(new[] { path });
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
