using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CAP.Avalonia.Services.DesktopIntegration.Registration;
using Microsoft.Win32;

namespace CAP.Avalonia.Services.DesktopIntegration;

/// <summary>
/// Registers a copy of Lunima for the current user (<c>HKCU\Software\Classes</c>), as a portable
/// download needs; the MSI writes the same keys machine-wide. The merged <c>HKEY_CLASSES_ROOT</c>
/// view tells who opens links now, whichever of the two wrote it.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsShellRegistration : IShellRegistration
{
    private const string ClassesKey = @"Software\Classes";
    private const int AssociationsChanged = 0x08000000;
    private const int IdList = 0;

    private readonly string _executable;

    /// <summary>Registers <paramref name="executable"/>.</summary>
    public WindowsShellRegistration(string executable) => _executable = executable;

    /// <inheritdoc/>
    public Task<ShellRegistrationStatus> QueryAsync(CancellationToken cancellationToken = default)
    {
        using var key = Registry.ClassesRoot.OpenSubKey(WindowsClassesPlan.SchemeCommandKey);
        var registered = HandlerCommand.ExecutableOfWindowsCommand(key?.GetValue(null) as string);
        var state = HandlerCommand.Classify(registered, _executable, File.Exists);
        return Task.FromResult(new ShellRegistrationStatus(state, registered));
    }

    /// <inheritdoc/>
    public Task<ShellRegistrationStatus> RegisterAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var classes = Registry.CurrentUser.CreateSubKey(ClassesKey);
            foreach (var value in WindowsClassesPlan.For(_executable))
            {
                using var key = classes.CreateSubKey(value.Key);
                key.SetValue(value.Name ?? string.Empty, value.Data);
            }
            SHChangeNotify(AssociationsChanged, IdList, IntPtr.Zero, IntPtr.Zero);
            return Task.FromResult(new ShellRegistrationStatus(ShellRegistrationState.ThisCopy, _executable));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return Task.FromResult(new ShellRegistrationStatus(ShellRegistrationState.NotRegistered, null, ex.Message));
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
}
