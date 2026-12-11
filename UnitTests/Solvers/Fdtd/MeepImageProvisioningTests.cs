using System.Diagnostics;
using CAP.Avalonia.Services.Solvers;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd;

public class MeepImageProvisioningTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CurrentContentTagControlsBuild(bool present)
    {
        using var context = new MeepImageIdentityTests();
        var tag = context.Tag();
        var calls = new List<string[]>();
        var runner = Runner(calls, args => Result(args[0] == "image" && args[1] == "inspect" && !present ? 1 : 0));
        var service = new DockerFdtdSMatrixService(null, context.Dockerfile, context.BuildContext, processRunner: runner.Object);

        (await service.EnsureImageAsync()).ShouldBeNull();

        calls[0].ShouldBe(new[] { "image", "inspect", tag });
        var builds = calls.Where(args => args[0] == "build").ToArray();
        builds.Length.ShouldBe(present ? 0 : 1);
        if (!present)
            builds[0].ShouldBe(new[] { "build", "--platform", "linux/amd64", "-f", context.Dockerfile, "-t", tag, context.BuildContext });
        else calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task SuccessfulBuildRemovesOnlyUnusedObsoleteImagesWithoutForce()
    {
        const string tag = "lunima-meep:3-current";
        var calls = new List<string[]>();
        var runner = Runner(calls, args => args switch
        {
            ["image", "inspect", ..] => Result(1),
            ["image", "ls", ..] => Result(0, $"{tag} sha256:current\nlunima-meep:3 sha256:old\n"
                + "lunima-meep:3-running sha256:running\nlunima-meep:alias sha256:current\nother:tag sha256:other\n"),
            ["ps", "-q", "--filter", "ancestor=sha256:running"] => Result(0, "running-container\n"),
            _ => Result(0)
        });
        var service = new DockerFdtdSMatrixService(tag, "Dockerfile", "scripts", processRunner: runner.Object);

        (await service.EnsureImageAsync()).ShouldBeNull();

        calls.Single(args => args is ["image", "rm", ..]).ShouldBe(new[] { "image", "rm", "sha256:old" });
        calls.FindIndex(args => args[0] == "build").ShouldBeLessThan(calls.FindIndex(args => args is ["image", "ls", ..]));
    }

    [Theory]
    [InlineData("build")]
    [InlineData("ls")]
    [InlineData("ps")]
    public async Task FailedBuildOrUncertainInventoryNeverDeletesImages(string failure)
    {
        var calls = new List<string[]>();
        var runner = Runner(calls, args =>
        {
            if (args is ["image", "inspect", ..] || args.Contains(failure)) return Result(1);
            return Result(0, args is ["image", "ls", ..] ? "lunima-meep:3 sha256:old\n" : "");
        });
        var service = new DockerFdtdSMatrixService("lunima-meep:3-current", "Dockerfile", "scripts", processRunner: runner.Object);

        var result = await service.EnsureImageAsync();

        (result == null).ShouldBe(failure != "build");
        calls.ShouldNotContain(args => args[0] == "image" && args[1] == "rm");
        if (failure == "build") calls.ShouldNotContain(args => args[0] == "image" && args[1] == "ls");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingBuildFilesDoNotPreventConstructionAndReturnSolverFailure(bool missingDirectory)
    {
        using var context = new MeepImageIdentityTests();
        var buildContext = missingDirectory ? Path.Combine(context.BuildContext, "missing") : context.BuildContext;
        File.Delete(Path.Combine(context.BuildContext, MeepImageIdentity.CopiedScripts[0]));
        var calls = new List<string[]>();
        var runner = Runner(calls, _ => Result(0));

        var service = new DockerFdtdSMatrixService(null, Path.Combine(buildContext, "Dockerfile"),
            buildContext, processRunner: runner.Object);
        var result = await service.EnsureImageAsync();

        result.ShouldNotBeNull();
        result.Success.ShouldBeFalse();
        result.Error.ShouldContain("Could not read the FDTD image build files");
        calls.ShouldBeEmpty();
    }

    private static Mock<ISolverProcessRunner> Runner(List<string[]> calls, Func<string[], SubprocessJsonRunner.RunResult> respond)
    {
        var mock = new Mock<ISolverProcessRunner>();
        mock.Setup(runner => runner.RunAsync(It.IsAny<ProcessStartInfo>(), It.IsAny<string>(), It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>(), It.IsAny<Action<string>?>()))
            .Returns((ProcessStartInfo start, string _, TimeSpan timeout, CancellationToken ct, Action<string>? progress) =>
            {
                timeout.ShouldBeGreaterThan(TimeSpan.Zero);
                var args = start.ArgumentList.ToArray();
                calls.Add(args);
                return Task.FromResult(respond(args));
            });
        return mock;
    }

    private static SubprocessJsonRunner.RunResult Result(int exitCode, string stdout = "") =>
        new(SubprocessJsonRunner.Outcome.Completed, exitCode, stdout, "", null);
}
