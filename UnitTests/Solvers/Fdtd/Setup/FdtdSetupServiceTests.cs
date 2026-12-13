using System.Diagnostics;
using System.Text.Json;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Solvers.Fdtd;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.Setup;

public class FdtdSetupServiceTests
{
    [Fact]
    public async Task TidyPreview_SendsSetupModeWithoutRequiringApiKey()
    {
        var runner = new SetupProcesses("tidy3d");
        var service = new Tidy3dSMatrixService("python", "stub.py", () => null, processRunner: runner);
        var result = await service.PreviewSetupAsync(Request());
        result.Success.ShouldBeTrue(result.Error);
        result.Setup!.Is3D.ShouldBeTrue();
        runner.Modes.ShouldBe(new[] { "setup" });
        Directory.Exists(runner.WorkingDirectory).ShouldBeFalse();
    }

    [Fact]
    public async Task MeepPreview_SendsSetupModeWithSingleRankAndCleansContainer()
    {
        var runner = new SetupProcesses("meep");
        var service = new DockerFdtdSMatrixService("test-setup", "unused", "unused", processRunner: runner);
        var result = await service.PreviewSetupAsync(Request() with { Cores = 8 });
        result.Success.ShouldBeTrue(result.Error);
        result.Setup.ShouldNotBeNull();
        runner.Modes.ShouldBe(new[] { "setup" });
        var args = runner.ContainerArguments!;
        args[Array.IndexOf(args, "-np") + 1].ShouldBe("1");
        runner.Removed.ShouldBeTrue();
        Directory.Exists(runner.WorkingDirectory).ShouldBeFalse();
    }

    private static FdtdSMatrixRequest Request() => new()
    {
        Polygons = FieldView.SyntheticFieldFactory.Bend().Outline,
        Ports = new[] { new FdtdPort { Name = "o1" } },
    };

    private sealed class SetupProcesses(string backend) : ISolverProcessRunner
    {
        public List<string> Modes { get; } = new();
        public string? WorkingDirectory { get; private set; }
        public string[]? ContainerArguments { get; private set; }
        public bool Removed { get; private set; }

        public Task<SubprocessJsonRunner.RunResult> RunAsync(ProcessStartInfo startInfo,
            string stdinPayload, TimeSpan timeout, CancellationToken ct, Action<string>? onStderrLine = null)
        {
            var args = startInfo.ArgumentList.ToArray();
            var output = "";
            if (args[0] == "rm") Removed = true;
            if (backend == "tidy3d" || args[0] == "run")
            {
                WorkingDirectory = startInfo.WorkingDirectory;
                ContainerArguments = args;
                var input = backend == "tidy3d" ? stdinPayload
                    : File.ReadAllText(Path.Combine(WorkingDirectory, "_fdtd_request.json"));
                using var json = JsonDocument.Parse(input);
                Modes.Add(json.RootElement.GetProperty("mode").GetString()!);
                output = FdtdSetupTests.Fixture(backend);
            }
            return Task.FromResult(new SubprocessJsonRunner.RunResult(
                SubprocessJsonRunner.Outcome.Completed, 0, output, "", null));
        }
    }
}
