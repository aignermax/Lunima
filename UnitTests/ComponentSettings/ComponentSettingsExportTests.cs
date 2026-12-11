using System.Globalization;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.Library;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP_DataAccess.Import;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.ComponentSettings;

public sealed class ComponentSettingsExportTests
{
    [Fact]
    public async Task Export_WithoutFileDialog_IsDisabledForDefinitionRuns()
    {
        await using var vm = new ComponentSettingsDialogViewModel(
            global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), null, matrixWriter: new SMatrixFile());
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        vm.Configure("key", "key", "Test", new(), effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: component.GetAllPins());
        vm.HasEffectiveEntries.ShouldBeTrue();
        vm.ExportSMatrixCommand.CanExecute(null).ShouldBeFalse();
        await vm.ExportSMatrixCommand.ExecuteAsync(null);
        vm.StatusText.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Export_ResolvesParameterOnlyModels_ButRejectsFieldDependentModels(bool fieldDependent)
    {
        LocalizationService.Instance.SetLanguage("en");
        var files = new Mock<IFileDialogService>();
        files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync("unused.smatrix");
        ComponentSMatrixData? saved = null;
        var writer = new Mock<ISMatrixFileWriter>();
        writer.Setup(w => w.SaveAsync(It.IsAny<string>(), It.IsAny<ComponentSMatrixData>(), It.IsAny<CancellationToken>()))
            .Callback<string, ComponentSMatrixData, CancellationToken>((_, data, _) => saved = data).Returns(Task.CompletedTask);
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var pins = component.GetAllPins();
        foreach (var matrix in component.WaveLengthToSMatrixMap.Values)
            matrix.NonLinearConnections[(pins[0].IDInFlow, pins[1].IDOutFlow)] =
                new(_ => new System.Numerics.Complex(0.42, -0.3), "fixture", [], fieldDependent);
        await using var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), files.Object, matrixWriter: writer.Object);
        vm.Configure("key", "key", "Test", new(), effectiveSMatrices: component.WaveLengthToSMatrixMap, effectivePins: pins);
        await vm.ExportSMatrixCommand.ExecuteAsync(null);
        if (fieldDependent)
        {
            saved.ShouldBeNull();
            vm.StatusText.ShouldContain("field-dependent");
            files.Verify(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
        else
        {
            saved.ShouldNotBeNull();
            saved.Wavelengths.Values.ShouldAllBe(e => e.Real[2] == 0.42 && e.Imag[2] == -0.3);
        }
    }

    [Fact]
    public async Task Export_RetiredWhilePickerOpen_DoesNotWriteOrPublish()
    {
        var picker = new TaskCompletionSource<string?>();
        var files = new Mock<IFileDialogService>();
        files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(picker.Task);
        var writer = new Mock<ISMatrixFileWriter>(MockBehavior.Strict);
        await using var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), files.Object, matrixWriter: writer.Object);
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        vm.Configure("key", "key", "Test", new(), effectiveSMatrices: component.WaveLengthToSMatrixMap, effectivePins: component.GetAllPins());
        var export = vm.ExportSMatrixCommand.ExecuteAsync(null);
        export.IsCompleted.ShouldBeFalse();
        var retirement = vm.StopAsync();
        retirement.IsCompleted.ShouldBeFalse();
        picker.SetResult("unused.smatrix");
        await export.WaitAsync(TimeSpan.FromSeconds(5));
        await retirement.WaitAsync(TimeSpan.FromSeconds(5));
        writer.VerifyNoOtherCalls();
        vm.StatusText.ShouldBeEmpty();
    }

    [Fact]
    public async Task Export_WriteFailureIsVisible()
    {
        LocalizationService.Instance.SetLanguage("en");
        var files = new Mock<IFileDialogService>();
        files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync("unused.smatrix");
        var writer = new Mock<ISMatrixFileWriter>();
        writer.Setup(w => w.SaveAsync(It.IsAny<string>(), It.IsAny<ComponentSMatrixData>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("disk unavailable"));
        await using var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), files.Object, matrixWriter: writer.Object);
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        vm.Configure("key", "key", "Test", new(), effectiveSMatrices: component.WaveLengthToSMatrixMap, effectivePins: component.GetAllPins());
        await vm.ExportSMatrixCommand.ExecuteAsync(null);
        vm.StatusText.ShouldBe("S-matrix export failed: disk unavailable");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("FDTD Meep 2D")]
    [InlineData("FDTD Tidy3D Cloud 3D")]
    public async Task ExportThenLoad_PreservesEffectiveMatrixAndProvenance(string? source)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + SMatrixFile.Extension);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
            var pins = component.GetAllPins();
            var template = new ComponentTemplate
            {
                SourceDraft = new PdkComponentDraft { SMatrix = new PdkSMatrixDraft { SourceNote = source, Dimensionality = "3D" } }
            };
            var files = new Mock<IFileDialogService>();
            files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), SMatrixFile.Extension, It.IsAny<string>())).ReturnsAsync(path);
            files.Setup(f => f.ShowOpenFileDialogAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(path);
            var catalog = global::UnitTests.Helpers.SParameterImportTestCatalog.Create();
            await using var exporter = new ComponentSettingsDialogViewModel(catalog, files.Object, matrixWriter: new SMatrixFile());
            exporter.Configure("source", "source", "Test", new(), effectiveSMatrices: component.WaveLengthToSMatrixMap,
                effectivePins: pins, availablePinNames: pins.Select(p => p.Name).ToList(), template: template);
            exporter.ExportSMatrixCommand.CanExecute(null).ShouldBeTrue();
            await exporter.ExportSMatrixCommand.ExecuteAsync(null);
            File.Exists(path).ShouldBeTrue(exporter.StatusText);

            var store = new Dictionary<string, ComponentSMatrixData>();
            await using var loader = new ComponentSettingsDialogViewModel(catalog, files.Object, matrixWriter: new SMatrixFile());
            loader.Configure("target", "target", "Test", store, availablePinNames: pins.Select(p => p.Name).ToList());
            await loader.LoadFromFileCommand.ExecuteAsync(null);
            var loaded = store["target"];
            loaded.SourceNote.ShouldBe(source);
            loaded.Dimensionality.ShouldBe("3D");
            loaded.Wavelengths.Count.ShouldBe(component.WaveLengthToSMatrixMap.Count);
            foreach (var (wavelength, matrix) in component.WaveLengthToSMatrixMap)
            {
                var entry = loaded.Wavelengths[wavelength.ToString(CultureInfo.InvariantCulture)];
                entry.PortNames.ShouldBe(pins.Select(p => p.Name).ToList());
                for (var row = 0; row < pins.Count; row++)
                    for (var col = 0; col < pins.Count; col++)
                    {
                        var value = matrix.SMat[matrix.PinReference[pins[row].IDOutFlow], matrix.PinReference[pins[col].IDInFlow]];
                        entry.Real[row * pins.Count + col].ShouldBe(value.Real);
                        entry.Imag[row * pins.Count + col].ShouldBe(value.Imaginary);
                    }
            }
        }
        finally { CultureInfo.CurrentCulture = culture; File.Delete(path); }
    }

    [Fact]
    public async Task Export_UsesOverridesAndKeepsAdditionalDefaultWavelengths()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + SMatrixFile.Extension);
        try
        {
            var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
            var pins = component.GetAllPins();
            var baseline = component.WaveLengthToSMatrixMap.First().Value;
            component.WaveLengthToSMatrixMap.Clear();
            component.WaveLengthToSMatrixMap[1310] = baseline;
            component.WaveLengthToSMatrixMap[1550] = baseline;
            var expected = new SMatrixWavelengthEntry
            {
                Rows = 2, Cols = 2, PortNames = pins.Select(p => p.Name).ToList(),
                Real = [0.12345678901234567, -0.5, 0.75, 0.125], Imag = [-0.2, 0.3, -0.4, 0.5]
            };
            var data = new ComponentSMatrixData { SourceNote = "FDTD Meep 3D", Dimensionality = "3D", Wavelengths = new() { ["1550"] = expected } };
            var files = new Mock<IFileDialogService>();
            files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(path);
            await using var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), files.Object, matrixWriter: new SMatrixFile());
            vm.Configure("key", "key", "Test", new() { ["key"] = data }, effectiveSMatrices: component.WaveLengthToSMatrixMap, effectivePins: pins);
            await vm.ExportSMatrixCommand.ExecuteAsync(null);
            var imported = SParameterConverter.ToComponentSMatrixData(await new SMatrixFile().ImportAsync(path));
            imported.Wavelengths.Keys.Order().ShouldBe(new[] { "1310", "1550" });
            imported.Wavelengths["1550"].Real.ShouldBe(expected.Real);
            imported.Wavelengths["1550"].Imag.ShouldBe(expected.Imag);
            imported.SourceNote.ShouldBe(data.SourceNote);
            imported.Dimensionality.ShouldBe(data.Dimensionality);
            data.Wavelengths.Count.ShouldBe(1);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Export_CancelledPickerDoesNotReportSuccess_AndEmptyViewerCannotExport()
    {
        var files = new Mock<IFileDialogService>();
        await using var vm = new ComponentSettingsDialogViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), files.Object, matrixWriter: new SMatrixFile());
        vm.Configure("key", "key", "Test", new());
        vm.ExportSMatrixCommand.CanExecute(null).ShouldBeFalse();
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        vm.Configure("key", "key", "Test", new(), effectiveSMatrices: component.WaveLengthToSMatrixMap, effectivePins: component.GetAllPins());
        await vm.ExportSMatrixCommand.ExecuteAsync(null);
        vm.StatusText.ShouldBeEmpty();
    }
}
