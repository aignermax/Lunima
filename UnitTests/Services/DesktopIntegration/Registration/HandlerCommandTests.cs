using CAP.Avalonia.Services.DesktopIntegration.Registration;
using Shouldly;
using Xunit;

namespace UnitTests.Services.DesktopIntegration.Registration;

/// <summary>
/// The handler command lines Windows and Linux desktops store, read back to the program they
/// start, and the decision whether a registration belongs to this copy.
/// </summary>
public class HandlerCommandTests
{
    [Fact]
    public void WindowsCommand_QuotesTheProgramAndTheArgument()
    {
        HandlerCommand.ForWindows(@"C:\Program Files\Lunima\CAP.Desktop.exe")
            .ShouldBe("\"C:\\Program Files\\Lunima\\CAP.Desktop.exe\" \"%1\"");
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\Lunima\\CAP.Desktop.exe\" \"%1\"", "C:\\Program Files\\Lunima\\CAP.Desktop.exe")]
    [InlineData("C:\\Lunima\\CAP.Desktop.exe %1", "C:\\Lunima\\CAP.Desktop.exe")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    [InlineData("\"unterminated", null)]
    public void WindowsCommand_NamesItsProgram(string? command, string? program)
    {
        HandlerCommand.ExecutableOfWindowsCommand(command).ShouldBe(program);
    }

    [Theory]
    [InlineData("/opt/Lunima/Lunima")]
    [InlineData("/home/a b/Lunima 0.22/Lunima")]
    [InlineData("/home/x/odd \"name\" $HOME `cmd` back\\slash/Lunima")]
    public void DesktopEntryExec_RoundTripsAnyPath(string executable)
    {
        var entry = "[Desktop Entry]\nExec=" + HandlerCommand.ForDesktopEntry(executable) + "\n";

        HandlerCommand.ExecutableOfDesktopEntry(entry).ShouldBe(executable);
    }

    [Fact]
    public void DesktopEntryExec_PassesTheLinkOrFile()
    {
        HandlerCommand.ForDesktopEntry("/opt/Lunima/Lunima").ShouldBe("\"/opt/Lunima/Lunima\" %u");
    }

    [Theory]
    [InlineData("[Desktop Entry]\nName=x\n", null)]
    [InlineData("[Desktop Entry]\nExec=/usr/bin/lunima %u\n", "/usr/bin/lunima")]
    public void DesktopEntry_UnquotedOrMissingExec(string entry, string? program)
    {
        HandlerCommand.ExecutableOfDesktopEntry(entry).ShouldBe(program);
    }

    [Fact]
    public void Classify_TellsThisCopy_AnotherCopy_AndAStaleOne()
    {
        var own = Path.Combine(Path.GetTempPath(), "lunima-own", "Lunima");
        var other = Path.Combine(Path.GetTempPath(), "lunima-other", "Lunima");

        HandlerCommand.Classify(own, own, _ => true).ShouldBe(ShellRegistrationState.ThisCopy);
        HandlerCommand.Classify(other, own, _ => true).ShouldBe(ShellRegistrationState.OtherCopy);
        HandlerCommand.Classify(other, own, _ => false).ShouldBe(ShellRegistrationState.NotRegistered, "a deleted copy is fair game");
        HandlerCommand.Classify(null, own, _ => true).ShouldBe(ShellRegistrationState.NotRegistered);
    }

    [Fact]
    public void WindowsPlan_RegistersTheSchemeAndTheFileType_ForThatProgram()
    {
        var plan = WindowsClassesPlan.For(@"D:\Lunima\Lunima.exe");

        plan.ShouldContain(new WindowsClassesPlan.Value("lunima", "URL Protocol", ""));
        plan.ShouldContain(new WindowsClassesPlan.Value(WindowsClassesPlan.SchemeCommandKey, null, "\"D:\\Lunima\\Lunima.exe\" \"%1\""));
        plan.ShouldContain(new WindowsClassesPlan.Value(".lun", null, WindowsClassesPlan.DesignProgId));
        plan.ShouldContain(new WindowsClassesPlan.Value(@"Lunima.Design\shell\open\command", null, "\"D:\\Lunima\\Lunima.exe\" \"%1\""));
    }

    [Fact]
    public void LinuxEntry_DeclaresBothMimeTypes_AndTheIconWhenGiven()
    {
        var entry = LinuxDesktopEntry.Create("/opt/Lunima/Lunima", "/home/u/.local/share/icons/lunima.png");

        entry.ShouldContain("MimeType=x-scheme-handler/lunima;application/x-lunima-design;");
        entry.ShouldContain("Icon=/home/u/.local/share/icons/lunima.png");
        HandlerCommand.ExecutableOfDesktopEntry(entry).ShouldBe("/opt/Lunima/Lunima");
        LinuxDesktopEntry.Create("/opt/Lunima/Lunima", null).ShouldNotContain("Icon=");
        LinuxDesktopEntry.MimePackage().ShouldContain("<glob pattern=\"*.lun\"/>");
    }
}
