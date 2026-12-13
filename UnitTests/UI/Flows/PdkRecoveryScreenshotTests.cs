using Avalonia.Controls;
using Avalonia;
using Avalonia.Automation;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Library;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Panels;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP_Core.Export;
using CAP_Core.Export.Contracts;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>Worker evidence using the production PDK surface, flyout and editor host.</summary>
[Collection("LocalizationSingleton")]
public sealed class PdkRecoveryScreenshotTests : IDisposable
{
    private readonly string _cacheRoot = Path.Combine(Path.GetTempPath(), "lunima-recovery-preview-" + Guid.NewGuid().ToString("N"));
    private const string Original = "import gdsfactory as gf\ncomponent = gf.components.straight(length=0.5)";
    private const string Corrected = "import gdsfactory as gf\ncomponent = gf.components.straight(length=20)";

    /// <summary>Renders the recovery entry, precise reason, corrected editor and recovered library.</summary>
    [AvaloniaTheory]
    [InlineData("en", "Repair fixture")]
    [InlineData("de", "Photonik-Forschungslabor Siliziumnitrid Langname Fertigungsprozess")]
    public async Task Recovery_UsesRealFlyoutAndEditorHost(string language, string pdkName)
    {
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        renderer.Setup(r => r.RenderRawCodeAsync(Corrected, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NazcaPreviewResult
            {
                Success = true, XMin = 0, XMax = 20, YMin = 0, YMax = 0.5,
                Pins = new List<NazcaPreviewPin> { new() { Name = "a0", X = 0, Y = 0.25, Angle = 180 },
                    new() { Name = "b0", X = 20, Y = 0.25, Angle = 0 } }
            });
        await using var previews = new GdsPreviewRenderService(Mock.Of<IPdkPreviewBackend>(),
            new GdsPreviewDiskCache(_cacheRoot)) { RendererAvailable = false };
        using var host = new UiFlowTestHost(previewService: previews, geometryRenderer: renderer.Object);
        LocalizationService.Instance.SetLanguage(language);
        host.Vm.LeftPanel.LeftPanelWidth = new GridLength(248);
        host.Window.GetVisualDescendants().OfType<Avalonia.Controls.Grid>().Single(g => g.Name == "LeftPanelGrid")
            .ColumnDefinitions[0].Width = new GridLength(248);
        Directory.CreateDirectory(host.UserPdkRoot);
        var path = Path.Combine(host.UserPdkRoot, "repair-fixture.json");
        new PdkJsonSaver().SaveToFile(new PdkDraft
        {
            Name = pdkName, Backend = "gdsfactory", Process = new() { Name = "Lab process" },
            Components = new() { Component("custom_straight", 0.5, Original), Component("unrelated_sibling", 20, Corrected) }
        }, path);
        var before = File.ReadAllBytes(path);
        await host.Vm.LeftPanel.ReloadUserPdksAtStartupAsync();
        host.Vm.LeftRail.ShowPdksCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var entry = host.Window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.DataContext is PdkInfoViewModel { HasRecovery: true } && b.Flyout != null);
        entry.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        AssertRowsFit(host.Window);
        var row = entry.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("pdkRow"));
        var hover = row.TranslatePoint(new Point(4, 4), host.Window)!.Value;
        host.Window.MouseMove(hover);
        Capture(host.Window, language == "en" ? "01-recovery-entry" : "05-long-name-german-entry");
        entry.Flyout.ShouldNotBeNull().ShowAt(entry);
        Dispatcher.UIThread.RunJobs();
        var content = ((Flyout)entry.Flyout).Content.ShouldBeOfType<PdkRecoveryFlyout>();
        var action = content.GetVisualDescendants().OfType<Button>().Single();
        action.Command.ShouldNotBeNull();
        Capture(host.Window, language == "en" ? "02-validation-reason" : "06-long-name-german-reason");
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)action.Command).ExecuteAsync(null);
        entry.Flyout.Hide();
        var editorWindow = host.Window.OwnedWindows.OfType<NewComponentWindow>().Single();
        var editor = editorWindow.DataContext.ShouldBeOfType<NewComponentViewModel>();
        editor.Code.ShouldBe(Original);
        editor.EditOriginalPdkKey.ShouldBe(path);
        renderer.VerifyNoOtherCalls();
        editorWindow.Close();
        Dispatcher.UIThread.RunJobs();
        File.ReadAllBytes(path).ShouldBe(before);
        entry.Flyout.ShowAt(entry);
        Dispatcher.UIThread.RunJobs();
        action = content.GetVisualDescendants().OfType<Button>().Single();
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)action.Command).ExecuteAsync(null);
        entry.Flyout.Hide();
        editorWindow = host.Window.OwnedWindows.OfType<NewComponentWindow>().Single();
        editor = editorWindow.DataContext.ShouldBeOfType<NewComponentViewModel>();
        editor.Code = Corrected;
        await editor.RunPreviewCommand.ExecuteAsync(null);
        if (language == "en") Capture(editorWindow, "03-editor-correction");
        await editor.SaveCommand.ExecuteAsync(null);
        host.Vm.LeftPanel.SearchText = "";
        host.Vm.LeftPanel.LeftPanelWidth = new GridLength(340);
        host.Vm.LeftPanel.PdkManager.LoadedPdks.ToList().ForEach(p => p.IsEnabled = p.Name == pdkName);
        host.Vm.LeftRail.ShowLibraryCommand.Execute(null);
        if (language == "en") Capture(host.Window, "04-recovered-library");
        new PdkLoader().LoadFromFile(path).Components.Count.ShouldBe(2);
    }

    private static void AssertRowsFit(Window window)
    {
        var rail = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "LeftPanelBorder");
        rail.Bounds.Width.ShouldBe(248);
        var rows = rail.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("pdkRow")).ToList();
        rows.Count.ShouldBeGreaterThan(1);
        foreach (var row in rows)
        {
            var check = row.GetVisualDescendants().OfType<CheckBox>().Single();
            var pdk = check.DataContext.ShouldBeOfType<PdkInfoViewModel>();
            ToolTip.GetTip(check).ShouldBe(pdk.Name);
            AutomationProperties.GetName(check).ShouldBe(pdk.Name);
            var metadata = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("caption"));
            var metadataText = string.Concat(metadata.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
            metadata.TextLayout.TextLines.Sum(line => line.Length).ShouldBeGreaterThanOrEqualTo(metadataText.Length);
            foreach (var line in metadata.TextLayout.TextLines)
            {
                line.HasCollapsed.ShouldBeFalse();
                line.Width.ShouldBeLessThanOrEqualTo(metadata.Bounds.Width + 1);
            }
            metadata.TextLayout.Height.ShouldBeLessThanOrEqualTo(metadata.Bounds.Height + 1);
            foreach (var control in row.GetVisualDescendants().OfType<Control>()
                         .Where(c => c.IsVisible && (c is Button || c is CheckBox || c is TextBlock)))
            {
                var position = control.TranslatePoint(default, row)!.Value;
                position.X.ShouldBeGreaterThanOrEqualTo(0);
                (position.X + control.Bounds.Width).ShouldBeLessThanOrEqualTo(row.Bounds.Width + 1);
                (position.Y + control.Bounds.Height).ShouldBeLessThanOrEqualTo(row.Bounds.Height + 1);
            }
        }
    }

    private static PdkComponentDraft Component(string name, double width, string code) => new()
    {
        Name = name, WidthMicrometers = width, HeightMicrometers = 0.5,
        RawCode = code, RawCodeBackend = "gdsfactory",
        Pins = new() { new() { Name = "a0", OffsetYMicrometers = 0.25, AngleDegrees = 180 },
            new() { Name = "b0", OffsetXMicrometers = 20, OffsetYMicrometers = 0.25 } }
    };

    private static void Capture(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var bitmap = window.CaptureRenderedFrame();
        bitmap.ShouldNotBeNull();
        var output = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output);
        bitmap.Save(Path.Combine(output, name + ".png"));
    }

    /// <summary>Removes this test's isolated preview cache.</summary>
    public void Dispose() { if (Directory.Exists(_cacheRoot)) Directory.Delete(_cacheRoot, true); }
}
