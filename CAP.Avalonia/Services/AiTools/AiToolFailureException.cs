namespace CAP.Avalonia.Services.AiTools;

/// <summary>
/// Thrown by an assistant tool (or the <see cref="IAiGridService"/> behind it) when the
/// requested action could not be carried out. The message is the reason, written for the
/// agent so it can correct its next call. Callers turn it into an error result: an MCP tool
/// error (<c>isError: true</c>) on the agent bridge, an <c>is_error</c> tool result in the
/// in-app assistant. Successful calls return text and are never classified by their wording.
/// </summary>
public sealed class AiToolFailureException : Exception
{
    /// <summary>Creates the failure with a human-readable <paramref name="reason"/>.</summary>
    public AiToolFailureException(string reason) : base(reason) { }

    /// <summary>Creates the failure with a <paramref name="reason"/> and the exception that caused it.</summary>
    public AiToolFailureException(string reason, Exception cause) : base(reason, cause) { }
}
