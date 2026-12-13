using System.Diagnostics;
using CAP.Avalonia.Services.Solvers;
using Shouldly;
using Xunit;
using Xunit.Abstractions;

namespace UnitTests.Solvers.Fdtd;

/// <summary>Real Docker provisioning freshness, without Meep or physical solver validation.</summary>
public sealed class MeepImageDockerJourneyTests(ITestOutputHelper output)
{
    private const string Helper = "fdtd_field_helpers.py";
    private const string Container = "lunima-provisioning-old";
    private const string ForeignTag = "foreign-provisioning:keep";
    private static readonly TimeSpan JourneyTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Updated helpers reach new containers while running old containers and foreign tags survive.</summary>
    [IsolatedDockerFact]
    [Trait("Category", "Slow")]
    [Trait("Category", "Heavy")]
    public async Task UpdatedHelperReachesNewContainerAndUnchangedContextDoesNotBuild()
    {
        var elapsed = Stopwatch.StartNew();
        using var deadline = new CancellationTokenSource(JourneyTimeout);
        var ct = deadline.Token;
        var docker = new IsolatedDockerRunner();
        await docker.VerifyAsync(ct);
        output.WriteLine(await docker.ExecuteAsync(["version", "--format", "{{json .Server}}"], ct));
        using var context = new MeepImageIdentityTests();
        Materialize(context);

        var firstTag = await ProvisionAsync(context, docker, ct);
        (await RunHelperAsync(docker, firstTag, ct)).ShouldBe("helper-v1");
        await docker.ExecuteAsync(["tag", firstTag, ForeignTag], ct);
        await docker.ExecuteAsync(["run", "-d", "--name", Container, "--entrypoint", "python",
            firstTag, "-c", "import time; time.sleep(600)"], ct);
        await AssertOldContainerAsync(docker, ct);

        File.WriteAllText(Path.Combine(context.BuildContext, Helper), "print('helper-v2')\n");
        var secondTag = await ProvisionAsync(context, docker, ct);
        (await RunHelperAsync(docker, secondTag, ct)).ShouldBe("helper-v2");
        secondTag.ShouldNotBe(firstTag);
        secondTag.ShouldBe(context.Tag());
        await AssertOldContainerAsync(docker, ct);
        (await docker.ExecuteAsync(["image", "inspect", firstTag, "--format", "{{.Id}}"], ct)).ShouldNotBeEmpty();

        var commandsBeforeReuse = docker.Commands.Count;
        (await ProvisionAsync(context, docker, ct)).ShouldBe(secondTag);
        docker.Commands.Skip(commandsBeforeReuse).ShouldHaveSingleItem()
            .ShouldBe(new[] { "image", "inspect", secondTag });
        (await RunHelperAsync(docker, secondTag, ct)).ShouldBe("helper-v2");

        await docker.ExecuteAsync(["stop", "--time", "1", Container], ct);
        await docker.ExecuteAsync(["rm", Container], ct);
        File.WriteAllText(Path.Combine(context.BuildContext, Helper), "print('helper-v3')\n");
        var thirdTag = await ProvisionAsync(context, docker, ct);
        thirdTag.ShouldNotBe(secondTag);
        (await RunHelperAsync(docker, thirdTag, ct)).ShouldBe("helper-v3");
        var remaining = await docker.ExecuteAsync(["image", "ls", "--format", "{{.Repository}}:{{.Tag}}"], ct);
        remaining.Split('\n').ShouldNotContain(firstTag);
        remaining.Split('\n').ShouldNotContain(secondTag);
        remaining.Split('\n').ShouldContain(thirdTag);
        (await RunHelperAsync(docker, ForeignTag, ct)).ShouldBe("helper-v1");
        docker.Commands.Count(args => args[0] == "build").ShouldBe(3);
        output.WriteLine($"PASS: {firstTag} -> {secondTag} -> {thirdTag}; elapsed={elapsed.Elapsed}");
    }

    private static void Materialize(MeepImageIdentityTests context)
    {
        foreach (var script in MeepImageIdentity.CopiedScripts)
            File.WriteAllText(Path.Combine(context.BuildContext, script), "# provisioning fixture\n");
        File.WriteAllText(Path.Combine(context.BuildContext, Helper), "print('helper-v1')\n");
        File.WriteAllText(context.Dockerfile, "FROM python:3.12-alpine\nWORKDIR /app\n"
            + $"COPY {string.Join(' ', MeepImageIdentity.CopiedScripts)} /app/\n"
            + $"ENTRYPOINT [\"python\", \"/app/{Helper}\"]\n");
    }

    private static async Task<string> ProvisionAsync(MeepImageIdentityTests context,
        IsolatedDockerRunner docker, CancellationToken ct)
    {
        var commandsBeforeProvision = docker.Commands.Count;
        var service = new DockerFdtdSMatrixService(null, context.Dockerfile, context.BuildContext, processRunner: docker);
        var failure = await service.EnsureImageAsync(ct);
        failure.ShouldBeNull($"{failure?.Error}\n{failure?.RawStderr}");
        return docker.Commands.Skip(commandsBeforeProvision).Single(args => args is ["image", "inspect", _])[2];
    }

    private static Task<string> RunHelperAsync(IsolatedDockerRunner docker, string tag, CancellationToken ct) =>
        docker.ExecuteAsync(["run", "--rm", "--platform", "linux/amd64", tag], ct);

    private static async Task AssertOldContainerAsync(IsolatedDockerRunner docker, CancellationToken ct)
    {
        (await docker.ExecuteAsync(["inspect", "--format", "{{.State.Running}}", Container], ct)).ShouldBe("true");
        (await docker.ExecuteAsync(["exec", Container, "python", "/app/" + Helper], ct)).ShouldBe("helper-v1");
    }
}
