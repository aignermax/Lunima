using System.Runtime.InteropServices;

namespace CAP.Avalonia.Services.DesktopIntegration;

/// <summary>
/// Windows lets only the process the user just interacted with bring a window to the front. A start
/// that forwards its link to the running instance passes that right on, so the open window comes up
/// instead of only flashing in the taskbar. Other systems need nothing.
/// </summary>
public static class WindowsForeground
{
    private const int AnyProcess = -1;

    /// <summary>Allows the running instance to take the foreground; does nothing off Windows.</summary>
    public static void AllowAnyProcess()
    {
        if (OperatingSystem.IsWindows())
            AllowSetForegroundWindow(AnyProcess);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
