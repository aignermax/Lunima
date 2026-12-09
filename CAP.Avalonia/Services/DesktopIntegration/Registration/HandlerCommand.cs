using System.Text;

namespace CAP.Avalonia.Services.DesktopIntegration.Registration;

/// <summary>
/// The command lines systems store for a link or file handler, and the program they start:
/// Windows (<c>"C:\…\CAP.Desktop.exe" "%1"</c>) and freedesktop <c>Exec=</c> lines.
/// </summary>
public static class HandlerCommand
{
    private const string ExecKey = "Exec=";
    private const string DesktopEntryArgument = " %u";
    private const string ReservedInQuotes = "\"`$\\";
    private const string ExecutableExtension = ".exe";

    /// <summary>The Windows open command for <paramref name="executable"/>.</summary>
    public static string ForWindows(string executable) => $"\"{executable}\" \"%1\"";

    /// <summary>Whether a desktop entry can name <paramref name="executable"/> (no line breaks or other control characters).</summary>
    public static bool FitsDesktopEntry(string executable) => !executable.Any(char.IsControl);

    /// <summary>
    /// The freedesktop <c>Exec</c> value for <paramref name="executable"/>: quoted, with the
    /// characters the spec reserves inside quotes escaped, <c>%</c> doubled (it starts field
    /// codes), then escaped again as a string value.
    /// </summary>
    public static string ForDesktopEntry(string executable)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in executable)
        {
            if (ReservedInQuotes.Contains(c))
                quoted.Append('\\');
            quoted.Append(c == '%' ? "%%" : c.ToString());
        }
        quoted.Append('"');
        return quoted.ToString().Replace("\\", "\\\\", StringComparison.Ordinal) + DesktopEntryArgument;
    }

    /// <summary>
    /// The program a Windows open command starts; <c>null</c> when there is none. Environment
    /// variables are expanded; for an unquoted command with spaces the longest existing
    /// <c>.exe</c> prefix wins, as Windows itself resolves it.
    /// </summary>
    public static string? ExecutableOfWindowsCommand(string? command, Func<string, bool>? exists = null)
    {
        var text = command?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;
        text = Environment.ExpandEnvironmentVariables(text);
        if (text[0] == '"')
        {
            var end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }
        var words = text.Split(' ');
        exists ??= File.Exists;
        for (var count = words.Length; count > 1; count--)
        {
            var candidate = string.Join(' ', words.Take(count));
            if (candidate.EndsWith(ExecutableExtension, StringComparison.OrdinalIgnoreCase) && exists(candidate))
                return candidate;
        }
        return words[0];
    }

    /// <summary>The program the <c>Exec=</c> line of a desktop entry starts; <c>null</c> when there is none.</summary>
    public static string? ExecutableOfDesktopEntry(string entry)
    {
        var line = entry.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(ExecKey, StringComparison.Ordinal));
        if (line == null)
            return null;
        var value = line[ExecKey.Length..].Replace("\\\\", "\\", StringComparison.Ordinal).Trim();
        if (value.Length == 0)
            return null;
        if (value[0] != '"')
            return value.Split(' ', 2)[0].Replace("%%", "%", StringComparison.Ordinal);
        var program = new StringBuilder();
        for (var i = 1; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length && ReservedInQuotes.Contains(value[i + 1]))
                program.Append(value[++i]);
            else if (value[i] == '%' && i + 1 < value.Length && value[i + 1] == '%')
                program.Append(value[++i]);
            else if (value[i] == '"')
                return program.ToString();
            else
                program.Append(value[i]);
        }
        return null;
    }

    /// <summary>
    /// Who a registration points at: this copy, another existing program, or nothing usable.
    /// </summary>
    /// <param name="registered">The registered program, or <c>null</c>.</param>
    /// <param name="ownExecutable">This copy's executable.</param>
    /// <param name="exists">Checks whether a program file exists.</param>
    public static ShellRegistrationState Classify(string? registered, string ownExecutable, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(registered))
            return ShellRegistrationState.NotRegistered;
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (string.Equals(Normalize(registered), Normalize(ownExecutable), comparison))
            return ShellRegistrationState.ThisCopy;
        return exists(registered) ? ShellRegistrationState.OtherCopy : ShellRegistrationState.NotRegistered;
    }

    /// <summary>
    /// The combined state of several registrations (link scheme, file type): another copy wins,
    /// then all-this-copy; anything missing makes it not registered, so a start repairs it.
    /// </summary>
    public static ShellRegistrationState Combine(params ShellRegistrationState[] states)
    {
        if (states.Contains(ShellRegistrationState.OtherCopy))
            return ShellRegistrationState.OtherCopy;
        return states.All(state => state == ShellRegistrationState.ThisCopy)
            ? ShellRegistrationState.ThisCopy
            : ShellRegistrationState.NotRegistered;
    }

    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
