using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.AgentBridge.Tools.Session;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace UnitTests.AgentBridge;

/// <summary>Verifies cancellation and reentrant closing cannot publish a stale window image.</summary>
public sealed class WindowCaptureCancellationTests
{
    /// <summary>Cancels inside rendering, then closes inside rendering, using the real catalog.</summary>
    [AvaloniaFact]
    public async Task CancellationDuringRender_DiscardsImage_AndNextCallStillWorks()
    {
        using var lifetime = DesktopWindowTestLifetime.Start();
        using var cancellation = new CancellationTokenSource();
        var probe = new RenderProbe();
        var window = new Window { Width = 200, Height = 100, Content = probe };
        try
        {
            await using var session = HeadlessAgentSession.Create(TextWriter.Null,
                services => services.AddSingleton(new AppWindowSnapshots(() => lifetime)));
            window.Show();
            window.UpdateLayout();
            var listed = await session.Catalog.InvokeAsync("list_windows", JsonSerializer.SerializeToElement(new { }));
            var entry = JsonDocument.Parse(listed.Content[0].Text!).RootElement.EnumerateArray().ShouldHaveSingleItem();
            var args = JsonSerializer.SerializeToElement(new { window = entry.GetProperty("id").GetString() });
            probe.OnRender = cancellation.Cancel;
            await Should.ThrowAsync<OperationCanceledException>(() => session.Catalog.InvokeAsync("screenshot", args, cancellation.Token));
            probe.Rendered.ShouldBeTrue();
            probe.OnRender = null;
            (await session.Catalog.InvokeAsync("screenshot", args)).IsError.ShouldBeFalse();
            probe.OnRender = window.Close;
            var closing = await session.Catalog.InvokeAsync("screenshot", args);
            closing.IsError.ShouldBeTrue();
            closing.Content[0].Text.ShouldContain("list_windows");
            var closed = await session.Catalog.InvokeAsync("screenshot", args);
            closed.IsError.ShouldBeTrue();
            closed.Content[0].Text.ShouldContain("list_windows");
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class RenderProbe : Control
    {
        public Action? OnRender { get; set; }
        public bool Rendered { get; private set; }
        public override void Render(DrawingContext context)
        {
            Rendered = true;
            context.FillRectangle(Brushes.CornflowerBlue, new Rect(Bounds.Size));
            OnRender?.Invoke();
        }
    }
}
