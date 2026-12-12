using System.Numerics;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_DataAccess.Persistence.PIR;
using Moq;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Component settings dialogs wired to a mocked FDTD service and a real field store.</summary>
internal static class FieldDialogTestFactory
{
    /// <summary>A dialog whose FDTD runs return the next result of <paramref name="results"/>.</summary>
    public static ComponentSettingsDialogViewModel Create(FdtdFieldStore store, params FdtdSMatrixResult[] results)
    {
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var service = new Mock<IFdtdSMatrixService>();
        service.Setup(s => s.CheckAvailabilityAsync(It.IsAny<CancellationToken>()))
               .ReturnsAsync(FdtdAvailability.Available("ready"));
        var queue = new Queue<FdtdSMatrixResult>(results);
        service.Setup(s => s.SolveAsync(It.IsAny<FdtdSMatrixRequest>(), It.IsAny<IProgress<string>?>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(() => queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: service.Object, fieldStore: store),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new FdtdSMatrixRequest()));
        vm.Configure("comp", "comp", "Bend", new Dictionary<string, ComponentSMatrixData>(),
            liveComponent: component, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        return vm;
    }

    /// <summary>A run of the test component ("in"/"out") whose field reports |S21|² = 0.8 at 1550 nm.</summary>
    public static FdtdSMatrixResult ResultWithField() => Result(SyntheticFieldFactory.Bend() with
    {
        PortPower = new FdtdFieldPortPower("in", "out", 1.55, 1, 0.99, 1, 0.8),
    });

    /// <summary>The same S-matrix without a field (a Tidy3D run, or a failed capture).</summary>
    public static FdtdSMatrixResult ResultWithoutField(string? fieldError = null) => Result(null, fieldError);

    private static FdtdSMatrixResult Result(FdtdFieldData? field, string? fieldError = null)
    {
        var s21 = new Complex(Math.Sqrt(0.8), 0);
        return new FdtdSMatrixResult
        {
            Success = true,
            Ports = new[] { "in", "out" },
            Wavelengths = new[] { 1.55 },
            Entries = new[]
            {
                new FdtdSEntry { Key = "out@0,in@0", Values = new[] { s21 } },
                new FdtdSEntry { Key = "in@0,out@0", Values = new[] { s21 } },
            },
            Field = field,
            FieldError = fieldError,
        };
    }

    /// <summary>A fresh store directory under the temp folder; delete it with <see cref="Cleanup"/>.</summary>
    public static string TempStoreDirectory() =>
        Path.Combine(Path.GetTempPath(), "lunima-field-dialog-" + Guid.NewGuid().ToString("N"));

    /// <summary>Removes a store directory created by <see cref="TempStoreDirectory"/>.</summary>
    public static void Cleanup(string dir)
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    /// <summary>Polls until <paramref name="condition"/> holds (dialog work runs asynchronously).</summary>
    public static async Task WaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10);
        if (!condition())
            throw new TimeoutException("condition not reached");
    }
}
