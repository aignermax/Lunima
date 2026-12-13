using System.Numerics;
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

/// <summary>Rejected stored data must not replace the simulator's effective values or provenance.</summary>
public sealed class ComponentSettingsRejectedOverrideTests
{
    /// <summary>Checks total and partial rejection against live and template viewer output.</summary>
    [Theory]
    [InlineData(true, null, false)]
    [InlineData(false, null, false)]
    [InlineData(true, "FDTD Meep 2D", false)]
    [InlineData(false, "FDTD Meep 2D", false)]
    [InlineData(true, "FDTD Meep 2D", true)]
    [InlineData(false, "FDTD Meep 2D", true)]
    public async Task RejectedOverrides_DisplayAndExportUnchangedResolvedMatrix(bool live, string? source, bool partial)
    {
        LocalizationService.Instance.SetLanguage("en");
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var pins = component.GetAllPins();
        var baseline = component.WaveLengthToSMatrixMap.First().Value;
        baseline.SetValues(new Dictionary<(Guid, Guid), Complex>
        {
            [(pins[0].IDInFlow, pins[1].IDOutFlow)] = new(0.42, 0)
        });
        component.WaveLengthToSMatrixMap.Clear();
        component.WaveLengthToSMatrixMap[1550] = baseline;
        var rejected = new SMatrixWavelengthEntry
        {
            Rows = 2, Cols = 2, PortNames = ["removed-port", "another-removed-port"],
            Real = [0, 0.99, 0.99, 0], Imag = [0, 0, 0, 0]
        };
        var data = new ComponentSMatrixData
        {
            SourceNote = "rejected file", Dimensionality = "3D",
            Wavelengths = new() { ["1550"] = rejected, ["1600"] = rejected.Copy() }
        };
        if (partial)
            data.Wavelengths["1310"] = new SMatrixWavelengthEntry
            {
                Rows = 2, Cols = 2,
                PortNames = component.PhysicalPins.Select(p => p.Name).Reverse().ToList(),
                Real = [0.1, 0.2, 0.3, 0.4], Imag = [0, 0, 0, 0]
            };
        var result = SMatrixOverrideApplicator.Apply(component, data);
        result.IsTotalFailure.ShouldBe(!partial);
        result.IsPartial.ShouldBe(partial);
        if (!live) component.WaveLengthToSMatrixMap.Remove(1310);
        result.Skipped.Count.ShouldBe(2);
        var files = new Mock<IFileDialogService>();
        files.Setup(f => f.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync("unused.smatrix");
        ComponentSMatrixData? saved = null;
        var writer = new Mock<ISMatrixFileWriter>();
        writer.Setup(w => w.SaveAsync(It.IsAny<string>(), It.IsAny<ComponentSMatrixData>(), It.IsAny<CancellationToken>()))
            .Callback<string, ComponentSMatrixData, CancellationToken>((_, snapshot, _) => saved = snapshot)
            .Returns(Task.CompletedTask);
        await using var vm = new ComponentSettingsDialogViewModel(
            global::UnitTests.Helpers.SParameterImportTestCatalog.Create(), files.Object, matrixWriter: writer.Object);
        vm.Configure("key", "key", "Test", new() { ["key"] = data },
            liveComponent: live ? component : null, effectiveSMatrices: component.WaveLengthToSMatrixMap,
            effectivePins: pins, availablePinNames: component.PhysicalPins.Select(p => p.Name).ToList(),
            template: new ComponentTemplate
            {
                SourceDraft = new PdkComponentDraft
                {
                    SMatrix = new PdkSMatrixDraft { SourceNote = source, Dimensionality = "2D" }
                }
            });

        vm.HasSMatrices.ShouldBeTrue();
        vm.EffectiveEntries.Count.ShouldBe(partial ? 2 : 1);
        var unchanged = vm.EffectiveEntries.Single(e => e.WavelengthLabel == "1550 nm");
        unchanged.IsOverridden.ShouldBeFalse();
        unchanged.MagnitudePreview.ShouldContain("P1→P2=0.420");
        unchanged.SourceTag.ShouldNotContain(data.SourceNote);
        vm.SourceSummary.ShouldBe(partial ? "Override active — rejected file"
            : source == null ? "PDK default S-matrix" : $"Component definition — {source}");
        if (!partial) vm.EffectiveProvenanceText.ShouldNotContain(data.SourceNote);
        await vm.ExportSMatrixCommand.ExecuteAsync(null);
        saved.ShouldNotBeNull();
        saved.SourceNote.ShouldBe(partial ? data.SourceNote : source);
        saved.Dimensionality.ShouldBe(partial ? "3D" : "2D");
        saved.Wavelengths.Keys.Order().ShouldBe(partial ? new[] { "1310", "1550" } : new[] { "1550" });
        if (partial)
        {
            saved.Wavelengths["1310"].Real.ShouldBe(new[] { 0.4, 0.3, 0.2, 0.1 });
            vm.EffectiveEntries.Single(e => e.WavelengthLabel == "1310 nm").IsOverridden.ShouldBeTrue();
        }
        var exported = saved.Wavelengths["1550"];
        for (var row = 0; row < pins.Count; row++)
            for (var col = 0; col < pins.Count; col++)
            {
                var value = baseline.SMat[baseline.PinReference[pins[row].IDOutFlow], baseline.PinReference[pins[col].IDInFlow]];
                exported.Real[row * pins.Count + col].ShouldBe(value.Real);
                exported.Imag[row * pins.Count + col].ShouldBe(value.Imaginary);
            }
        component.WaveLengthToSMatrixMap.Count.ShouldBe(live && partial ? 2 : 1);
        component.WaveLengthToSMatrixMap[1550].ShouldBeSameAs(baseline);
        data.Wavelengths["1550"].Real[2].ShouldBe(0.99);
    }
}
