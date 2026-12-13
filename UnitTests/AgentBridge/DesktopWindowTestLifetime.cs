using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace UnitTests.AgentBridge;

internal static class DesktopWindowTestLifetime
{
    internal static ClassicDesktopStyleApplicationLifetime Start()
    {
        var lifetime = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // The shared headless host is already initialized without a desktop lifetime.
        // Use Avalonia's own window tracking without restarting its shared dispatcher.
        typeof(ClassicDesktopStyleApplicationLifetime)
            .GetMethod("SubscribeGlobalEvents", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(lifetime, null);
        return lifetime;
    }
}
