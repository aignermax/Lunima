using CAP.Avalonia.Services.DesktopIntegration.Registration;
using CAP.Avalonia.ViewModels.Settings.DesktopIntegration;
using Shouldly;
using Xunit;

namespace UnitTests.ViewModels.Settings;

/// <summary>
/// Settings → Links and files: shows who opens lunima:// links and .lun files, offers "Use this
/// copy" only when that changes something, and reports a partial registration.
/// </summary>
[Collection("LocalizationSingleton")]
public class DesktopIntegrationSettingsViewModelTests
{
    [Fact]
    public async Task ThisCopyRegistered_ShowsIt_AndOffersNothing()
    {
        var vm = await LoadedAsync(new FakeRegistration(new ShellRegistrationStatus(ShellRegistrationState.ThisCopy, "/opt/Lunima/Lunima")));

        vm.IsThisCopy.ShouldBeTrue();
        vm.CanRegister.ShouldBeFalse();
        vm.StatusText.ShouldContain("This copy");
        vm.ProblemText.ShouldBeEmpty();
    }

    [Fact]
    public async Task OtherCopyRegistered_NamesIt_AndOffersToTakeOver()
    {
        var registration = new FakeRegistration(new ShellRegistrationStatus(ShellRegistrationState.OtherCopy, @"C:\Program Files\Lunima\CAP.Desktop.exe"));
        var vm = await LoadedAsync(registration);

        vm.StatusText.ShouldContain("Another Lunima");
        vm.OtherHandler.ShouldBe(@"C:\Program Files\Lunima\CAP.Desktop.exe");
        vm.CanRegister.ShouldBeTrue();

        await vm.RegisterCommand.ExecuteAsync(null);

        registration.Registered.ShouldBeTrue();
        vm.IsThisCopy.ShouldBeTrue();
        vm.CanRegister.ShouldBeFalse();
    }

    [Fact]
    public async Task PartialRegistration_IsShown_AndCanBeRetried()
    {
        var registration = new FakeRegistration(new ShellRegistrationStatus(ShellRegistrationState.NotRegistered))
        {
            AfterRegister = new ShellRegistrationStatus(ShellRegistrationState.ThisCopy, "/opt/Lunima/Lunima", "xdg-mime: exit code 1"),
        };
        var vm = await LoadedAsync(registration);

        await vm.RegisterCommand.ExecuteAsync(null);

        vm.ProblemText.ShouldContain("xdg-mime: exit code 1");
        vm.CanRegister.ShouldBeTrue("a partial registration can be completed");
    }

    [Theory]
    [InlineData(ShellRegistrationState.ManagedBySystem, "macOS")]
    [InlineData(ShellRegistrationState.Unsupported, "development")]
    public async Task SystemsWithoutRuntimeRegistration_ExplainWhy(ShellRegistrationState state, string expected)
    {
        var vm = await LoadedAsync(new FakeRegistration(new ShellRegistrationStatus(state)));

        vm.StatusText.ShouldContain(expected);
        vm.CanRegister.ShouldBeFalse();
    }

    [Fact]
    public async Task RegistrationThatThrows_IsShown_AndThePageStaysUsable()
    {
        var vm = await LoadedAsync(new ThrowingRegistration());

        vm.ProblemText.ShouldContain("registry locked");
        vm.IsBusy.ShouldBeFalse();
    }

    private sealed class ThrowingRegistration : IShellRegistration
    {
        public Task<ShellRegistrationStatus> QueryAsync(CancellationToken cancellationToken = default) =>
            throw new UnauthorizedAccessException("registry locked");

        public Task<ShellRegistrationStatus> RegisterAsync(CancellationToken cancellationToken = default) =>
            throw new UnauthorizedAccessException("registry locked");
    }

    private static async Task<DesktopIntegrationSettingsViewModel> LoadedAsync(IShellRegistration registration)
    {
        var vm = new DesktopIntegrationSettingsViewModel(registration);
        if (vm.RefreshCommand.ExecutionTask is { } loading)
            await loading;
        return vm;
    }

    private sealed class FakeRegistration(ShellRegistrationStatus initial) : IShellRegistration
    {
        public ShellRegistrationStatus? AfterRegister { get; init; }

        public bool Registered { get; private set; }

        public Task<ShellRegistrationStatus> QueryAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Registered ? AfterRegister ?? new ShellRegistrationStatus(ShellRegistrationState.ThisCopy) : initial);

        public Task<ShellRegistrationStatus> RegisterAsync(CancellationToken cancellationToken = default)
        {
            Registered = true;
            return QueryAsync(cancellationToken);
        }
    }
}
