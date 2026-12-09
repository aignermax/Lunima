using CAP.Avalonia.Services.DesktopHandoff;
using Shouldly;
using Xunit;

namespace UnitTests.Services.DesktopHandoff;

/// <summary>
/// Where a design received through a link is stored before it opens: a new private folder each
/// time, old ones cleaned up.
/// </summary>
public class SharedDesignFileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"shared-designs-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void EachDesign_GetsItsOwnFile_WithTheContent()
    {
        var first = SharedDesignFile.TryWrite(_root, "{\"a\":1}", out var error).ShouldNotBeNull();
        var second = SharedDesignFile.TryWrite(_root, "{\"b\":2}", out _).ShouldNotBeNull();

        error.ShouldBeNull();
        first.ShouldNotBe(second);
        File.ReadAllText(first).ShouldBe("{\"a\":1}");
        Path.GetExtension(first).ShouldBe(".lun");
    }

    [Fact]
    public void Folders_AreReadableByTheOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
            return;
        var path = SharedDesignFile.TryWrite(_root, "{}", out _).ShouldNotBeNull();

        File.GetUnixFileMode(_root).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(Path.GetDirectoryName(path)!).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Fact]
    public void FoldersOlderThanADay_AreRemoved_RecentOnesKept()
    {
        var old = Path.GetDirectoryName(SharedDesignFile.TryWrite(_root, "{}", out _))!;
        var recent = Path.GetDirectoryName(SharedDesignFile.TryWrite(_root, "{}", out _))!;
        Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));

        SharedDesignFile.TryWrite(_root, "{}", out _);

        Directory.Exists(old).ShouldBeFalse();
        Directory.Exists(recent).ShouldBeTrue();
    }

    [Fact]
    public void UnwritableLocation_ReportsTheError()
    {
        var blocked = Path.Combine(_root, "file");
        Directory.CreateDirectory(_root);
        File.WriteAllText(blocked, "not a folder");

        SharedDesignFile.TryWrite(blocked, "{}", out var error).ShouldBeNull();
        error.ShouldNotBeNullOrEmpty();
    }
}
