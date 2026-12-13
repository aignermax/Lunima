using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform;

namespace UnitTests.UI.Flows;

/// <summary>
/// Simulated fingers for headless flow tests. Avalonia.Headless only offers mouse helpers, so
/// this feeds <see cref="RawTouchEventArgs"/> into the window's platform input — the same path a
/// browser touch takes (TouchDevice, hit testing, implicit capture, PointerType.Touch).
/// </summary>
internal static class UiTouch
{
    // Both constructors are public at runtime but hidden from Avalonia's reference assemblies.
    private static readonly TouchDevice Device = (TouchDevice)Activator.CreateInstance(typeof(TouchDevice))!;
    private static readonly PropertyInfo InputProperty = typeof(ITopLevelImpl).GetProperty("Input",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    private static long _nextFingerId = 1000;
    private static ulong _timestamp = 1;

    /// <summary>A fresh finger id (Avalonia keys touch pointers by id while they are down).</summary>
    public static long NewFinger() => Interlocked.Increment(ref _nextFingerId);

    /// <summary>Puts a finger down at a window point.</summary>
    public static void Down(Window window, long finger, Point point) =>
        Send(window, RawPointerEventType.TouchBegin, finger, point);

    /// <summary>Moves a finger that is down.</summary>
    public static void Move(Window window, long finger, Point point) =>
        Send(window, RawPointerEventType.TouchUpdate, finger, point);

    /// <summary>Lifts a finger.</summary>
    public static void Up(Window window, long finger, Point point) =>
        Send(window, RawPointerEventType.TouchEnd, finger, point);

    /// <summary>One finger: down, a few moves along the line, up.</summary>
    public static void Drag(Window window, Point from, Point to, int steps = 6)
    {
        var finger = NewFinger();
        Down(window, finger, from);
        for (var i = 1; i <= steps; i++)
            Move(window, finger, Lerp(from, to, (double)i / steps));
        Up(window, finger, to);
    }

    /// <summary>One finger: down and up on the spot.</summary>
    public static void Tap(Window window, Point point)
    {
        var finger = NewFinger();
        Down(window, finger, point);
        Up(window, finger, point);
    }

    /// <summary>Linear interpolation between two window points.</summary>
    public static Point Lerp(Point a, Point b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static void Send(Window window, RawPointerEventType type, long finger, Point point)
    {
        var input = (Action<RawInputEventArgs>)InputProperty.GetValue(window.PlatformImpl!)!;
        _timestamp += type == RawPointerEventType.TouchBegin ? 1000UL : 16UL; // no accidental double taps
        var args = Activator.CreateInstance(typeof(RawTouchEventArgs),
            Device, _timestamp, (IInputRoot)window, type, point, RawInputModifiers.None, finger)!;
        input((RawInputEventArgs)args);
        UiInput.RunJobs();
    }
}
