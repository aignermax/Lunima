using CAP.Avalonia.Services.Solvers;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd;

public sealed class MeepImageIdentityTests : IDisposable
{
    private readonly string _context = Path.Combine(Path.GetTempPath(), "meep-identity-" + Guid.NewGuid().ToString("N"));
    internal string Dockerfile => Path.Combine(_context, "Dockerfile");
    internal string BuildContext => _context;

    public MeepImageIdentityTests()
    {
        Directory.CreateDirectory(_context);
        foreach (var name in MeepImageIdentity.CopiedScripts.Append("Dockerfile"))
            File.WriteAllText(Path.Combine(_context, name), $"first {name}\nsecond\n");
    }

    public static IEnumerable<object[]> HashedFiles =>
        MeepImageIdentity.CopiedScripts.Append("Dockerfile").Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(HashedFiles))]
    public void EveryBuildInputChangesTheTag(string name)
    {
        var original = Tag();
        original.ShouldStartWith("lunima-meep:3-");
        Tag().ShouldBe(original);
        var path = Path.Combine(_context, name);
        var content = File.ReadAllText(path);
        File.AppendAllText(path, "changed\n");
        Tag().ShouldNotBe(original);
        File.WriteAllText(path, content);
        Tag().ShouldBe(original);
    }

    [Fact]
    public void LineEndingsAndUnrelatedFilesDoNotChangeTheTag()
    {
        var original = Tag();
        foreach (var name in MeepImageIdentity.CopiedScripts.Append("Dockerfile"))
        {
            var path = Path.Combine(_context, name);
            File.WriteAllText(path, File.ReadAllText(path).Replace("\n", "\r\n"));
        }
        File.WriteAllText(Path.Combine(_context, "unrelated.py"), "ignored");
        Tag().ShouldBe(original);
    }

    [Fact]
    public void MissingInputCannotSilentlyReuseAnOldImage()
    {
        File.Delete(Path.Combine(_context, MeepImageIdentity.CopiedScripts[0]));
        Should.Throw<FileNotFoundException>(() => Tag());
    }

    internal string Tag() => MeepImageIdentity.ComputeTag(Dockerfile, _context);
    public void Dispose() => Directory.Delete(_context, true);
}
