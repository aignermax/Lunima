using CAP.Avalonia.Services;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.ViewModels.Sharing;

/// <summary>
/// The whole share journey through the real editor: a design copied as a link opens in a fresh
/// editor with the same components and connections, as an unsaved copy.
/// </summary>
[Collection("LocalizationSingleton")]
public class ShareLinkRoundTripTests
{
    [Fact]
    public async Task ExampleSharedAsLink_OpensInAFreshEditor_AsAnUnsavedCopy()
    {
        var sender = MainViewModelTestHelper.CreateMainViewModel();
        var example = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Mach-Zehnder Interferometer.lun");
        (await sender.FileOperations.OpenDesignAsCopyAsync(example)).ShouldBeTrue();
        string? link = null;
        sender.ShareLink.CopyToClipboard = text => { link = text; return Task.CompletedTask; };

        await sender.ShareLink.CopyLinkCommand.ExecuteAsync(null);

        var json = DesignShareLink.ReadDesign(link.ShouldNotBeNull()).ShouldNotBeNull();
        var received = Path.Combine(Path.GetTempPath(), $"shared-{Guid.NewGuid():N}.lun");
        try
        {
            File.WriteAllText(received, json);
            var receiver = MainViewModelTestHelper.CreateMainViewModel();

            (await receiver.Home.OpenStartupProjectAsync(received, asCopy: true)).ShouldBeTrue();

            receiver.Canvas.Components.Count.ShouldBe(sender.Canvas.Components.Count);
            receiver.Canvas.Connections.Count.ShouldBe(sender.Canvas.Connections.Count);
            receiver.Canvas.Components.Count.ShouldBeGreaterThan(0);
            receiver.FileOperations.CurrentFilePath.ShouldBeNull("a shared design is a copy until the receiver saves it");
        }
        finally
        {
            File.Delete(received);
        }
    }
}
