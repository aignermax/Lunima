using System;

namespace CAP_Core.DesignText;

/// <summary>
/// A problem found in the design text. The message is a localization key plus format
/// arguments so the editor can show it in the user's language.
/// </summary>
/// <param name="Line">1-based line the problem refers to; 0 when it has no line.</param>
/// <param name="MessageKey">Localization key of the message (DesignText.Error.*).</param>
/// <param name="Args">Format arguments of the message.</param>
/// <param name="IsError">True for an error that blocks applying; false for a warning.</param>
public sealed record DesignTextDiagnostic(int Line, string MessageKey, object[] Args, bool IsError = true)
{
    /// <summary>Creates an error diagnostic.</summary>
    public static DesignTextDiagnostic Error(int line, string key, params object[] args) => new(line, key, args);

    /// <summary>Creates a warning diagnostic.</summary>
    public static DesignTextDiagnostic Warning(int line, string key, params object[] args) => new(line, key, args, IsError: false);

    /// <summary>Formats the message with an already translated template (falls back to the key).</summary>
    public string Format(string? template) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, template ?? MessageKey, Args ?? Array.Empty<object>());
}

/// <summary>Localization keys of the design-text diagnostics.</summary>
public static class DesignTextMessages
{
    /// <summary>The text names a format version this build cannot read; arg 0 = version found, arg 1 = version read.</summary>
    public const string UnsupportedVersion = "DesignText.Error.UnsupportedVersion";
    /// <summary>A top-level key is written twice; arg 0 = key.</summary>
    public const string DuplicateKey = "DesignText.Error.DuplicateKey";
    /// <summary>YAML syntax error; arg 0 = parser message.</summary>
    public const string Syntax = "DesignText.Error.Syntax";
    /// <summary>Unknown top-level or entry key; arg 0 = key.</summary>
    public const string UnknownKey = "DesignText.Error.UnknownKey";
    /// <summary>Wrong node shape; arg 0 = what was expected.</summary>
    public const string Expected = "DesignText.Error.Expected";
    /// <summary>Not a number; arg 0 = field, arg 1 = text.</summary>
    public const string NotANumber = "DesignText.Error.NotANumber";
    /// <summary>Missing required field; arg 0 = field, arg 1 = owner.</summary>
    public const string Missing = "DesignText.Error.Missing";
    /// <summary>A name or key written twice in the same section; arg 0 = name.</summary>
    public const string DuplicateInstance = "DesignText.Error.DuplicateInstance";
    /// <summary>Placement without instance; arg 0 = name.</summary>
    public const string PlacementWithoutInstance = "DesignText.Error.PlacementWithoutInstance";
    /// <summary>Port reference is not "instance,port"; arg 0 = text.</summary>
    public const string BadPort = "DesignText.Error.BadPort";
    /// <summary>Connection names an unknown instance; arg 0 = name.</summary>
    public const string UnknownInstance = "DesignText.Error.UnknownInstance";
    /// <summary>Port used by two connections; arg 0 = port.</summary>
    public const string PortUsedTwice = "DesignText.Error.PortUsedTwice";
    /// <summary>Settings key is not slider_N; arg 0 = key.</summary>
    public const string BadSetting = "DesignText.Error.BadSetting";
    /// <summary>Bend radius not positive; arg 0 = value.</summary>
    public const string BadBendRadius = "DesignText.Error.BadBendRadius";
    /// <summary>Component type changed on an existing instance; arg 0 = name.</summary>
    public const string ComponentChanged = "DesignText.Error.ComponentChanged";
    /// <summary>Frozen-route geometry edited; arg 0 = connection.</summary>
    public const string FrozenEdited = "DesignText.Error.FrozenEdited";
    /// <summary>Unknown template; arg 0 = component, arg 1 = pdk.</summary>
    public const string UnknownTemplate = "DesignText.Error.UnknownTemplate";
    /// <summary>Unknown pin; arg 0 = port.</summary>
    public const string UnknownPin = "DesignText.Error.UnknownPin";
    /// <summary>Rotation not a quarter turn; arg 0 = value.</summary>
    public const string BadRotation = "DesignText.Error.BadRotation";
    /// <summary>Unknown slider; arg 0 = instance, arg 1 = slider number.</summary>
    public const string UnknownSlider = "DesignText.Error.UnknownSlider";
    /// <summary>Slider out of range; args: instance, value, min, max.</summary>
    public const string SliderRange = "DesignText.Error.SliderRange";
    /// <summary>Instance is locked; arg 0 = name.</summary>
    public const string Locked = "DesignText.Error.Locked";
    /// <summary>Placement refused by the process rules; arg 0 = name, arg 1 = reason.</summary>
    public const string PlacementRefused = "DesignText.Error.PlacementRefused";
    /// <summary>No room at the given position; arg 0 = name.</summary>
    public const string NoRoom = "DesignText.Error.NoRoom";
    /// <summary>A step failed while applying and everything was rolled back; arg 0 = reason.</summary>
    public const string ApplyFailed = "DesignText.Error.ApplyFailed";
    /// <summary>Adding parts at a multi-die root is not possible.</summary>
    public const string AssemblyRoot = "DesignText.Error.AssemblyRoot";
    /// <summary>Warning: an edit did not take effect; arg 0 = instance or connection.</summary>
    public const string NotApplied = "DesignText.Warning.NotApplied";
    /// <summary>Warning: design-check finding after applying; arg 0 = description.</summary>
    public const string DesignCheck = "DesignText.Warning.DesignCheck";
}
