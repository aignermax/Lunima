using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core;
using CAP_Core.Components.Core;
using Moq;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using UnitTests.Services.GdsImport;
using Xunit;

namespace UnitTests.UI;

/// <summary>Application continuity through the real bridge contract; not a gplugins geometry or physics validation.</summary>
[Collection("LocalizationSingleton")]
public sealed class Issue1768PortWidthJourneyTests
{
    /// <summary>Parsed taper widths, mapped names and complex results survive the instance workflow and native reload.</summary>
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task SerializedTaper_ThroughSolverAndInstanceHost_SurvivesNativeReload(
        bool missingWidth, bool declaredWidths)
    {
        var previousLanguage = LocalizationService.Instance.ActiveLanguageCode;
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            LocalizationService.Instance.SetLanguage("de");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            await RunJourneyAsync(missingWidth, declaredWidths);
        }
        finally
        {
            LocalizationService.Instance.SetLanguage(previousLanguage);
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    private static async Task RunJourneyAsync(bool missingWidth, bool declaredWidths)
    {
        await using var process = await PortWidthJourneyFixture.SolverAsync();
        using var scope = new GdsDesignScopeTestHost();
        var canvas = new DesignCanvasViewModel();
        var template = TestPdkLoader.LoadFromPdk("siepic-ebeam-pdk.json").Single(t => t.Name == "Taper TE 1550");
        var target = Place(canvas, template, "taper-target", 0);
        var neighbour = Place(canvas, template, "taper-neighbour", 100);
        var untouched = Matrix(neighbour);
        using var files = GdsImportJourneyFixture.CreateFileOperations(canvas, scope);
        var renderer = PortWidthJourneyFixture.Renderer(missingWidth, declaredWidths);
        var expectedRenders = missingWidth ? 2 : 1;
        var factory = new ComponentFdtdRequestFactory(renderer.Object);
        var console = new ErrorConsoleService();
        await using var settings = new ComponentSettingsDialogViewModel(SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), console,
            createFdtdRun: host => new FdtdRunViewModel(host, PortWidthJourneyFixture.Service(process), errorConsole: console),
            fdtdRequestFactory: factory.BuildAsync);
        settings.Configure(target.Identifier, target.Identifier, "Taper", files.StoredSMatrices,
            liveComponent: target, document: canvas.Document,
            isComponentPresent: c => canvas.Components.Any(vm => ReferenceEquals(vm.Component, c)));
        var run = settings.FdtdRun;
        run.Mode.AvailableMemoryBytes = () => 64L << 30;
        run.RefreshRunEstimate();

        await run.RecalculateSMatrixCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));
        if (missingWidth)
        {
            run.SolverStatus.ShouldContain("'port 1'");
            run.SolverStatus.ShouldContain("1 µm");
            run.Cloud.IsAwaitingCloudConfirmation.ShouldBeFalse();
            File.Exists(PortWidthJourneyFixture.RequestPath(process, "solve")).ShouldBeFalse();
            File.Exists(PortWidthJourneyFixture.RequestPath(process, "estimate")).ShouldBeFalse();
            files.StoredSMatrices.ShouldBeEmpty();
            Matrix(neighbour).ShouldBe(untouched);
            var repaired = PortWidthJourneyFixture.Renderer(false, declaredWidths).Object;
            renderer.Setup(r => r.RenderAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<CancellationToken>()))
                .Returns((string? module, string function, string? parameters, CancellationToken ct) =>
                    repaired.RenderAsync(module, function, parameters, ct));
            missingWidth = false;
            await run.RecalculateSMatrixCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));
        }
        run.Cloud.IsAwaitingCloudConfirmation.ShouldBeTrue(run.SolverStatus);
        File.Exists(PortWidthJourneyFixture.RequestPath(process, "solve")).ShouldBeFalse();
        AssertWarning(run, console, missingWidth);
        await run.Cloud.ConfirmCloudSubmitCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));

        AssertRequest(PortWidthJourneyFixture.RequestPath(process, "solve"), missingWidth);
        AssertRequest(PortWidthJourneyFixture.RequestPath(process, "estimate"), missingWidth);
        AssertWarning(run, console, missingWidth);
        renderer.Verify(r => r.RenderAsync(target.NazcaModuleName, target.NazcaFunctionName,
            target.NazcaFunctionParameters, It.IsAny<CancellationToken>()), Times.Exactly(expectedRenders));
        files.StoredSMatrices.Keys.ShouldBe(new[] { target.Identifier });
        AssertKnownMatrix(target);
        Matrix(neighbour).ShouldBe(untouched);
        process.ShouldHaveExited();

        var path = Path.Combine(Path.GetDirectoryName(process.ScriptPath)!, "taper.lun");
        await GdsImportJourneyFixture.SaveToFile(files, path);
        using var reopenedScope = new GdsDesignScopeTestHost();
        var reopenedCanvas = new DesignCanvasViewModel();
        using var reopenedFiles = GdsImportJourneyFixture.CreateFileOperations(reopenedCanvas, reopenedScope);
        await GdsImportJourneyFixture.LoadFromFile(reopenedFiles, path);
        reopenedCanvas.Components.Count.ShouldBe(2);
        var reloaded = reopenedCanvas.Components.Single(vm => vm.Component.Identifier == target.Identifier).Component;
        reloaded.ShouldNotBeSameAs(target);
        AssertKnownMatrix(reloaded);
        Matrix(reopenedCanvas.Components.Single(vm => vm.Component.Identifier == neighbour.Identifier).Component)
            .ShouldBe(untouched);
        reopenedFiles.StoredSMatrices.Keys.ShouldBe(new[] { target.Identifier });
    }

    private static Component Place(DesignCanvasViewModel canvas, ComponentTemplate template, string identifier, double x)
    {
        var component = ComponentTemplates.CreateFromTemplate(template, x, 0);
        component.Identifier = identifier;
        canvas.AddComponent(component, template.Name, template.PdkSource);
        return component;
    }

    private static void AssertRequest(string path, bool missingWidth)
    {
        File.Exists(path).ShouldBeTrue();
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var ports = json.RootElement.GetProperty("ports");
        ports.GetArrayLength().ShouldBe(2);
        ports[0].GetProperty("name").GetString().ShouldBe("port 1");
        ports[1].GetProperty("name").GetString().ShouldBe("port 2");
        ports[0].GetProperty("width").GetDouble().ShouldBe(missingWidth ? 0.5 : 0.8, 1e-8);
        ports[1].GetProperty("width").GetDouble().ShouldBe(1.2, 1e-8);
        ports[0].GetProperty("x").GetDouble().ShouldBe(missingWidth ? -1 : 0);
        ports[1].GetProperty("x").GetDouble().ShouldBe(20);
        json.RootElement.GetProperty("polygons").GetArrayLength().ShouldBe(1);
    }

    private static void AssertWarning(FdtdRunViewModel run, ErrorConsoleService console, bool missingWidth)
    {
        if (!missingWidth)
        {
            run.SolverStatus.ShouldNotContain("Warnung:");
            return;
        }
        var warning = FdtdGeometryWarningText.Format(new("port 1", 0.5));
        run.SolverStatus.ShouldContain(warning);
        warning.ShouldContain("0,5 µm");
        console.Entries.Count(entry => entry.Message == warning).ShouldBe(1);
    }

    private static Complex[] Matrix(Component component)
    {
        var input = component.PhysicalPins.Single(p => p.Name == "port 1").LogicalPin!;
        var output = component.PhysicalPins.Single(p => p.Name == "port 2").LogicalPin!;
        var values = component.WaveLengthToSMatrixMap[1550].GetNonNullValues();
        return [values.GetValueOrDefault((input.IDInFlow, input.IDOutFlow)),
            values.GetValueOrDefault((input.IDInFlow, output.IDOutFlow)),
            values.GetValueOrDefault((output.IDInFlow, input.IDOutFlow)),
            values.GetValueOrDefault((output.IDInFlow, output.IDOutFlow))];
    }

    private static void AssertKnownMatrix(Component component) => Matrix(component).ShouldBe(new[]
    {
        new Complex(0.01, 0.02), new Complex(0.3, -0.4), new Complex(0.5, 0.2), new Complex(-0.02, 0.01),
    });
}
