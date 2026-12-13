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

        calls.Single(args => args is ["image", "rm", ..]).ShouldBe(new[] { "image", "rm", "lunima-meep:3" });
        calls.FindIndex(args => args[0] == "build").ShouldBeLessThan(calls.FindIndex(args => args is ["image", "ls", ..]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ObsoleteTagsSharingAnImageAreRemovedIndividuallyUnlessRunning(bool running)
    {
        const string tag = "lunima-meep:3-current";
        var references = new HashSet<string> { "lunima-meep:3", "lunima-meep:3-old", "other:keep" };
        var calls = new List<string[]>();
        var runner = Runner(calls, args =>
        {
            if (args is ["image", "inspect", ..]) return Result(1);
            if (args is ["image", "ls", ..])
                return Result(0, $"{tag} sha256:current\n" +
                    string.Join("\n", references.Select(reference => $"{reference} sha256:old")));
            if (args is ["ps", "-q", "--filter", "ancestor=sha256:old"])
                return Result(0, running ? "running-container\n" : "");
            if (args is ["image", "rm", var reference])
            {
                calls[^2].ShouldBe(new[] { "ps", "-q", "--filter", "ancestor=sha256:old" });
                return Result(references.Remove(reference) ? 0 : 1);
            }
            return Result(0);
        });
        var service = new DockerFdtdSMatrixService(tag, "Dockerfile", "scripts", processRunner: runner.Object);

        (await service.EnsureImageAsync()).ShouldBeNull();

        var removals = calls.Where(args => args is ["image", "rm", ..]).ToArray();
        removals.Length.ShouldBe(running ? 0 : 2);
        references.OrderBy(reference => reference).ToArray().ShouldBe(running
            ? new[] { "lunima-meep:3", "lunima-meep:3-old", "other:keep" }
            : new[] { "other:keep" });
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
