using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.Views.Feedback;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UnitTests.Feedback;

namespace UnitTests.UI.Flows.Feedback;

/// <summary>The real editor window with the feedback panel on fake transports (no network, no browser).</summary>
internal sealed class FeedbackFlowFixture : IDisposable
{
    private static readonly TimeSpan AsyncLimit = TimeSpan.FromSeconds(15);

    public FeedbackFlowFixture(bool withRelay = true, double width = 1440, double height = 900)
    {
        UiFlowTestHost? host = null;
        Kit = new FeedbackTestKit(() => host?.Vm, withRelay);
        var parts = Kit.ShellParts;
        Host = host = new UiFlowTestHost(configureServices: services => services.AddSingleton(parts));
        Host.Window.Width = width;
        Host.Window.Height = height;
        UiInput.RunJobs();
    }

    public UiFlowTestHost Host { get; }
    public FeedbackTestKit Kit { get; }
    public Window Window => Host.Window;

    public T Named<T>(string name) where T : Control =>
        UiInput.Named<T>(Window, name) ?? throw new InvalidOperationException($"{name} not found");

    public Button ToolbarButton => Named<FeedbackToolbarButton>("FeedbackButton").Button;
    public FeedbackPanel Panel => Named<FeedbackPanel>("FeedbackPanel");

    public void Click(string name) => UiInput.Click(Window, Named<Control>(name));

    public void OpenAndType(string text)
    {
        UiInput.Click(Window, ToolbarButton);
        Kit.ViewModel.IsOpen.ShouldBeTrue("the toolbar button opens the panel");
        UiInput.Click(Window, Named<TextBox>("FeedbackTextBox"));
        UiInput.TypeText(Window, text);
    }

    /// <summary>Runs the UI thread until <paramref name="condition"/> holds (the panel's work is async).</summary>
    public void PumpUntil(Func<bool> condition, string because)
    {
        var elapsed = Stopwatch.StartNew();
        while (!condition() && elapsed.Elapsed < AsyncLimit)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        condition().ShouldBeTrue(because);
        UiInput.RunJobs();
    }

    public void Dispose() => Host.Dispose();
}
