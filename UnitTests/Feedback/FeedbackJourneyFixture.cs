using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.ViewModels.Feedback;
using CAP.Avalonia.Views.Feedback;
using CAP.Avalonia.Views.Shell;
using CAP.Avalonia.Views.Shell.Hosting;
using Shouldly;
using UnitTests.Helpers;
using CAP.Avalonia.DI;
using Microsoft.Extensions.DependencyInjection;

namespace UnitTests.Feedback;

internal sealed class FeedbackJourneyFixture : IDisposable
{
    private readonly ServiceProvider _services;
    public RecordingLauncher Launcher { get; } = new();
    public FeedbackViewModel Feedback { get; }
    public CAP.Avalonia.ViewModels.MainViewModel Main { get; }
    public MainToolbarView Toolbar { get; }
    public Window Window { get; }
    public InPageDialogPresenter Presenter { get; }
    public FeedbackDialog Dialog => Presenter.OpenFrames.Single().GetVisualDescendants().OfType<FeedbackDialog>().Single();

    public FeedbackJourneyFixture(int width = 1440, bool compact = false)
    {
        var layer = new Panel();
        Presenter = new InPageDialogPresenter(layer);
        _services = new ServiceCollection()
            .AddSingleton<IUrlLauncher>(Launcher)
            .AddSingleton(new ShellDialogHost { Presenter = Presenter })
            .AddSingleton(new FeedbackEnvironment("test-build", "Test OS"))
            .AddFeedbackFeature().BuildServiceProvider();
        Feedback = _services.GetRequiredService<FeedbackViewModel>();
        Main = MainViewModelTestHelper.CreateMainViewModel(feedback: Feedback);
        Main.FileOperations.SetActiveProcess(CAP_Core.Components.Process.ActiveProcessSelection.Playground(), markDirty: false);
        Main.Home.IsHomeVisible = false;
        var core = TestComponentFactory.CreateBasicComponent();
        core.Identifier = "Preserved design";
        core.PhysicalX = 200;
        core.PhysicalY = 200;
        Main.Canvas.AddComponent(core);
        Main.CompactLayout.IsBrowserHost = compact;
        var shell = new MainShellView { DataContext = Main };
        Window = new Window { Width = width, Height = 820,
            Content = new Panel { Children = { shell, layer } } };
        Window.Show();
        Dispatcher.UIThread.RunJobs();
        Toolbar = shell.FindControl<MainToolbarView>("ToolbarView")
            ?? shell.GetVisualDescendants().OfType<MainToolbarView>().Single();
    }

    public Task Open()
    {
        var button = Toolbar.FindControl<Button>(Main.CompactLayout.IsCompact ? "CompactFeedbackButton" : "FeedbackButton")!;
        button.Command.ShouldBeSameAs(Feedback.OpenCommand);
        var task = Feedback.OpenCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        return task;
    }

    public void Type(string text)
    {
        var input = Dialog.FindControl<TextBox>("ReportTextBox")!;
        input.Focus();
        Window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
        Feedback.ReportText.ShouldBe(text);
    }

    public void Preview()
    {
        var button = Dialog.FindControl<Button>("PreviewButton")!;
        button.Command!.CanExecute(null).ShouldBeTrue();
        button.Command.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose()
    {
        Presenter.CloseAll();
        Window.Close();
        Main.Dispose();
        _services.Dispose();
        Dispatcher.UIThread.RunJobs();
    }

    internal sealed class RecordingLauncher : IUrlLauncher
    {
        public List<string> Calls { get; } = [];
        public bool Fail { get; set; }
        public void Open(string url)
        {
            Calls.Add(url);
            if (Fail) throw new InvalidOperationException("Test browser unavailable");
        }
        public void OpenFileOrDirectory(string path) => throw new NotSupportedException();
        public void RevealInFileManager(string path) => throw new NotSupportedException();
    }
}
