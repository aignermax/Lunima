namespace CAP_Core.Export.Contracts;

/// <summary>A package probe that did not finish: Python exists, but whether the package does is unknown.</summary>
/// <param name="PythonPath">The interpreter that was probed.</param>
/// <param name="ModuleName">The module the probe looked for.</param>
/// <param name="Timeout">The deadline the probe exceeded.</param>
public sealed record PythonProbeTimeout(string PythonPath, string ModuleName, TimeSpan Timeout)
{
    /// <summary>English diagnostic for logs and the headless agent CLI; the UI localizes from the fields.</summary>
    public string Message => FormattableString.Invariant(
        $"Python found at '{PythonPath}', but checking {ModuleName} timed out after {Timeout.TotalSeconds:g} s. Retry, or check this interpreter under Settings → Python Environments.");
}

/// <summary>Raised when a package probe exceeds its deadline; carries the structured <see cref="PythonProbeTimeout"/>.</summary>
public sealed class PythonProbeTimeoutException : TimeoutException
{
    /// <summary>Creates the exception for <paramref name="timeout"/>.</summary>
    public PythonProbeTimeoutException(PythonProbeTimeout timeout) : base(timeout.Message) => Timeout = timeout;

    /// <summary>What timed out, for localized display.</summary>
    public PythonProbeTimeout Timeout { get; }
}
