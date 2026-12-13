using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Shell;
using CAP_Core.Export;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Moq;
using Shouldly;
using UnitTests.Helpers;

namespace UnitTests.UI;

public sealed class ComponentSettingsViewerTests
{
    [AvaloniaFact]
    public async Task EditorOpensActiveOwnedViewer_AndReusesItAfterMinimizing()
    {
        LocalizationService.Instance.SetLanguage("de");
        using var model = MainViewModelTestHelper.CreateMainViewModel();
        var owner = new Window();
        var store = new Mock<IUserPdkLibrary>();
        store.Setup(s => s.ListCustomPdks()).Returns(new List<UserPdkInfo> { new("Test PDK", "test-pdk.json", null) });
        var factory = new ComponentEditorHostFactory((window, errors) => new ComponentSettingsDialogFactory(
            SParameterImportTestCatalog.Create(), window, errors, null, null, null, null, null, null, null, null,
            matrixWriter: new CAP_DataAccess.Import.SMatrixFile()));
        var hosts = factory.Create(owner, model.LeftPanel, model.Canvas, model.FileOperations,
            _ => null, new CAP_Core.ErrorConsoleService(), () => { });
        var draft = new PdkComponentDraft
        {
            Name = "Measured coupler", WidthMicrometers = 10, HeightMicrometers = 2,
            Pins = [new PhysicalPinDraft { Name = "o1" }, new PhysicalPinDraft { Name = "o2" }],
            SMatrix = new PdkSMatrixDraft
            {
                SourceNote = "FDTD Meep 2D", Dimensionality = "2D",
                Connections = [new SMatrixConnection { FromPin = "o1", ToPin = "o2", Magnitude = 0.95 }]
            }
        };
        var template = PdkTemplateConverter.ConvertToTemplate(draft, "Test PDK", null);
        model.LeftPanel.AllTemplates.Add(template);
        await using var editorVm = new NewComponentViewModel(SParameterImportTestCatalog.Create(),
            new ComponentGeometryExtractor(Mock.Of<IPdkGeometryRenderer>(), Mock.Of<IPdkGeometryRenderer>()),
            null, store.Object, []);
        editorVm.LoadForEdit(template).ShouldBeTrue();
        try
        {
            owner.Show();
            await hosts.Editors.ShowAsync(editorVm);
            var editor = owner.OwnedWindows.OfType<NewComponentWindow>().ShouldHaveSingleItem();
            Capture(editor, "01-editor.png");
            await editorVm.ShowStoredSMatrices!(template.PdkSource, template.Name);
            Dispatcher.UIThread.RunJobs();
            var viewer = editor.OwnedWindows.OfType<ComponentSettingsDialog>().ShouldHaveSingleItem();
            viewer.Owner.ShouldBeSameAs(editor);
            viewer.IsActive.ShouldBeTrue();
            var vm = viewer.DataContext.ShouldBeOfType<ComponentSettingsDialogViewModel>();
            vm.SourceSummary.ShouldBe("Komponentendefinition — FDTD Meep 2D");
            vm.ExportSMatrixCommand.CanExecute(null).ShouldBeTrue();
            Capture(viewer, "02-definition-de.png");
            viewer.WindowState = WindowState.Minimized;
            await editorVm.ShowStoredSMatrices!(template.PdkSource, template.Name);
            editor.OwnedWindows.OfType<ComponentSettingsDialog>().ShouldHaveSingleItem().ShouldBeSameAs(viewer);
            viewer.WindowState.ShouldBe(WindowState.Normal);
            viewer.IsActive.ShouldBeTrue();
            var component = CAP.Avalonia.ViewModels.Library.ComponentTemplates.CreateFromTemplate(template, 0, 0);
            foreach (var language in new[] { "en", "es", "ja", "zh-Hans" })
            {
                LocalizationService.Instance.SetLanguage(language);
                vm.Configure("key", "key", template.Name, new(), effectiveSMatrices: component.WaveLengthToSMatrixMap,
                    effectivePins: component.GetAllPins(), template: template);
                vm.SourceSummary.ShouldBe(string.Format(LocalizationService.Instance.Translate("CompSettings.SourceDefinition"), "FDTD Meep 2D"));
                Capture(viewer, $"{Array.IndexOf(new[] { "en", "es", "ja", "zh-Hans" }, language) + 3:00}-definition-{language}.png");
            }
            LocalizationService.Instance.SetLanguage("en");
            var overrides = new Dictionary<string, CAP_DataAccess.Persistence.PIR.ComponentSMatrixData>
            {
                ["key"] = new()
                {
                    SourceNote = "FDTD Tidy3D Cloud 3D", Dimensionality = "3D",
                    Wavelengths = new() { ["1550"] = new() { Rows = 2, Cols = 2, PortNames = ["o1", "o2"], Real = [0, 0.8, 0.8, 0], Imag = [0, 0.1, 0.1, 0] } }
                }
            };
            vm.Configure("key", "key", template.Name, overrides, effectiveSMatrices: component.WaveLengthToSMatrixMap,
                effectivePins: component.GetAllPins(), template: template);
            Capture(viewer, "07-override-en.png");
            AssertStoredProvenanceLayout(viewer, overrides["key"].SourceNote!);
            viewer.Width = 400;
            overrides["key"].SourceNote = "FDTD Tidy3D Cloud 3D - measured coupler with a complete, inspectable source description";
            vm.Configure("key", "key", template.Name, overrides, effectiveSMatrices: component.WaveLengthToSMatrixMap,
                effectivePins: component.GetAllPins(), template: template);
            Capture(viewer, "08-narrow-provenance.png");
            AssertStoredProvenanceLayout(viewer, overrides["key"].SourceNote!);
            viewer.Width = 620;
            vm.Configure("key", "key", template.Name, new(), effectiveSMatrices: component.WaveLengthToSMatrixMap,
                effectivePins: component.GetAllPins());
            Capture(viewer, "09-pdk-en.png");
            await ComponentSettingsViewerRoundtrip.VerifyAsync(viewer, template);
            await vm.StopAsync();
            viewer.Close();
            await editorVm.StopAsync();
            editor.Close();
        }
        finally
        {
            await model.StopAsync();
            owner.Close();
            Dispatcher.UIThread.RunJobs();
            LocalizationService.Instance.SetLanguage("en");
        }
    }

    private static void AssertStoredProvenanceLayout(Window window, string source)
    {
        window.UpdateLayout();
        var text = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Text == source && Avalonia.Controls.Grid.GetRow(t) == 1);
        var grid = text.Parent.ShouldBeOfType<Avalonia.Controls.Grid>();
        text.TextWrapping.ShouldBe(Avalonia.Media.TextWrapping.Wrap);
        text.Bounds.Width.ShouldBeGreaterThan(300);
        text.Bounds.Right.ShouldBeLessThanOrEqualTo(grid.Bounds.Width);
        var dimensions = grid.Children.OfType<TextBlock>().Single(t => Avalonia.Controls.Grid.GetColumn(t) == 1);
        text.Bounds.Top.ShouldBeGreaterThanOrEqualTo(dimensions.Bounds.Bottom);
        text.Bounds.Height.ShouldBeGreaterThanOrEqualTo(text.TextLayout.Height);
    }

    internal static void Capture(Window window, string name)
    {
        var root = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(root)) return;
        var directory = Path.Combine(root, "issue-1741");
        Directory.CreateDirectory(directory);
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        ScreenshotArtifacts.SavePng(bitmap!, Path.Combine(directory, name));
    }
}
