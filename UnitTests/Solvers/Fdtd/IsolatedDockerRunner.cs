using System.Diagnostics;
using System.Text.Json;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Export;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd;

/// <summary>Requires the disposable daemon launcher; ordinary test runs explicitly skip Docker.</summary>
public sealed class IsolatedDockerFactAttribute : FactAttribute
{
    /// <summary>Enables the scenario only when the isolated launcher supplies its daemon identity.</summary>
    public IsolatedDockerFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LUNIMA_DOCKER_TEST_TOKEN")))
            Skip = "Run scripts/run_meep_provisioning_e2e.py to create a disposable Docker daemon.";
    }
}

internal sealed class IsolatedDockerRunner : ISolverProcessRunner
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(60);
    private readonly SolverProcessRunner _real = new();
    private readonly ProcessLaunchFactory _factory = ProcessLaunchFactory.CreateDefault();
    private readonly string _host = Environment.GetEnvironmentVariable("LUNIMA_DOCKER_TEST_HOST") ?? "";
    private bool _verified;
    internal List<string[]> Commands { get; } = [];

    internal async Task VerifyAsync(CancellationToken ct)
    {
        Uri.TryCreate(_host, UriKind.Absolute, out var endpoint).ShouldBeTrue();
        endpoint!.Scheme.ShouldBe("tcp");
        endpoint.Host.ShouldBe("127.0.0.1");
        var token = Environment.GetEnvironmentVariable("LUNIMA_DOCKER_TEST_TOKEN");
        Guid.TryParseExact(token, "N", out _).ShouldBeTrue();
        var info = await ExecuteAsync(["info", "--format", "{{json .}}"], ct);
        using var document = JsonDocument.Parse(info);
        document.RootElement.GetProperty("OSType").GetString().ShouldBe("linux");
        document.RootElement.GetProperty("Labels").EnumerateArray().Select(x => x.GetString())
            .ShouldContain("lunima.provisioning-test=" + token);
        _verified = true;
        (await ExecuteAsync(["ps", "-aq"], ct)).ShouldBeEmpty();
        (await ExecuteAsync(["image", "ls", "-aq"], ct)).ShouldBeEmpty();
    }

    /// <inheritdoc/>
    public async Task<SubprocessJsonRunner.RunResult> RunAsync(ProcessStartInfo startInfo,
        string stdinPayload, TimeSpan timeout, CancellationToken ct, Action<string>? onStderrLine = null)
    {
        var args = startInfo.ArgumentList.ToArray();
        if (!_verified) args.ShouldBe(new[] { "info", "--format", "{{json .}}" });
        args.ShouldNotContain("--force");
        args.ShouldNotContain("prune");
        if (args is ["image", "rm", ..]) args.ShouldNotContain("-f");
        startInfo.Environment.Remove("DOCKER_CONTEXT");
        startInfo.Environment.Remove("DOCKER_TLS_VERIFY");
        startInfo.Environment.Remove("DOCKER_CERT_PATH");
        startInfo.Environment.Remove("BUILDX_BUILDER");
        startInfo.Environment.Remove("BUILDX_CONFIG");
        startInfo.Environment["DOCKER_HOST"] = _host;
        Commands.Add(args);
        return await _real.RunAsync(startInfo, stdinPayload, timeout, ct, onStderrLine);
    }

    internal async Task<string> ExecuteAsync(string[] args, CancellationToken ct)
    {
        _factory.TryBuild("docker", args, null, null, out var start, out var error).ShouldBeTrue(error);
        var result = await RunAsync(start, "", CommandTimeout, ct);
        result.Outcome.ShouldBe(SubprocessJsonRunner.Outcome.Completed, result.StartError);
        result.ExitCode.ShouldBe(0, result.Stderr);
        return result.Stdout.Trim();
    }
}
