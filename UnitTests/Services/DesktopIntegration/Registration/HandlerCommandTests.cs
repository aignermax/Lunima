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
    [InlineData("/home/x/Lunima 100%/Lunima %u")]
    public void DesktopEntryExec_RoundTripsAnyPath(string executable)
    {
        var entry = "[Desktop Entry]\nExec=" + HandlerCommand.ForDesktopEntry(executable) + "\n";

        HandlerCommand.ExecutableOfDesktopEntry(entry).ShouldBe(executable);
    }

    [Fact]
    public void DesktopEntryExec_DoublesPercent_SoNoFieldCodeHidesInThePath()
    {
        HandlerCommand.ForDesktopEntry("/opt/100%/Lunima").ShouldBe("\"/opt/100%%/Lunima\" %u");
    }

    [Fact]
    public void PathWithLineBreak_DoesNotFitADesktopEntry()
    {
        HandlerCommand.FitsDesktopEntry("/opt/Lunima/Lunima").ShouldBeTrue();
        HandlerCommand.FitsDesktopEntry("/opt/evil\nExec=/bin/sh/Lunima").ShouldBeFalse();
    }

    [Fact]
    public void UnquotedWindowsCommandWithSpaces_ResolvesLikeWindows()
    {
        var installed = @"C:\Program Files\Other App\other.exe";

        HandlerCommand.ExecutableOfWindowsCommand(installed + " \"%1\"", path => path == installed).ShouldBe(installed);
        HandlerCommand.ExecutableOfWindowsCommand(@"C:\Tools\x.exe %1", _ => false).ShouldBe(@"C:\Tools\x.exe");
    }

    [Fact]
    public void WindowsCommand_ExpandsEnvironmentVariables()
    {
        Environment.SetEnvironmentVariable("LUNIMA_TEST_ROOT", "/opt/lunima-test");

        HandlerCommand.ExecutableOfWindowsCommand("\"%LUNIMA_TEST_ROOT%/CAP.Desktop.exe\" \"%1\"")
            .ShouldBe("/opt/lunima-test/CAP.Desktop.exe");
    }

    [Fact]
    public void Combine_AnotherCopyWins_MissingPartsNeedRepair()
    {
        HandlerCommand.Combine(ShellRegistrationState.ThisCopy, ShellRegistrationState.ThisCopy).ShouldBe(ShellRegistrationState.ThisCopy);
        HandlerCommand.Combine(ShellRegistrationState.ThisCopy, ShellRegistrationState.NotRegistered).ShouldBe(ShellRegistrationState.NotRegistered);
        HandlerCommand.Combine(ShellRegistrationState.ThisCopy, ShellRegistrationState.OtherCopy).ShouldBe(ShellRegistrationState.OtherCopy);
    }

    [Theory]
    [InlineData("/home/u/Projects/Lunima/CAP.Desktop/bin/Release/net10.0/CAP.Desktop", true)]
    [InlineData("/home/u/Projects/Lunima/CAP.Desktop/bin/Debug/net10.0/CAP.Desktop", true)]
    [InlineData("/usr/share/dotnet/dotnet", true)]
    [InlineData("/home/u/Apps/Lunima/Lunima", false)]
    public void DevelopmentAndThrowAwayCopies_RegisterNothing(string executable, bool transient)
    {
        CAP.Avalonia.Services.DesktopIntegration.ShellRegistrationFactory.IsTransient(executable).ShouldBe(transient);
        CAP.Avalonia.Services.DesktopIntegration.ShellRegistrationFactory.IsTransient(
            Path.Combine(Path.GetTempPath(), "sandbox", "Lunima")).ShouldBeTrue();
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
        plan.ShouldContain(new WindowsClassesPlan.Value(@".lun\OpenWithProgids", WindowsClassesPlan.DesignProgId, ""));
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
