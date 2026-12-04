using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Export;
using CAP_Core.Export;
using CAP_Core.Export.Contracts;
using CAP_Core.Export.Processes;
using CAP_Core.Export.PythonEnvironmentManager;
using Shouldly;
using UnitTests.Export.PythonEnvironmentManager;
using Xunit;

namespace UnitTests.Export;

/// <summary>
/// Issue #1654: a Nazca check that runs past its deadline is inconclusive. Every surface that
/// can see it (Export/Settings status, export preflight, Python Environments list, managed
/// health check) must say so in the active language instead of claiming Nazca is missing,
/// and none may fault.
/// </summary>
[Collection("LocalizationSingleton")]
public sealed class NazcaProbeTimeoutDiagnosticsTests
{
    private static readonly PythonProbeTimeout Timeout =
        new(Path.Combine("venv", "bin", "python3"), "nazca", TimeSpan.FromSeconds(20));

    [Theory]
    [InlineData("en", "✓ Found (v3.12.4)", "timed out after 20 s", "Nazca required", "Skip GDS")]
    [InlineData("de", "✓ Gefunden (v3.12.4)", "Zeitlimit", "Nazca erforderlich", "GDS überspringen")]
    public async Task TimedOutNazcaCheck_IsReportedInTheActiveLanguage_InStatusAndPreflight(
        string language, string pythonStatus, string timeoutText, string title, string skipLabel)
    {
        using var _ = UseLanguage(language);
        var info = new PythonEnvironmentInfo
        {
            PythonAvailable = true, PythonVersion = "3.12.4",
            ProbeError = Timeout.Message, ProbeTimeout = Timeout,
        };
        await using var model = new GdsExportViewModel(new FixedProbeService(() => info), new PythonDiscoveryService());
        model.GenerateGdsEnabled = true;

        await model.CheckEnvironmentAsync();

        model.IsEnvironmentReady.ShouldBeFalse();
        model.PythonStatus.ShouldBe(pythonStatus);
        model.NazcaStatus.ShouldContain(timeoutText);
        model.NazcaStatus.ShouldContain(Timeout.PythonPath, customMessage: "the slow interpreter stays inspectable");
        var box = new RecordingMessageBox();
        (await model.PreflightGdsAsync(box)).ShouldBe(GdsPreflightDecision.SkipGds);
        box.Title.ShouldBe(title);
        box.Message.ShouldNotBeNull().ShouldContain(model.NazcaStatus);
        box.Buttons.ShouldNotBeNull()[2].ShouldBe(skipLabel);
    }

    [Fact]
    public async Task TimedOutInterpreterSearch_ShowsPythonFoundWithoutAnEmptyVersion()
    {
        using var _ = UseLanguage("en");
        await using var model = new GdsExportViewModel(
            new FixedProbeService(() => throw new PythonProbeTimeoutException(Timeout)), new PythonDiscoveryService());

        await model.CheckEnvironmentAsync();

        model.PythonStatus.ShouldBe("✓ Found");
        model.NazcaStatus.ShouldContain("timed out after 20 s");
        model.NazcaStatus.ShouldNotContain("Not installed");
    }

    [Fact]
    public async Task PythonEnvironmentsList_DiscoveryTimeout_CompletesWithAHintInsteadOfFaulting()
    {
        using var _ = UseLanguage("en");
        var registryPath = Path.Combine(Path.GetTempPath(), "probe-timeout-" + Guid.NewGuid() + ".json");
        try
        {
            await using var model = PythonSetupTestServices.Create(new PythonEnvironmentRegistry(registryPath), new TimingOutDiscovery());

            await model.RefreshInterpretersAsync().WaitAsync(TimeSpan.FromSeconds(10));

            model.IsDiscoveringInterpreters.ShouldBeFalse();
            model.ProgressText.ShouldContain("timed out after 20 s");
        }
        finally { File.Delete(registryPath); }
    }

    [Fact]
    public async Task ManagedHealthCheck_ProbeTimeout_IsInconclusive_NotBroken()
    {
        var environment = new PythonEnvironment { Name = "slow", VenvPath = Path.Combine(Path.GetTempPath(), "health-timeout-" + Guid.NewGuid()) };
        Directory.CreateDirectory(Path.GetDirectoryName(environment.PythonExecutable)!);
        await File.WriteAllTextAsync(environment.PythonExecutable, "probe boundary only");
        try
        {
            await new EnvironmentHealthChecker(new TimingOutDiscovery()).CheckAsync(environment);

            environment.Status.ShouldBe(PythonEnvironmentStatus.Unknown);
            environment.LastError.ShouldNotBeNull().ShouldContain("timed out after 20 s");
        }
        finally { Directory.Delete(environment.VenvPath, true); }
    }

    private static IDisposable UseLanguage(string code)
    {
        var previous = LocalizationService.Instance.ActiveLanguageCode;
        LocalizationService.Instance.SetLanguage(code);
        return new Restore(() => LocalizationService.Instance.SetLanguage(previous));
    }

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private sealed class FixedProbeService(Func<PythonEnvironmentInfo> probe) : GdsExportService
    {
        protected override Task<PythonEnvironmentInfo> ProbeEnvironmentAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(probe());
    }

    private sealed class TimingOutDiscovery : PythonDiscoveryService
    {
        public override Task<List<PythonInstallation>> DiscoverPythonWithNazcaAsync(CancellationToken cancellationToken = default) =>
            throw new PythonProbeTimeoutException(Timeout);

        public override Task<PythonInstallation?> CheckPythonInstallation(string pythonPath, string source,
            bool probeGdsFactory = false, CancellationToken cancellationToken = default) =>
            throw new PythonProbeTimeoutException(Timeout);
    }

    private sealed class RecordingMessageBox : IMessageBoxService
    {
        public string? Message { get; private set; }
        public string? Title { get; private set; }
        public IReadOnlyList<string>? Buttons { get; private set; }

        public Task<SavePromptResult> ShowSavePromptAsync(string message, string title) =>
            Task.FromResult(SavePromptResult.Cancel);

        public Task<int> ShowChoicePromptAsync(string message, string title, IReadOnlyList<string> buttonLabels)
        {
            (Message, Title, Buttons) = (message, title, buttonLabels);
            return Task.FromResult(2);
        }
    }
}
