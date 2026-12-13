using System.Globalization;
using Avalonia.Controls;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.Library;
using CAP_DataAccess.Import;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using UnitTests.Helpers;

namespace UnitTests.UI;

/// <summary>Exercises the viewer's export and import commands with accepted and rejected stored data.</summary>
internal static class ComponentSettingsViewerRoundtrip
{
    internal static async Task VerifyAsync(Window viewer, ComponentTemplate template)
    {
        var original = viewer.DataContext;
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + SMatrixFile.Extension);
        try
        {
            foreach (var accepted in new[] { true, false })
            {
                var component = ComponentTemplates.CreateFromTemplate(template, 0, 0);
                var pins = component.GetAllPins();
                var entry = new SMatrixWavelengthEntry
                {
                    Rows = 2, Cols = 2,
                    PortNames = accepted ? ["o1", "o2"] : ["missing1", "missing2"],
                    Real = [0, 0.8, 0.8, 0], Imag = [0, 0.1, 0.1, 0]
                };
                var data = new ComponentSMatrixData
                {
                    SourceNote = "FDTD Tidy3D Cloud 3D", Dimensionality = "3D",
                    Wavelengths = new() { ["1550"] = entry }
                };
                SMatrixOverrideApplicator.Apply(component, data).IsTotalFailure.ShouldBe(!accepted);
                var files = new Mock<IFileDialogService>();
                files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                    .ReturnsAsync(path);
                files.Setup(f => f.ShowOpenFileDialogAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(path);
                var catalog = SParameterImportTestCatalog.Create();
                await using var exporter = new ComponentSettingsDialogViewModel(catalog, files.Object, matrixWriter: new SMatrixFile());
                exporter.Configure("key", "key", template.Name, new() { ["key"] = data }, liveComponent: component,
                    effectiveSMatrices: component.WaveLengthToSMatrixMap, effectivePins: pins,
                    availablePinNames: pins.Select(p => p.Name).ToList(), template: template);
                viewer.DataContext = exporter;
                exporter.EffectiveEntries.ShouldAllBe(e => e.IsOverridden == (accepted && e.WavelengthLabel == "1550 nm"));
                exporter.SourceSummary.ShouldBe(accepted ? "Override active — FDTD Tidy3D Cloud 3D"
                    : "Component definition — FDTD Meep 2D");
                ComponentSettingsViewerTests.Capture(viewer, accepted ? "10-accepted-override.png" : "12-rejected-override.png");
                await exporter.ExportSMatrixCommand.ExecuteAsync(null);
                File.Exists(path).ShouldBeTrue(exporter.StatusText);
                var imported = new Dictionary<string, ComponentSMatrixData>();
                await using var loader = new ComponentSettingsDialogViewModel(catalog, files.Object, matrixWriter: new SMatrixFile());
                var target = ComponentTemplates.CreateFromTemplate(template, 0, 0);
                var targetPins = target.GetAllPins();
                loader.Configure("target", "target", template.Name, imported, liveComponent: target,
                    effectiveSMatrices: target.WaveLengthToSMatrixMap, effectivePins: targetPins,
                    availablePinNames: targetPins.Select(p => p.Name).ToList(), template: template);
                await loader.LoadFromFileCommand.ExecuteAsync(null);
                var saved = imported["target"];
                saved.SourceNote.ShouldBe(accepted ? data.SourceNote : "FDTD Meep 2D");
                saved.Dimensionality.ShouldBe(accepted ? "3D" : "2D");
                saved.Wavelengths.Count.ShouldBe(component.WaveLengthToSMatrixMap.Count);
                foreach (var (wavelength, matrix) in component.WaveLengthToSMatrixMap)
                {
                    var restored = saved.Wavelengths[wavelength.ToString(CultureInfo.InvariantCulture)];
                    restored.PortNames.ShouldBe(pins.Select(p => p.Name).ToList());
                    for (var row = 0; row < pins.Count; row++)
                        for (var col = 0; col < pins.Count; col++)
                        {
                            var actual = matrix.SMat[matrix.PinReference[pins[row].IDOutFlow], matrix.PinReference[pins[col].IDInFlow]];
                            restored.Real[row * pins.Count + col].ShouldBe(actual.Real);
                            restored.Imag[row * pins.Count + col].ShouldBe(actual.Imaginary);
                            var targetMatrix = target.WaveLengthToSMatrixMap[wavelength];
                            targetMatrix.SMat[targetMatrix.PinReference[targetPins[row].IDOutFlow],
                                targetMatrix.PinReference[targetPins[col].IDInFlow]].ShouldBe(actual);
                        }
                }
                viewer.DataContext = loader;
                ComponentSettingsViewerTests.Capture(viewer, accepted ? "11-accepted-reimported.png" : "13-rejected-reimported.png");
                File.Delete(path);
            }
        }
        finally
        {
            viewer.DataContext = original;
            File.Delete(path);
        }
    }
}
