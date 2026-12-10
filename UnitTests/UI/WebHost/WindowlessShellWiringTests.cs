using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Settings;
using CAP.Avalonia.Views.Settings;
using CAP.Avalonia.Views.Shell.DesktopOnly;
using CAP.Avalonia.Views.Shell.Hosting;
using Moq;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.UI.WebHost;

/// <summary>
/// In the web app every feature that would open its own window either opens in-page (settings,
/// renaming) or offers the desktop app, never silently does nothing.
/// </summary>
[Collection("LocalizationSingleton")]
public class WindowlessShellWiringTests
{
    [AvaloniaFact]
    public async Task Settings_OpenInPage_WithTheHostsPages()
    {
        var (vm, presenter, _, _) = Wire(() => new SettingsWindowViewModel([new StubPage()]));

        await vm.ShowSettingsWindowAsync!(null);

        var view = presenter.Requests.ShouldHaveSingleItem().Content.ShouldBeOfType<SettingsView>();
        view.DataContext.ShouldBeOfType<SettingsWindowViewModel>().SelectedPage.ShouldBeOfType<StubPage>();
    }

    [AvaloniaFact]
    public async Task Settings_ForAPageTheHostLacks_OfferTheDesktopApp()
    {
        var (vm, presenter, _, _) = Wire(() => new SettingsWindowViewModel([new StubPage()]));

        await vm.ShowSettingsWindowAsync!(typeof(PythonEnvironmentsSettingsPage));

        presenter.Requests.ShouldHaveSingleItem().Content.ShouldBeOfType<DesktopOnlyFeatureView>();
    }

    [AvaloniaFact]
    public async Task ExportOptions_OfferTheDesktopApp()
    {
        var (vm, presenter, _, _) = Wire(() => null);

        await vm.GdsFactoryExportFormat.ShowOptionsDialogAsync!();

        presenter.Requests.ShouldHaveSingleItem().Content.ShouldBeOfType<DesktopOnlyFeatureView>();
    }

    [AvaloniaFact]
    public async Task RenamingAGroupTemplate_UsesTheInPageInputDialog()
    {
        var (vm, _, input, _) = Wire(() => null);
        input.Setup(dialog => dialog.ShowInputDialogAsync(It.IsAny<string>(), It.IsAny<string>(), "Old"))
            .ReturnsAsync("New");

        var renamed = await vm.LeftPanel.ComponentLibrary.ShowRenameDialogAsync!("Old");

        renamed.ShouldBe("New");
    }

    [AvaloniaFact]
    public void DisposingTheBindings_RestoresTheDesktopCallbacks()
    {
        var (vm, _, _, bindings) = Wire(() => null);
        vm.ShowSettingsWindowAsync.ShouldNotBeNull();

        bindings.Dispose();

        vm.ShowSettingsWindowAsync.ShouldBeNull();
        vm.CanvasInteraction.OpenComponentSettings.ShouldBeNull();
    }

    private static (MainViewModel Vm, RecordingPresenter Presenter, Mock<IInputDialogService> Input, CallbackBindings Bindings)
        Wire(Func<SettingsWindowViewModel?> settings)
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.ShowSettingsWindowAsync = null;
        vm.CanvasInteraction.OpenComponentSettings = null;
        var presenter = new RecordingPresenter();
        var input = new Mock<IInputDialogService>();
        var bindings = new CallbackBindings();
        var gate = new DesktopOnlyGate(presenter, Mock.Of<IUrlLauncher>(), () => Task.CompletedTask);
        WindowlessShellWiring.Wire(vm, bindings, gate, input.Object, presenter, settings);
        return (vm, presenter, input, bindings);
    }

    private sealed class RecordingPresenter : IShellDialogPresenter
    {
        public List<ShellDialogRequest> Requests { get; } = [];

        public Task ShowModalAsync(ShellDialogRequest request)
        {
            Requests.Add(request);
            return Task.CompletedTask;
        }

        public void ShowModeless(ShellDialogRequest request) => Requests.Add(request);
    }

    private sealed class StubPage : ISettingsPage
    {
        public string Title => "Stub";
        public string Icon => "?";
        public string? Category => null;
        public object ViewModel { get; } = new object();
    }
}
