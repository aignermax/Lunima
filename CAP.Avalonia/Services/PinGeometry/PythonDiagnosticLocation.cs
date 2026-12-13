using System.Text.RegularExpressions;

namespace CAP.Avalonia.Services.PinGeometry;

/// <summary>Conservative source locations: ambiguous or generated pins have no underline.</summary>
public static class PythonDiagnosticLocation
{
    private static readonly Regex Tokens = new(
        "#[^\\r\\n]*|'''[\\s\\S]*?'''|\"\"\"[\\s\\S]*?\"\"\"|'(?:\\\\.|[^'\\\\])*'|\"(?:\\\\.|[^\"\\\\])*\"|[A-Za-z_][A-Za-z_0-9]*|[^\\s]",
        RegexOptions.CultureInvariant);

    /// <summary>Finds one literal Nazca Pin or gdsfactory add_port declaration.</summary>
    public static int? PinLine(string source, string pin)
    {
        var tokens = Tokens.Matches(source).Cast<Match>().Where(m => !m.Value.StartsWith('#')).ToArray();
        var lines = new List<int>();
        for (var i = 0; i + 2 < tokens.Length; i++)
        {
            if (tokens[i].Value is not ("Pin" or "add_port") || tokens[i + 1].Value != "(") continue;
            var argument = i + 2;
            if (argument + 2 < tokens.Length && tokens[argument].Value == "name" && tokens[argument + 1].Value == "=")
                argument += 2;
            if (tokens[argument].Value != "'" + pin + "'" && tokens[argument].Value != "\"" + pin + "\"") continue;
            lines.Add(1 + source[..tokens[i].Index].Count(c => c == '\n'));
        }
        return lines.Count == 1 ? lines[0] : null;
    }

    /// <summary>Maps only raw-code traceback frames, never backend/library file line numbers.</summary>
    public static int? TracebackLine(string source, string error)
    {
        var frames = Regex.Matches(error,
            "File [\"'](?:<(?:string|override)>|[^\"'\\r\\n]*lunima_rawcode_[a-fA-F0-9]{32}\\.py)[\"'], line ([0-9]+)");
        if (frames.Count == 0 || !int.TryParse(frames[^1].Groups[1].Value, out var line)) return null;
        return line > 0 && line <= source.Count(c => c == '\n') + 1 ? line : null;
    }
}
