using CAP.Avalonia.Services;
using Shouldly;
using Xunit;

namespace UnitTests.Services;

/// <summary>File names typed into the web app's save prompt become safe download names.</summary>
public class DownloadFileNameTests
{
    [Theory]
    [InlineData("my-chip", "my-chip.lun")]
    [InlineData("my-chip.lun", "my-chip.lun")]
    [InlineData("MY-CHIP.LUN", "MY-CHIP.LUN")]
    [InlineData("design v1.2", "design v1.2.lun")]
    [InlineData("  ring  ", "ring.lun")]
    [InlineData("folder/ring", "ring.lun")]
    public void FromTyped_KeepsOnlyTheFileNameAndAddsTheExtension(string typed, string expected) =>
        DownloadFileName.FromTyped(typed, ".lun").ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("folder/")]
    public void FromTyped_RejectsNamesWithoutAFile(string? typed) =>
        DownloadFileName.FromTyped(typed, ".lun").ShouldBeNull();
}
