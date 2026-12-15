using System.Collections.ObjectModel;
using System.Globalization;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP.Avalonia.ViewModels.Export;
using CAP.Avalonia.ViewModels.Hierarchy;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP_Core;
using CAP_Core.Analysis;
using CAP_Core.Components.Core;
using CAP_Core.Components.Creation;
using CAP_Core.Export;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP_DataAccess.Persistence.NativeDesign;
using Moq;
using Shouldly;
using Xunit;
using Avalonia.Headless.XUnit;

namespace UnitTests.Components.AddCustomComponent;

/// <summary>Exercises editor rejection and correction across fresh library and native design sessions.</summary>
public sealed partial class CustomPdkSaveJourneyTests : IDisposable
{
    private const string PdkName = "Repair fixture";
    private const string Guide = "custom_straight";
    private const string Sibling = "unrelated_sibling";
    private const string BoundsReason = "Pin 'b0' X=20 outside bounds [0, 0.5] µm";
    private const string InvalidCode = "import gdsfactory as gf\ncomponent = gf.components.straight(length=0.5)";
    private const string CorrectCode = "import gdsfactory as gf\ncomponent = gf.components.straight(length=20)";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lunima-save-journey-" + Guid.NewGuid().ToString("N"));
    private readonly List<DesignCanvasViewModel> _canvases = new();
    private readonly ProcessDefinition _process = new() { Name = "Fixture process" };
    private string PdkRoot => Path.Combine(_root, "pdks");
    private UserPdkStore Store() => new(PdkRoot, new PdkJsonSaver(), new PdkLoader());

    /// <summary>A rejected edit leaves bytes intact; correction survives startup, placement and .lun reload.</summary>
    [AvaloniaFact]
    public async Task RejectedSave_CorrectedInSameEditor_FreshLibraryAndCanvasRoundTrip()
    {
        var path = Seed();
        var before = File.ReadAllBytes(path);
        var initial = await FreshLibrary();
        initial.Library.AllTemplates.Single(t => t.Name == Guide).WidthMicrometers.ShouldBe(10);
        var errors = new ErrorConsoleService();
        await using var editor = Editor(errors);
        editor.LoadForEdit(initial.Library.AllTemplates.Single(t => t.Name == Guide)).ShouldBeTrue();
        editor.EditOriginalPdkKey.ShouldBe(path);
        var savedEvents = 0;
        editor.Saved += (_, _) => savedEvents++;
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        var language = LocalizationService.Instance.ActiveLanguageCode;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            LocalizationService.Instance.SetLanguage("de");
            editor.Code = InvalidCode;
            await editor.SaveCommand.ExecuteAsync(null);

            File.ReadAllBytes(path).ShouldBe(before);
            editor.SavedDraft.ShouldBeNull();
            editor.SavedFilePath.ShouldBeNull();
            savedEvents.ShouldBe(0);
            var validation = $"PDK '{PdkName}' has 1 validation error(s): [{PdkName}/{Guide}] {BoundsReason} (component width)";
            editor.StatusText.ShouldBe(string.Format(LocalizationService.Instance.Translate("NewComp.SaveFailed"), validation));
            editor.StatusText.Split(BoundsReason).Length.ShouldBe(2);
            errors.Entries.ShouldHaveSingleItem().Message.ShouldContain(BoundsReason);
            new PdkLoader().LoadFromFileForEditing(path).Components.Count.ShouldBe(2);
            (await FreshLibrary()).Library.AllTemplates.Count.ShouldBe(2);

            editor.Code = CorrectCode;
            await editor.SaveCommand.ExecuteAsync(null);
            savedEvents.ShouldBe(1);
            editor.SavedFilePath.ShouldBe(path);
            editor.SavedDraft.ShouldNotBeNull().WidthMicrometers.ShouldBe(20);
            editor.StatusText.ShouldNotContain(BoundsReason);
            errors.Entries.Count.ShouldBe(1);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
            LocalizationService.Instance.SetLanguage(language);
        }
        await AssertFreshPlacementRoundTrip(path);
    }

    /// <summary>The PDK recovery command reaches the editor and preserves bytes until a valid correction.</summary>
    [AvaloniaFact]
    public async Task LegacyInvalidFile_RecoveryCommand_RestoresFreshLibraryAndPlacement()
    {
        var path = Seed();
        var draft = new PdkLoader().LoadFromFileForEditing(path);
        var guide = draft.Components.Single(c => c.Name == Guide);
        guide.WidthMicrometers = 0.5;
        guide.Pins.Single(p => p.Name == "b0").OffsetXMicrometers = 20;
        guide.RawCode = InvalidCode;
        new PdkJsonSaver().SaveToFile(draft, path);
        var before = File.ReadAllBytes(path);
        Should.Throw<PdkValidationException>(() => new PdkLoader().LoadFromFile(path));
        var hidden = await FreshLibrary(expectErrors: true);
        hidden.Library.AllTemplates.Select(t => t.Name).ShouldBe(new[] { Sibling });
        var row = hidden.Library.PdkManager.LoadedPdks.ShouldHaveSingleItem();
        var recovery = row.Recovery.ShouldNotBeNull();
        var otherPath = Path.Combine(PdkRoot, "other-same-name.json");
        var other = new PdkLoader().LoadFromFileUnvalidated(path);
        other.Components = new() { Straight(Guide) };
        new PdkJsonSaver().SaveToFile(other, otherPath);
        var otherBytes = File.ReadAllBytes(otherPath);
        recovery.ComponentName.ShouldBe(Guide);
        recovery.Reason.ShouldContain("20 µm");
        recovery.Reason.ShouldContain("[0, 0.5] µm");
        NewComponentViewModel? opened = null;
        hidden.Library.ShowNewComponentWindowAsync = vm => { opened = vm; return Task.CompletedTask; };
        await recovery.OpenEditorCommand.ExecuteAsync(null);
        var cancelled = opened.ShouldNotBeNull();
        cancelled.Code.ShouldBe(InvalidCode);
        cancelled.EditOriginalPdkKey.ShouldBe(path);
        cancelled.EditingOriginalName.ShouldBe(Guide);
        cancelled.SelectedProcess.ShouldNotBeNull().Name.ShouldBe(_process.Name);
        cancelled.HasPreview.ShouldBeFalse();
        await cancelled.DisposeAsync();
        File.ReadAllBytes(path).ShouldBe(before);

        await recovery.OpenEditorCommand.ExecuteAsync(null);
        await using var editor = opened.ShouldNotBeNull();
        editor.ShouldNotBeSameAs(cancelled);
        await editor.SaveCommand.ExecuteAsync(null);
        editor.StatusText.ShouldContain(BoundsReason);
        editor.SavedDraft.ShouldBeNull();
        File.ReadAllBytes(path).ShouldBe(before);
        row.HasRecovery.ShouldBeTrue();
        editor.ComponentName = "renamed_guide";
        await editor.SaveCommand.ExecuteAsync(null);
        File.ReadAllBytes(path).ShouldBe(before);
        editor.SavedDraft.ShouldBeNull();
        editor.ComponentName = Guide;
        editor.Code = CorrectCode;
        await editor.SaveCommand.ExecuteAsync(null);
        editor.SavedFilePath.ShouldBe(path);
        row.HasRecovery.ShouldBeFalse();
        row.ComponentCount.ShouldBe(2);
        hidden.Library.AllTemplates.Single(t => t.Name == Guide).WidthMicrometers.ShouldBe(20);
        File.ReadAllBytes(otherPath).ShouldBe(otherBytes);
        File.Delete(otherPath);
        await AssertFreshPlacementRoundTrip(path);
    }

    private string Seed()
    {
        var store = Store();
        var original = Straight(Guide);
        original.WidthMicrometers = 10;
        original.Pins.Single(p => p.Name == "b0").OffsetXMicrometers = 10;
        original.RawCode = "import gdsfactory as gf\ncomponent = gf.components.straight(length=10)";
        var path = store.SaveToNamedPdk(PdkName, _process, original, "gdsfactory", null);
        store.AppendToExistingPdk(path, Straight(Sibling));
        return path;
    }

    private static PdkComponentDraft Straight(string name) => new()
    {
        Name = name, WidthMicrometers = 20, HeightMicrometers = 0.5,
        RawCode = CorrectCode, RawCodeBackend = "gdsfactory",
        Pins = new List<PhysicalPinDraft>()
        {
            new() { Name = "a0", OffsetXMicrometers = 0, OffsetYMicrometers = 0.25, AngleDegrees = 180 },
            new() { Name = "b0", OffsetXMicrometers = 20, OffsetYMicrometers = 0.25, AngleDegrees = 0 }
        }
    };

    private NewComponentViewModel Editor(ErrorConsoleService errors)
    {
        return new NewComponentViewModel(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
            Extractor(), null, Store(), new[] { _process }, errors);
    }

    private static ComponentGeometryExtractor Extractor()
    {
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        renderer.Setup(r => r.RenderRawCodeAsync(InvalidCode, It.IsAny<CancellationToken>())).ReturnsAsync(Preview(0.5));
        renderer.Setup(r => r.RenderRawCodeAsync(CorrectCode, It.IsAny<CancellationToken>())).ReturnsAsync(Preview(20));
        return new ComponentGeometryExtractor(renderer.Object, renderer.Object);
    }

    private static NazcaPreviewResult Preview(double width, string? warning = null) => new()
    {
        PolygonWarning = warning,
        Success = true, XMin = 0, XMax = width, YMin = 0, YMax = 0.5,
        Pins = new List<NazcaPreviewPin>()
        {
            new() { Name = "a0", X = 0, Y = 0.25, Angle = 180, Width = 0.5 },
            new() { Name = "b0", X = 20, Y = 0.25, Angle = 0, Width = 0.5 }
        },
        Polygons = new List<NazcaPreviewPolygon>
        {
            new() { Layer = 1, Vertices = new List<(double, double)> { (0, 0), (width, 0), (width, 0.5), (0, 0.5) } }
        }
    };

    private async Task<(LeftPanelViewModel Library, DesignCanvasViewModel Canvas)> FreshLibrary(bool expectErrors = false)
    {
        var canvas = new DesignCanvasViewModel();
        _canvases.Add(canvas);
        var groups = new GroupLibraryManager();
        var preferences = new UserPreferencesService(Path.Combine(_root, "preferences.json"));
        var errors = new ErrorConsoleService();
        var library = new LeftPanelViewModel(new BundledPdkCatalog(AppContext.BaseDirectory), canvas, groups,
            new PdkLoader(), preferences, preferences, new HierarchyPanelViewModel(canvas),
            new PdkManagerViewModel(), new ComponentLibraryViewModel(groups), errors,
            new AddCustomComponentDependencies(global::UnitTests.Helpers.SParameterImportTestCatalog.Create(),
                Extractor(), null, Store(), errors), userPdkLibrary: Store());
        await library.ReloadUserPdksAtStartupAsync(PdkRoot);
        if (expectErrors) errors.Entries.ShouldContain(e => e.Message.Contains(BoundsReason));
        else errors.Entries.ShouldBeEmpty();
        return (library, canvas);
    }

    private async Task AssertFreshPlacementRoundTrip(string pdkPath)
    {
        var fresh = await FreshLibrary();
        fresh.Library.PdkManager.LoadedPdks.ShouldHaveSingleItem().FilePath.ShouldBe(pdkPath);
        fresh.Library.AllTemplates.Select(t => t.Name).ShouldBe(new[] { Guide, Sibling }, ignoreOrder: true);
        var persisted = new PdkLoader().LoadFromFileForEditing(pdkPath);
        persisted.Process.ShouldNotBeNull().Name.ShouldBe(_process.Name);
        persisted.Components.Single(c => c.Name == Guide).RawCode.ShouldBe(CorrectCode);
        var sibling = persisted.Components.Single(c => c.Name == Sibling);
        System.Text.Json.JsonSerializer.Serialize(sibling).ShouldBe(System.Text.Json.JsonSerializer.Serialize(Straight(Sibling)));
        foreach (var template in fresh.Library.AllTemplates)
        {
            template.PdkSource.ShouldBe(PdkName);
            var x = template.Name == Guide ? 10 : 60;
            fresh.Canvas.AddComponent(ComponentTemplates.CreateFromTemplate(template, x, 10), template.Name, template.PdkSource);
        }
        AssertPlaced(fresh.Canvas);
        var file = Path.Combine(_root, "corrected.lun");
        using var save = Files(fresh.Canvas, fresh.Library);
        (await save.SaveDesignToPathAsync(file)).ShouldBeTrue();
        var reopened = await FreshLibrary();
        using var load = Files(reopened.Canvas, reopened.Library);
        (await load.LoadDesignFromPathAsync(file)).ShouldBeTrue();
        AssertPlaced(reopened.Canvas);
    }

    private static void AssertPlaced(DesignCanvasViewModel canvas)
    {
        canvas.Components.Count.ShouldBe(2);
        foreach (var placed in canvas.Components)
        {
            placed.TemplatePdkSource.ShouldBe(PdkName);
            var component = placed.Component;
            component.PhysicalX.ShouldBe(placed.TemplateName == Guide ? 10 : 60);
            component.PhysicalY.ShouldBe(10);
            component.WidthMicrometers.ShouldBe(20);
            component.HeightMicrometers.ShouldBe(0.5);
            component.PhysicalPins.Count.ShouldBe(2);
            var output = component.PhysicalPins.Single(p => p.Name == "b0");
            output.OffsetXMicrometers.ShouldBe(20);
            output.OffsetYMicrometers.ShouldBe(0.25);
            output.AngleDegrees.ShouldBe(0);
            output.GetAbsolutePosition().ShouldBe((component.PhysicalX + 20, component.PhysicalY + 0.25));
            var input = component.PhysicalPins.Single(p => p.Name == "a0");
            input.OffsetXMicrometers.ShouldBe(0);
            input.OffsetYMicrometers.ShouldBe(0.25);
            ((input.AngleDegrees + 360) % 360).ShouldBe(180);
        }
        new DesignValidator().Validate(canvas.Connections.Select(c => c.Connection), Array.Empty<ComponentGroup>(),
            canvas.Components.Select(c => c.Component)).ShouldNotContain(i => i.Type == DesignIssueType.ComponentFootprintOverlap);
    }

    private static FileOperationsViewModel Files(DesignCanvasViewModel canvas, LeftPanelViewModel library) => new(
        Mock.Of<IUrlLauncher>(), new NativeDesignFileStore(), canvas, new CommandManager(),
        new SimpleNazcaExporter(), new SaxExporter(), new ObservableCollection<ComponentTemplate>(library.AllTemplates),
        new GdsExportViewModel(new GdsExportService(), new PythonDiscoveryService()),
        new PhotonTorchExportViewModel(Mock.Of<IUrlLauncher>(), new PhotonTorchExporter(), canvas), null!);

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var canvas in _canvases) canvas.DisposeDocumentBindings();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
