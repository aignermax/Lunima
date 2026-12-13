using System.Text.RegularExpressions;
using CAP.Avalonia.Services.Solvers;
using Shouldly;
using Xunit;

namespace UnitTests.Architecture.Packaging;

/// <summary>
/// The installed app builds the Meep image from <c>scripts/fdtd/Dockerfile</c> with the shipped
/// <c>scripts/</c> folder as build context. Every file the Dockerfile COPYs must therefore be
/// published beside the binary, or the image build fails on every fresh install (the developer's
/// machine hides it because the image already exists).
/// </summary>
public class FdtdDockerContextShippedTests
{
    private static readonly string RepositoryRoot = SourceSizePolicy.RepositoryRoot();
    private static readonly Regex CopyLine = new(@"^\s*COPY\s+(?<args>.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    [Fact]
    public void EveryDockerfileCopySource_IsShippedBesideTheBinary()
    {
        var sources = CopySources(File.ReadAllText(Path.Combine(RepositoryRoot, "scripts", "fdtd", "Dockerfile")));
        var manifest = DesktopContentManifest.Load(Path.Combine(RepositoryRoot, "CAP.Desktop", "CAP.Desktop.csproj"));

        sources.ShouldContain("fdtd_sparams.py", "the COPY scan found nothing; the guard must not pass vacuously");
        sources.OrderBy(source => source).ShouldBe(MeepImageIdentity.CopiedScripts.OrderBy(source => source));
        manifest.Ships("scripts/fdtd/Dockerfile").ShouldBeTrue();
        sources.Where(source => !manifest.Ships("scripts/" + source)).ShouldBeEmpty(
            "scripts/fdtd/Dockerfile COPYs these from the scripts/ build context, but CAP.Desktop.csproj does not publish them");
    }

    [Fact]
    public void CopySources_ReadsEverySourceButNotTheDestination()
    {
        var sources = CopySources("FROM x\nCOPY a.py b.py /work/\ncopy --chown=1 c.py /work/c.py\nRUN echo COPY d.py\n");

        sources.ShouldBe(new[] { "a.py", "b.py", "c.py" });
    }

    /// <summary>Source operands of every COPY instruction (flags and the destination dropped).</summary>
    internal static IReadOnlyList<string> CopySources(string dockerfile) =>
        CopyLine.Matches(dockerfile)
            .Select(match => match.Groups["args"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(token => !token.StartsWith("--", StringComparison.Ordinal)).ToList())
            .SelectMany(tokens => tokens.Take(tokens.Count - 1))
            .ToList();
}
