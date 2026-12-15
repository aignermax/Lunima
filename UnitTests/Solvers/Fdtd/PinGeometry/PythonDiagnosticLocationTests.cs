using CAP.Avalonia.Services.PinGeometry;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.PinGeometry;

public class PythonDiagnosticLocationTests
{
    [Theory]
    [InlineData("# nd.Pin('b0')\nnd.Pin('b0').put(20)", 2)]
    [InlineData("text = \"nd.Pin('b0')\"\nnd.Pin(\n 'b0')", 2)]
    [InlineData("c.add_port(name=\"b0\", center=(20,0))", 1)]
    [InlineData("nd.Pin('b0')\nnd.Pin('b0')", null)]
    [InlineData("nd.Pin(variable)", null)]
    [InlineData("'''nd.Pin('b0')'''", null)]
    public void OnlyUniqueLiteralCallsAreMarked(string code, int? line) =>
        PythonDiagnosticLocation.PinLine(code, "b0").ShouldBe(line);

    [Theory]
    [InlineData("<string>", 2)]
    [InlineData("<override>", 2)]
    [InlineData("C:/Temp/lunima_rawcode_0123456789abcdef0123456789abcdef.py", 2)]
    [InlineData("/tmp/lunima_rawcode_0123456789abcdef0123456789abcdef.py", 2)]
    [InlineData("/library/package.py", null)]
    public void TracebacksOnlyMarkUserCode(string file, int? expected) =>
        PythonDiagnosticLocation.TracebackLine("first\nsecond", $"File \"{file}\", line 2\nValueError")
            .ShouldBe(expected);
}
