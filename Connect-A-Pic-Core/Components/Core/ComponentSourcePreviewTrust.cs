using System.Runtime.CompilerServices;

namespace CAP_Core.Components.Core;

/// <summary>Session-only authorization for automatic execution of an exact source snapshot.</summary>
public static class ComponentSourcePreviewTrust
{
    // Reference identity prevents file contents or record copies from carrying authorization.
    private static readonly ConditionalWeakTable<ComponentSource, object> Authorized = new();

    /// <summary>Allows previews after an authorized source write has passed editor validation.</summary>
    public static void Authorize(ComponentSource source) => Authorized.GetValue(source, _ => new object());

    /// <summary>Returns false for deserialized or copied snapshots, regardless of equal contents.</summary>
    public static bool IsAuthorized(ComponentSource source) => Authorized.TryGetValue(source, out _);
}
