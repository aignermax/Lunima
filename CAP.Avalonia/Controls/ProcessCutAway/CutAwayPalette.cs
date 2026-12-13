using System;
using Avalonia.Media;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>
/// Material colours of the cut-away. Colours follow what the material is, so a silicon-nitride
/// core looks different from a silicon one in every process. Values are data colours of this
/// drawing, like a plot palette, not UI chrome; the chrome uses the design-system brushes.
/// </summary>
public static class CutAwayPalette
{
    private const byte GlassAlpha = 0x70;
    private const double TopLighten = 0.20;
    private const double SideDarken = 0.30;

    private static readonly Color Silicon = Color.FromUInt32(0xFF8FA7C9);
    private static readonly Color Nitride = Color.FromUInt32(0xFF3FC1A6);
    private static readonly Color IndiumPhosphide = Color.FromUInt32(0xFFA27FE0);
    private static readonly Color LithiumNiobate = Color.FromUInt32(0xFFE0A84F);
    private static readonly Color Polymer = Color.FromUInt32(0xFFE07FB0);
    private static readonly Color UnknownCore = Color.FromUInt32(0xFF5B8CFF);
    private static readonly Color Oxide = Color.FromUInt32(0xFF2F6584);
    private static readonly Color Wafer = Color.FromUInt32(0xFF3A4150);
    private static readonly Color HeaterMetal = Color.FromUInt32(0xFFD9824A);
    private static readonly Color RoutingMetal = Color.FromUInt32(0xFFC3CAD4);
    private static readonly Color TrenchFloor = Color.FromUInt32(0xFF151A22);
    private static readonly Color KeepOutTint = Color.FromUInt32(0x55F2676E);

    /// <summary>Hatch lines of schematic parts.</summary>
    public static readonly Color Hatch = Color.FromUInt32(0x38FFFFFF);

    /// <summary>Centre of the guided-light glow.</summary>
    public static readonly Color GlowCenter = Color.FromUInt32(0xF2F2FFFF);

    /// <summary>Rim of the guided-light glow.</summary>
    public static readonly Color GlowRim = Color.FromUInt32(0x0038C6D4);

    /// <summary>Fill of the zone a bend must not enter.</summary>
    public static readonly Color ForbiddenFill = Color.FromUInt32(0x40F2676E);

    /// <summary>Hatch of the zone a bend must not enter.</summary>
    public static readonly Color ForbiddenHatch = Color.FromUInt32(0x30F2676E);

    /// <summary>Hover wash over a part.</summary>
    public static readonly Color HoverWash = Color.FromUInt32(0x26FFFFFF);

    /// <summary>Outline of a hovered part.</summary>
    public static readonly Color HoverOutline = Color.FromUInt32(0xB3FFFFFF);

    /// <summary>The fill of <paramref name="paint"/> on a <paramref name="face"/>.</summary>
    public static Color Fill(CutAwayPaint paint, CutAwayFaceKind face, string? coreMaterial, string? claddingMaterial)
    {
        var color = paint switch
        {
            CutAwayPaint.Substrate => Wafer,
            CutAwayPaint.Cladding => Material(claddingMaterial, Oxide),
            CutAwayPaint.Glass => WithAlpha(Lighten(Material(claddingMaterial, Oxide), 0.25), GlassAlpha),
            CutAwayPaint.Core => Material(coreMaterial, UnknownCore),
            CutAwayPaint.Trench => TrenchFloor,
            CutAwayPaint.CladdingBand => WithAlpha(Lighten(Material(claddingMaterial, Oxide), 0.35), GlassAlpha),
            CutAwayPaint.KeepOut => KeepOutTint,
            CutAwayPaint.Heater => HeaterMetal,
            _ => RoutingMetal,
        };
        return face switch
        {
            CutAwayFaceKind.Top => Lighten(color, TopLighten),
            CutAwayFaceKind.Side => Darken(color, SideDarken),
            _ => color,
        };
    }

    /// <summary>The colour of a material by name, or <paramref name="fallback"/> when unknown.</summary>
    public static Color Material(string? name, Color fallback)
    {
        var key = (name ?? string.Empty).Trim().ToLowerInvariant();
        if (key.Length == 0)
            return fallback;
        if (key.Contains("si3n4") || key == "sin" || key.Contains("nitride"))
            return Nitride;
        if (key.Contains("sio2") || key.Contains("oxide") || key.Contains("silica") || key.Contains("glass"))
            return Oxide;
        if (key.Contains("inp") || key.Contains("gaas"))
            return IndiumPhosphide;
        if (key.Contains("linbo") || key == "ln" || key == "tfln")
            return LithiumNiobate;
        if (key.Contains("polymer") || key.Contains("su8") || key.Contains("su-8"))
            return Polymer;
        return key == "si" || key.Contains("silicon") ? Silicon : fallback;
    }

    private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    private static Color Lighten(Color c, double amount) => Color.FromArgb(c.A,
        (byte)(c.R + (255 - c.R) * amount), (byte)(c.G + (255 - c.G) * amount), (byte)(c.B + (255 - c.B) * amount));

    private static Color Darken(Color c, double amount) => Color.FromArgb(c.A,
        (byte)(c.R * (1 - amount)), (byte)(c.G * (1 - amount)), (byte)(c.B * (1 - amount)));
}
