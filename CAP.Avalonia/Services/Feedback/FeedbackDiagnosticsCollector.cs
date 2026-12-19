using System.Globalization;
using CAP_Contracts.Logger;
using CAP_Core;
using CAP_Core.Feedback;
using CAP.Avalonia.ViewModels;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>
/// Collects the opt-in diagnostics: version, OS, counts describing the open design and the last
/// error-console lines. The design part carries counts only (no file name, component names or
/// geometry). Log lines are passed through <see cref="FeedbackPathRedactor"/>: folders and the user's
/// name are removed, a file name may remain. Runs on the UI thread (it reads view-model
/// collections) and only when the user ticked diagnostics.
/// </summary>
public sealed class FeedbackDiagnosticsCollector
{
    private readonly ErrorConsoleService? _console;
    private readonly FeedbackEnvironment _environment;
    private readonly Func<MainViewModel?> _main;
    private readonly FeedbackPathRedactor _redactor;

    /// <summary>Creates the collector.</summary>
    /// <param name="console">The error console whose last lines are included; null for none.</param>
    /// <param name="environment">Version and OS.</param>
    /// <param name="main">The editor, for design counts; may return null (no design open).</param>
    /// <param name="redactor">Removes folders and the user name from log lines; the current user's when null.</param>
    public FeedbackDiagnosticsCollector(ErrorConsoleService? console, FeedbackEnvironment environment, Func<MainViewModel?> main,
        FeedbackPathRedactor? redactor = null)
    {
        (_console, _environment, _main) = (console, environment, main);
        _redactor = redactor ?? FeedbackPathRedactor.ForCurrentUser();
    }

    /// <summary>Collects the diagnostics now.</summary>
    public FeedbackDiagnostics Collect()
    {
        var (lines, truncated) = LogTail();
        return new FeedbackDiagnostics(_environment.Version, _environment.OperatingSystem, DesignSummary(), lines, truncated);
    }

    private IReadOnlyList<string> DesignSummary()
    {
        if (_main() is not { } main)
            return Array.Empty<string>();
        var canvas = main.Canvas;
        var blocked = canvas.Connections.Count(c => c.IsBlockedFallback);
        return new[]
        {
            Invariant($"Design: {canvas.Components.Count} components, {canvas.Connections.Count} connections, {blocked} blocked"),
            Invariant($"Unsaved changes: {(main.FileOperations.HasUnsavedChanges ? "yes" : "no")}"),
            Invariant($"Workspace: {main.WorkspaceSwitch.Current}"),
        };
    }

    private (IReadOnlyList<string> Lines, bool Truncated) LogTail()
    {
        if (_console == null)
            return (Array.Empty<string>(), false);
        var entries = _console.Entries.ToList();
        var tail = entries.TakeLast(FeedbackLimits.MaxLogLines).ToList();
        var truncated = entries.Count > tail.Count;
        var lines = new List<string>(tail.Count);
        foreach (var entry in tail)
        {
            var message = _redactor.Redact(entry.Message.ReplaceLineEndings(" "));
            if (message.Length > FeedbackLimits.MaxLogLineCharacters)
            {
                message = message[..FeedbackLimits.MaxLogLineCharacters] + "…";
                truncated = true;
            }
            lines.Add(Invariant($"{entry.TimeStamp.ToUniversalTime():HH:mm:ss} {Level(entry.Level)} {message}"));
        }
        return (lines, truncated);
    }

    private static string Level(LogLevel level) => level.ToString().ToUpperInvariant();

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
