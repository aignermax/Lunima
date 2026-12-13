using System.Diagnostics;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Solvers;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd;
using CAP_DataAccess.Persistence.PIR;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd;

/// <summary>Exercises cancellation through the shared UI pipeline and Docker orchestration, without Docker.</summary>
[Collection("LocalizationSingleton")]
public class Issue1739DockerCancellationTests
{
    [AvaloniaFact]
    public async Task CancelWaitsForContainerRemovalAndPreservesStoredMatrix()
    {
        var process = new HeldDockerProcesses();
        var solver = new DockerFdtdSMatrixService("test-image", "unused", "unused", processRunner: process);
        var old = new ComponentSMatrixData();
        var store = new Dictionary<string, ComponentSMatrixData> { ["instance"] = old };
        var component = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        await using var vm = new ComponentSettingsDialogViewModel(Helpers.SParameterImportTestCatalog.Create(),
            Mock.Of<IFileDialogService>(), createFdtdRun: host => new FdtdRunViewModel(host, fdtdService: solver),
            fdtdRequestFactory: (_, _) => Task.FromResult<FdtdSMatrixRequest?>(new()
            {
                Polygons = new[] { new FdtdPolygon { Points = new[]
                {
                    new FdtdPoint(0, 0), new FdtdPoint(8, 0), new FdtdPoint(8, 0.5)
                } } },
                Ports = new[] { new FdtdPort { Name = "o1" }, new FdtdPort { Name = "o2", X = 8 } }
            }));
        vm.FdtdRun.Mode.AvailableMemoryBytes = () => 64L << 30;
        vm.Configure("instance", "instance", "Waveguide", store, liveComponent: component);
        var run = vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
        try
        {
            await process.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            vm.FdtdRun.CancelRunCommand.CanExecute(null).ShouldBeTrue();
            vm.FdtdRun.CancelRunCommand.Execute(null);
            await process.Removing.Task.WaitAsync(TimeSpan.FromSeconds(5));
            run.IsCompleted.ShouldBeFalse("the run must await container cleanup before becoming idle");
            process.RemoveArguments.ShouldBe(new[] { "rm", "-f", process.ContainerName! });
            process.RemoveToken.CanBeCanceled.ShouldBeFalse("cleanup must outlive the cancelled solve token");
            store["instance"].ShouldBeSameAs(old);
        }
        finally
        {
            vm.FdtdRun.CancelRecalculate();
            process.Removed.TrySetResult();
            await run.WaitAsync(TimeSpan.FromSeconds(5));
        }
        vm.FdtdRun.IsComputing.ShouldBeFalse();
        Directory.Exists(process.WorkingDirectory).ShouldBeFalse("the temporary request is removed after cleanup");
        store["instance"].ShouldBeSameAs(old);
    }

    private sealed class HeldDockerProcesses : ISolverProcessRunner
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Removing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Removed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? ContainerName { get; private set; }
        public string? WorkingDirectory { get; private set; }
        public string[]? RemoveArguments { get; private set; }
        public CancellationToken RemoveToken { get; private set; }

        public async Task<SubprocessJsonRunner.RunResult> RunAsync(ProcessStartInfo startInfo,
            string stdinPayload, TimeSpan timeout, CancellationToken ct, Action<string>? onStderrLine = null)
        {
            var args = startInfo.ArgumentList.ToArray();
            if (args[0] == "run")
            {
                ContainerName = args[Array.IndexOf(args, "--name") + 1];
                WorkingDirectory = startInfo.WorkingDirectory;
                File.Exists(Path.Combine(WorkingDirectory, "_fdtd_request.json")).ShouldBeTrue();
                Started.TrySetResult();
                try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
                catch (OperationCanceledException) { }
                return new(SubprocessJsonRunner.Outcome.Cancelled, -1, "", "", null);
            }
            if (args[0] == "rm")
            {
                RemoveArguments = args;
                RemoveToken = ct;
                Removing.TrySetResult();
                await Removed.Task;
            }
            return new(SubprocessJsonRunner.Outcome.Completed, 0, args[0] == "version" ? "29.0" : "", "", null);
        }
    }
}
