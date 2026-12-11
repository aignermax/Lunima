using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.Views.Shell;
using CAP_Core.Export;
using CAP_Core.Export.Contracts;
using Moq;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.UI;

/// <summary>Exercises the real library hint and records its recovery states.</summary>
[Trait("Category", "UiScreenshots")]
[Collection("LocalizationSingleton")]
public class Issue1743PreviewHintScreenshotTests
{
    [AvaloniaFact]
    public async Task LibraryHintHasCountAndConsoleLinkWithoutDuplicateDiagnostics()
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage("de");
        var backend = new Mock<IPdkPreviewBackend>();
        backend.SetupGet(x => x.EnvironmentIdentity).Returns("test");
        var error = "module 'nazca' has no attribute 'broken'";
        backend.Setup(x => x.RenderAsync(It.IsAny<string?>(), It.IsAny<string>(),
            It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult(NazcaPreviewResult.Fail(error)));
        await using var previews = new GdsPreviewRenderService(backend.Object, Mock.Of<IGdsPreviewCache>());
        using var vm = MainViewModelTestHelper.CreateMainViewModel(previewService: previews);
        previews.ReportPreviewFailure = message => vm.ErrorConsole.LogError(message);
        var template = vm.LeftPanel.AllTemplates.First(vm.LeftPanel.CanEditTemplate);
        template.NazcaFunctionName = "broken";
        template.GdsFactoryFunction = null;
        vm.LeftRail.ShowLibraryCommand.Execute(null);
        vm.LeftPanel.FilteredTemplates.Clear();
        var pane = new WorkspaceLibraryPane { DataContext = vm };
        var window = new Window { Width = 370, Height = 780, Content = pane };
        var dir = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1743");
        Directory.CreateDirectory(dir);
        try
        {
            window.Show();
            var key = new GdsPreviewKey(template.NazcaModuleName, "broken", template.NazcaParameters);
            await Fail(key);
            vm.PreviewFailureHint.EditableComponents.ShouldContain(template);
            pane.FindControl<Button>("PreviewPythonSettingsButton")!.IsEffectivelyVisible.ShouldBeFalse();
            pane.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == error).ShouldBeFalse();
            var console = pane.FindControl<Button>("PreviewConsoleButton").ShouldNotBeNull();
            console.IsEffectivelyVisible.ShouldBeTrue();
            console.Command.ShouldBeSameAs(vm.PreviewFailureHint.OpenConsoleCommand);
            var edit = pane.GetVisualDescendants().OfType<Button>().Single(button =>
                ReferenceEquals(button.CommandParameter, template));
            edit.Command.ShouldBeSameAs(vm.PreviewFailureHint.EditComponentCommand);
            vm.BottomPanel.ErrorConsole.IsVisible = false;
            console.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None);
            window.KeyRelease(Key.Enter, RawInputModifiers.None);
            vm.BottomPanel.ErrorConsole.IsVisible.ShouldBeTrue();
            window.KeyPress(Key.Enter, RawInputModifiers.None);
            window.KeyRelease(Key.Enter, RawInputModifiers.None);
            vm.BottomPanel.ErrorConsole.IsVisible.ShouldBeTrue();
            Capture("01-definition.png");

            error = "No module named 'nazca'";
            await Fail(new(null, "missing_environment", null));
            vm.PreviewFailureHint.Count.ShouldBe(2);
            pane.FindControl<Button>("PreviewPythonSettingsButton")!.IsEffectivelyVisible.ShouldBeTrue();
            Capture("02-mixed.png");

            previews.RetryFailedPreviews();
            error = "Preview script timed out after 30s.";
            await Fail(new(null, "timeout", null));
            vm.PreviewFailureHint.EditableComponents.ShouldBeEmpty();
            pane.FindControl<Button>("PreviewPythonSettingsButton")!.IsEffectivelyVisible.ShouldBeFalse();
            Capture("03-unknown.png");
            vm.PreviewFailureHint.EditableComponents = Enumerable.Range(1, 20)
                .Select(index => new ComponentTemplate { Name = $"Component {index:00}" }).ToArray();
            vm.PreviewFailureHint.Count = 20;
            window.Height = 480;
            window.UpdateLayout();
            var actions = pane.FindControl<ScrollViewer>("PreviewRepairActionsScroll").ShouldNotBeNull();
            actions.Bounds.Height.ShouldBeInRange(1, 160);
            actions.Extent.Height.ShouldBeGreaterThan(actions.Viewport.Height);
            var library = pane.FindControl<ScrollViewer>("ComponentLibraryScroll").ShouldNotBeNull();
            library.Bounds.Height.ShouldBeGreaterThan(100);
            var lastEdit = actions.GetVisualDescendants().OfType<Button>().Single(button =>
                ReferenceEquals(button.CommandParameter, vm.PreviewFailureHint.EditableComponents.Last()));
            lastEdit.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            actions.Offset.Y.ShouldBeGreaterThan(0);
            var lastPosition = lastEdit.TranslatePoint(default, actions).ShouldNotBeNull();
            lastPosition.Y.ShouldBeGreaterThanOrEqualTo(0);
            (lastPosition.Y + lastEdit.Bounds.Height).ShouldBeLessThanOrEqualTo(actions.Bounds.Height);
            Capture("04-many-definitions.png");
            ScreenshotArtifacts.WriteText(Path.Combine(dir, "manifest.json"),
                "[{\"file\":\"01-definition.png\",\"caption\":\"Definition error: edit the affected component.\"}," +
                "{\"file\":\"02-mixed.png\",\"caption\":\"Two failures: environment setup and component editing.\"}," +
                "{\"file\":\"03-unknown.png\",\"caption\":\"Unknown failure: console only.\"}," +
                "{\"file\":\"04-many-definitions.png\",\"caption\":\"Twenty repair actions remain scrollable above the library.\"}]");
        }
        finally
        {
            window.Close();
            LocalizationService.Instance.SetLanguage(previous);
        }

        async Task Fail(GdsPreviewKey key)
        {
            previews.TryGetGeometry(key);
            await previews.WaitForPendingAsync();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        void Capture(string file)
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize(370, (int)window.Height));
            bitmap.Render(pane);
            ScreenshotArtifacts.SavePng(bitmap, Path.Combine(dir, file)).Length.ShouldBeGreaterThan(1000);
        }
    }
}
