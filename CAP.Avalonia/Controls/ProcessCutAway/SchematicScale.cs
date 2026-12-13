using System;

namespace CAP.Avalonia.Controls.ProcessCutAway;

/// <summary>
/// The cut-away's compressed scale. A 0.3 µm core under 10 µm metal would vanish at true scale,
/// so sizes map logarithmically to pixels: bigger stays bigger, every part stays visible, and the
/// exact numbers are always printed beside the drawing. Each mapping has an exact inverse, so a
/// dragged handle converts back to the value it shows.
/// </summary>
public static class SchematicScale
{
    private const double ThicknessBasePx = 14;
    private const double ThicknessGainPx = 22;
    private const double ThicknessKneeNm = 100;
    private const double WidthGainPx = 52;
    private const double WidthKneeUm = 0.5;

    /// <summary>Height of an undeclared core thickness.</summary>
    public const double UndeclaredThicknessPx = 40;

    /// <summary>Width of an undeclared waveguide width.</summary>
    public const double UndeclaredWidthPx = 48;

    /// <summary>Pixels for a core thickness in nm.</summary>
    public static double ThicknessPx(double nm) =>
        ThicknessBasePx + ThicknessGainPx * Math.Log(1 + Math.Max(0, nm) / ThicknessKneeNm);

    /// <summary>The core thickness in nm drawn as <paramref name="px"/> pixels.</summary>
    public static double ThicknessNm(double px) =>
        ThicknessKneeNm * (Math.Exp((Math.Max(ThicknessBasePx, px) - ThicknessBasePx) / ThicknessGainPx) - 1);

    /// <summary>Pixels for a width in µm.</summary>
    public static double WidthPx(double um) => WidthGainPx * Math.Log(1 + Math.Max(0, um) / WidthKneeUm);

    /// <summary>The width in µm drawn as <paramref name="px"/> pixels.</summary>
    public static double WidthUm(double px) => WidthKneeUm * (Math.Exp(Math.Max(0, px) / WidthGainPx) - 1);
}
