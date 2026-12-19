using System.Diagnostics;
using CAP_Core.Export;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Relay;

/// <summary>
/// Runs the relay's own offline tests (<c>node --test</c> in Tools/feedback-relay) so a change to the
/// relay source breaks this suite too. Skipped where Node.js is not installed.
/// </summary>
public class FeedbackRelaySourceTests
{
    private static readonly TimeSpan RunLimit = TimeSpan.FromMinutes(2);

    [SkippableFact]
    public async Task RelayTests_Pass()
    {
        var folder = RelayFolder();
        var factory = ProcessLaunchFactory.CreateDefault();
        Skip.If(!NodeAvailable(factory), "Node.js is not installed.");
        factory.TryBuild("node", ["--test"], folder, null, out var start, out var error).ShouldBeTrue(error);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;

        using var node = Process.Start(start)!;
        var output = node.StandardOutput.ReadToEndAsync();
        var errors = node.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(RunLimit);
        await node.WaitForExitAsync(limit.Token);

        node.ExitCode.ShouldBe(0, await output + await errors);
        (await output).ShouldContain("fail 0");
    }

    private static bool NodeAvailable(ProcessLaunchFactory factory)
    {
        if (!factory.TryBuild("node", ["--version"], null, null, out var start, out _))
            return false;
        start.RedirectStandardOutput = true;
        try
        {
            using var node = Process.Start(start)!;
            var version = node.StandardOutput.ReadToEnd().Trim().TrimStart('v');
            node.WaitForExit();
            return node.ExitCode == 0 && int.TryParse(version.Split('.')[0], out var major) && major >= 20;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static string RelayFolder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Tools", "feedback-relay")))
            directory = directory.Parent;
        return Path.Combine(directory?.FullName ?? throw new DirectoryNotFoundException("Tools/feedback-relay"), "Tools", "feedback-relay");
    }
}
