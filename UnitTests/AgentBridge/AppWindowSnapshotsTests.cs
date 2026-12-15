using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.AgentBridge.Protocol;
using CAP.Avalonia.Services.AgentBridge.Tools.Session;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP.Avalonia.Views;
using CAP.Avalonia.Views.Shell;
using CAP_Core.Export;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Moq;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SkiaSharp;
using UnitTests.Helpers;

namespace UnitTests.AgentBridge;

/// <summary>Exercises window discovery and PNG capture through the production tool dispatch.</summary>
public sealed class AppWindowSnapshotsTests
{
    /// <summary>Discovers real editor hosts, decodes their captures and rejects closed IDs.</summary>
    [AvaloniaFact]
    public async Task RealDispatch_ListsCapturesAndRetiresEditorAndFdtdWindows()
    {
        using var lifetime = DesktopWindowTestLifetime.Start();
        await using var session = HeadlessAgentSession.Create(TextWriter.Null,
            services => services.AddSingleton(new AppWindowSnapshots(() => lifetime)));
        var owner = new Window { Title = "Bridge test owner" };
        var factory = new ComponentEditorHostFactory((window, errors) => new ComponentSettingsDialogFactory(
            SParameterImportTestCatalog.Create(), window, errors, null, null, null, null, null, null, null, null,
            matrixWriter: new CAP_DataAccess.Import.SMatrixFile()));
        var hosts = factory.Create(owner, session.Main.LeftPanel, session.Main.Canvas, session.Main.FileOperations,
            _ => null, new CAP_Core.ErrorConsoleService(), () => { });
        var draft = new PdkComponentDraft
        {
            Name = "Bridge inspected coupler", WidthMicrometers = 10, HeightMicrometers = 2,
            Pins = [new PhysicalPinDraft { Name = "o1" }, new PhysicalPinDraft { Name = "o2" }]
        };
        var template = PdkTemplateConverter.ConvertToTemplate(draft, "Test PDK", null);
        session.Main.LeftPanel.AllTemplates.Add(template);
        var store = new Mock<IUserPdkLibrary>();
        store.Setup(s => s.ListCustomPdks()).Returns(new List<UserPdkInfo> { new("Test PDK", "test-pdk.json", null) });
        await using var model = new NewComponentViewModel(SParameterImportTestCatalog.Create(),
            new ComponentGeometryExtractor(Mock.Of<IPdkGeometryRenderer>(), Mock.Of<IPdkGeometryRenderer>()),
            null, store.Object, []);
        model.LoadForEdit(template).ShouldBeTrue();
        try
        {
            owner.Show();
            await hosts.Editors.ShowAsync(model);
            var editor = owner.OwnedWindows.OfType<NewComponentWindow>().ShouldHaveSingleItem();
            await model.ShowStoredSMatrices!(template.PdkSource, template.Name);
            var fdtd = editor.OwnedWindows.OfType<ComponentSettingsDialog>().ShouldHaveSingleItem();
            var windows = await List(session.Dispatcher);
            foreach (var (window, kind, file) in new[]
            {
                ((Window)editor, "component_editor", "01-component-editor.png"),
                ((Window)fdtd, "fdtd", "02-fdtd.png")
            })
            {
                var entry = windows.EnumerateArray().Single(w => w.GetProperty("kind").GetString() == kind);
                var id = entry.GetProperty("id").GetString()!;
                entry.GetProperty("title").GetString().ShouldBe(window.Title);
                window.Title += " (updated)";
                (await List(session.Dispatcher)).EnumerateArray().ShouldContain(w => w.GetProperty("id").GetString() == id);
                var result = await Task.Run(() => Call(session.Dispatcher, "screenshot", new { window = id }));
                result.GetProperty("isError").GetBoolean().ShouldBeFalse();
                var png = Convert.FromBase64String(result.GetProperty("content")[0].GetProperty("data").GetString()!);
                using var decoded = SKBitmap.Decode(png);
                decoded.ShouldNotBeNull();
                var expected = PixelSize.FromSize(window.ClientSize, window.RenderScaling);
                (decoded.Width, decoded.Height).ShouldBe((expected.Width, expected.Height));
                decoded.Pixels.Distinct().Take(20).Count().ShouldBe(20);
                var directory = Environment.GetEnvironmentVariable("UI_SHOT_DIR");
                if (directory != null)
                {
                    Directory.CreateDirectory(Path.Combine(directory, "issue-1793"));
                    File.WriteAllBytes(Path.Combine(directory, "issue-1793", file), png);
                }
            }
            var oldId = windows.EnumerateArray().Single(w => w.GetProperty("kind").GetString() == "fdtd").GetProperty("id").GetString()!;
            fdtd.Close();
            Dispatcher.UIThread.RunJobs();
            var stale = await Call(session.Dispatcher, "screenshot", new { window = oldId });
            stale.GetProperty("isError").GetBoolean().ShouldBeTrue();
            stale.GetProperty("content")[0].GetProperty("text").GetString().ShouldContain("list_windows");
            editor.Close();
            Dispatcher.UIThread.RunJobs();
            (await List(session.Dispatcher)).EnumerateArray().ShouldNotContain(w => w.GetProperty("kind").GetString() == "component_editor");
        }
        finally
        {
            owner.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>Preserves canvas capture and reports unsupported window capture without a desktop.</summary>
    [AvaloniaFact]
    public async Task WindowlessDispatch_ReturnsEmptyAndActionableError_AndPreservesCanvasDefault()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        (await List(session.Dispatcher)).GetArrayLength().ShouldBe(0);
        var result = await Call(session.Dispatcher, "screenshot", new { window = "not-a-desktop-handle" });
        result.GetProperty("isError").GetBoolean().ShouldBeTrue();
        result.GetProperty("content")[0].GetProperty("text").GetString().ShouldContain("unsupported");
        foreach (var invalid in new object[] { new { window = "" }, new { window = 42 }, new { window = "id", width_px = 200 } })
            (await Call(session.Dispatcher, "screenshot", invalid)).GetProperty("isError").GetBoolean().ShouldBeTrue();
        var canvas = await Call(session.Dispatcher, "screenshot", new { width_px = 100 });
        canvas.GetProperty("content")[0].GetProperty("type").GetString().ShouldBe("image");
    }

    private static async Task<JsonElement> List(McpJsonRpcDispatcher dispatcher)
    {
        var result = await Call(dispatcher, "list_windows", new { });
        result.GetProperty("isError").GetBoolean().ShouldBeFalse();
        return JsonDocument.Parse(result.GetProperty("content")[0].GetProperty("text").GetString()!).RootElement.Clone();
    }

    private static async Task<JsonElement> Call(McpJsonRpcDispatcher dispatcher, string name, object arguments)
    {
        var request = JsonSerializer.SerializeToElement(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name, arguments } });
        var response = await dispatcher.DispatchAsync(request, default).WaitAsync(TimeSpan.FromSeconds(30));
        return JsonDocument.Parse(response!).RootElement.GetProperty("result").Clone();
    }
}
