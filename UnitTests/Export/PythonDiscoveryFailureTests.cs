using System.ComponentModel;
using CAP_Core.Export;
using CAP_Core.Export.Contracts;
using CAP_Core.Export.Processes;
using Shouldly;

namespace UnitTests.Export;

public sealed class PythonDiscoveryFailureTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task MissingExecutable_IsNotAnInstallation(int code)
    {
        var service = FailingProbe(new Win32Exception(code));
        if (code == 3 && !OperatingSystem.IsWindows())
        {
            await Should.ThrowAsync<Win32Exception>(() => service.CheckPythonInstallation("python", "Test"));
            return;
        }
        (await service.CheckPythonInstallation("missing-python", "Test")).ShouldBeNull();
    }

    [Theory]
    [InlineData("library")]
    [InlineData("entrypoint")]
    [InlineData("descriptors")]
    [InlineData("unexpected")]
    public async Task LauncherFailure_IsSurfaced(string failure)
    {
        Exception expected = failure switch
        {
            "library" => new DllNotFoundException("System.Native"),
            "entrypoint" => new EntryPointNotFoundException("SystemNative_Dup"),
            // EMFILE on Unix, not a start failure of one executable on any platform.
            "descriptors" => new Win32Exception(24),
            _ => new InvalidOperationException("Launcher failed")
        };
        var actual = await Record.ExceptionAsync(() =>
            FailingProbe(expected).CheckPythonInstallation("python", "Test"));
        actual.ShouldBeSameAs(expected);
    }

    /// <summary>Errors that say "this executable cannot be started" on the current platform.</summary>
    public static TheoryData<int> CandidateLocalErrors() => OperatingSystem.IsWindows()
        ? new TheoryData<int> { 5, 193, 216 } // access denied, not a valid image, wrong machine type
        : new TheoryData<int> { 8, 13 };     // ENOEXEC (malformed), EACCES (not executable)

    [Theory]
    [MemberData(nameof(CandidateLocalErrors))]
    public async Task UnstartableCandidate_IsNotAnInstallation(int code)
    {
        (await FailingProbe(new Win32Exception(code)).CheckPythonInstallation("broken-python", "Test")).ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(CandidateLocalErrors))]
    public async Task DiscoverPythonWithNazca_SkipsBrokenFirstCandidate(int code)
    {
        var found = await BrokenThenWorking(code).DiscoverPythonWithNazcaAsync();
        found.Select(installation => installation.Path).ShouldBe(new[] { WorkingPython });
    }

    [Theory]
    [MemberData(nameof(CandidateLocalErrors))]
    public async Task FindFirstNazcaPythonPath_SkipsBrokenFirstCandidate(int code)
    {
        (await BrokenThenWorking(code).FindFirstNazcaPythonPathAsync()).ShouldBe(WorkingPython);
    }

    [Fact]
    public async Task LoaderFailure_OnFirstCandidate_StopsBothSearches()
    {
        var expected = new DllNotFoundException("System.Native");
        var service = new PythonDiscoveryService(null, (_, _, _) => Task.FromException<CapturedProcessResult>(expected),
            _ => new[] { (BrokenPython, "Active venv"), (WorkingPython, "System") });
        (await Record.ExceptionAsync(() => service.DiscoverPythonWithNazcaAsync())).ShouldBeSameAs(expected);
        (await Record.ExceptionAsync(() => service.FindFirstNazcaPythonPathAsync())).ShouldBeSameAs(expected);
    }

    [Theory]
    [MemberData(nameof(CandidateLocalErrors))]
    public async Task UnstartableFirst_TimedOutSecond_ReportsTheTimeout(int code)
    {
        // #1660: an inconclusive Nazca probe must not become "no Python" just because another candidate is broken.
        var service = new PythonDiscoveryService(null, (startInfo, _, _) =>
                startInfo.FileName.EndsWith(BrokenPython, StringComparison.Ordinal)
                    ? Task.FromException<CapturedProcessResult>(new Win32Exception(code))
                    : Task.FromResult(startInfo.ArgumentList.Contains("--version")
                        ? new CapturedProcessResult(0, "Python 3.12.4", "", false)
                        : new CapturedProcessResult(-1, "", "", true)),
            _ => new[] { (BrokenPython, "Active venv"), (WorkingPython, "System") });
        await Should.ThrowAsync<PythonProbeTimeoutException>(() => service.DiscoverPythonWithNazcaAsync());
        await Should.ThrowAsync<PythonProbeTimeoutException>(() => service.FindFirstNazcaPythonPathAsync());
    }

    [Fact]
    public async Task Cancellation_IsSurfaced()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new PythonDiscoveryService().CheckPythonInstallation("python", "Test",
                cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task PackageImportFailure_PreservesPythonInstallation()
    {
        var calls = 0;
        var service = new PythonDiscoveryService(null, (_, _, _) => Task.FromResult(
            ++calls == 1 ? new CapturedProcessResult(0, "Python 3.12", "", false)
                : new CapturedProcessResult(1, "", "No module named nazca", false)));
        var installation = await service.CheckPythonInstallation("python", "Test");
        installation.ShouldNotBeNull();
        installation.HasNazca.ShouldBeFalse();
    }

    private const string BrokenPython = "broken-venv-python";
    private const string WorkingPython = "working-python";

    /// <summary>A present-but-unstartable active venv followed by a working interpreter with Nazca.</summary>
    private static PythonDiscoveryService BrokenThenWorking(int code) => new(null,
        (startInfo, _, _) => startInfo.FileName.EndsWith(BrokenPython, StringComparison.Ordinal)
            ? Task.FromException<CapturedProcessResult>(new Win32Exception(code))
            : Task.FromResult(startInfo.ArgumentList.Contains("--version")
                ? new CapturedProcessResult(0, "Python 3.12.4", "", false)
                : new CapturedProcessResult(0, "0.6.1", "", false)),
        _ => new[] { (BrokenPython, "Active venv"), (WorkingPython, "System") });

    private static PythonDiscoveryService FailingProbe(Exception error) =>
        new(null, (_, _, _) => Task.FromException<CapturedProcessResult>(error));
}
