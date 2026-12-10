namespace CAP.Avalonia.Services.DesktopIntegration.Registration;

/// <summary>Which app opens <c>lunima://</c> links and <c>.lun</c> files on this computer.</summary>
public enum ShellRegistrationState
{
    /// <summary>This copy of Lunima opens them.</summary>
    ThisCopy,

    /// <summary>Another installed copy opens them (left alone unless the user asks).</summary>
    OtherCopy,

    /// <summary>Nothing opens them, or the registered app no longer exists.</summary>
    NotRegistered,

    /// <summary>The system reads them from the installed app itself (the macOS app bundle).</summary>
    ManagedBySystem,

    /// <summary>Not available here (the web app, a development run through <c>dotnet</c>).</summary>
    Unsupported,
}

/// <summary>The registration state, the registered program, and what went wrong if anything.</summary>
/// <param name="State">Who opens links and files.</param>
/// <param name="Handler">The registered program, when known.</param>
/// <param name="Problem">Why registering did not fully succeed; <c>null</c> when it did.</param>
public sealed record ShellRegistrationStatus(ShellRegistrationState State, string? Handler = null, string? Problem = null);

/// <summary>
/// Makes this copy of Lunima the app that opens <c>lunima://</c> links (from "Open in Lunima Desktop"
/// in the web app) and <c>.lun</c> files, for the current user.
/// </summary>
public interface IShellRegistration
{
    /// <summary>Reads the current registration.</summary>
    Task<ShellRegistrationStatus> QueryAsync(CancellationToken cancellationToken = default);

    /// <summary>Registers this copy, replacing whatever was registered for this user.</summary>
    Task<ShellRegistrationStatus> RegisterAsync(CancellationToken cancellationToken = default);

}

/// <summary>Registration steps shared by every system.</summary>
public static class ShellRegistrationExtensions
{
    /// <summary>
    /// Registers this copy only when nothing usable is registered, so a portable copy never takes
    /// links away from an installed one.
    /// </summary>
    public static async Task<ShellRegistrationStatus> RegisterIfUnclaimedAsync(this IShellRegistration registration,
        CancellationToken cancellationToken = default)
    {
        var status = await registration.QueryAsync(cancellationToken).ConfigureAwait(false);
        return status.State == ShellRegistrationState.NotRegistered
            ? await registration.RegisterAsync(cancellationToken).ConfigureAwait(false)
            : status;
    }
}
