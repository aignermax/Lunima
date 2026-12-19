using CAP_Core.Feedback;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Core;

/// <summary>Log lines in a public report lose folders and the user's name; a file name may stay.</summary>
public class FeedbackPathRedactorTests
{
    private static readonly FeedbackPathRedactor Redactor = new(
        [@"C:\Users\Jane Doe", "/home/jdoe", "/Users/jdoe"], "jdoe");

    [Theory]
    [InlineData(@"Saved C:\Users\Jane Doe\Documents\chip.lun", "Saved <path>/chip.lun")]
    [InlineData(@"Saved c:/users/jane doe/Documents/chip.lun.", "Saved <path>/chip.lun.")]
    [InlineData(@"Could not read D:\Projects\Secret\design.lun: access denied", "Could not read <path>/design.lun: access denied")]
    [InlineData(@"Folder C:\Work\Wafers missing", "Folder <path> missing")]
    [InlineData(@"Share \\fileserver\team\chips\a.gds failed", "Share <path>/a.gds failed")]
    [InlineData("Opened file:///C:/Users/Jane%20Doe/x.lun", "Opened <path>/x.lun")]
    [InlineData("Opened file:///home/jdoe/x.lun", "Opened <path>/x.lun")]
    [InlineData("Prefs /home/jdoe/.config/lunima/user-preferences.json", "Prefs <path>/user-preferences.json")]
    [InlineData("Prefs /Users/jdoe/Library/Application Support/Lunima", "Prefs <path> Support/Lunima")]
    [InlineData("Temp /tmp/lunima-123/run.py exited", "Temp <path>/run.py exited")]
    [InlineData("Mount /Volumes/External/pdk.json", "Mount <path>/pdk.json")]
    [InlineData("Config ~/lunima/settings.json", "Config <path>/settings.json")]
    [InlineData("Hello jdoe, routing done", "Hello <user>, routing done")]
    public void PathsAndUserName_AreRemoved(string line, string expected) => Redactor.Redact(line).ShouldBe(expected);

    [Theory]
    [InlineData("Routing finished in 12.5 ms (3/4 wires)")]
    [InlineData("See https://github.com/aignermax/Lunima/issues/1 for details")]
    [InlineData("Ratio 1/2 at 1550 nm, port a/b")]
    [InlineData("Component MMI_2x2 at (10, 20)")]
    public void OrdinaryText_IsUnchanged(string line) => Redactor.Redact(line).ShouldBe(line);

    [Fact]
    public void UserNameWithSpaces_NeverSurvivesInPieces()
    {
        var redacted = Redactor.Redact(@"Error in C:\Users\Jane Doe\AppData\Roaming\Lunima\log.txt (line 3)");

        redacted.ShouldNotContain("Jane");
        redacted.ShouldNotContain("Doe");
        redacted.ShouldBe("Error in <path>/log.txt (line 3)");
    }

    [Fact]
    public void CurrentUser_HomeFolderIsRemoved()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var redacted = FeedbackPathRedactor.ForCurrentUser().Redact($"Wrote {Path.Combine(home, "Documents", "chip.lun")}");

        redacted.ShouldBe("Wrote <path>/chip.lun");
    }
}
