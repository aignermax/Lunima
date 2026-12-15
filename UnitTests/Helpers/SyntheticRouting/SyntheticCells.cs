using CAP_Core.Components.Core;

namespace UnitTests.Helpers.SyntheticRouting;

/// <summary>
/// Generic linear Demo PDK cells the synthetic routing fixtures are built from: a
/// Mach-Zehnder interferometer and two solid blocks, a fed coupler and a coupler with a tap. Each
/// method places one cell's parts relative to (x, y) and wires them; the caller routes and
/// groups. All offsets keep the internal wires short and inside the cell's footprint.
/// </summary>
internal static class SyntheticCells
{
    public const string Straight = "Straight Waveguide 100µm";
    public const string Splitter = "1x2 MMI Splitter";
    public const string Coupler = "2x2 MMI Coupler";

    /// <summary>Footprint height (µm) of <see cref="Mzi"/>, from y - 15 to y + 70.</summary>
    public const double MziHeight = 85;

    /// <summary>Footprint width (µm) of <see cref="Mzi"/>.</summary>
    public const double MziWidth = 720;

    /// <summary>Footprint of <see cref="FeedCoupler"/> and <see cref="CouplerTap"/>: 370 x 60 µm.</summary>
    public const double BlockWidth = 370;

    /// <summary>Footprint height (µm) of <see cref="FeedCoupler"/> and <see cref="CouplerTap"/>.</summary>
    public const double BlockHeight = 60;

    /// <summary>
    /// Mach-Zehnder interferometer: feed waveguide, 1x2 splitter, two straight arms and a 2x2
    /// recombining coupler. Input <c>feed.a0</c> (y + 27.5) west; outputs <c>comb.out1</c> /
    /// <c>comb.out2</c> (y + 27.5 / y + 35.5) east at x + 720.
    /// </summary>
    public static MziParts Mzi(SyntheticCanvas c, string id, double x, double y)
    {
        var feed = c.Place(Straight, $"{id}_feed", x, y + 22.5);
        var split = c.Place(Splitter, $"{id}_split", x + 130, y);
        var upper = c.Place(Straight, $"{id}_arm1", x + 290, y - 15);
        var lower = c.Place(Straight, $"{id}_arm2", x + 290, y + 60);
        var comb = c.Place(Coupler, $"{id}_comb", x + 470, y + 1.5);
        c.Wire(feed, "b0", split, "in");
        c.Wire(split, "out1", upper, "a0");
        c.Wire(split, "out2", lower, "a0");
        c.Wire(upper, "b0", comb, "in1");
        c.Wire(lower, "b0", comb, "in2");
        return new MziParts(feed, split, upper, lower, comb);
    }

    /// <summary>
    /// Feed waveguide into a 2x2 coupler, a solid 370 x 60 µm block: input <c>feed.a0</c>
    /// (y + 26) west, outputs <c>coupler.out1</c> / <c>coupler.out2</c> (y + 26 / y + 34, an
    /// 8 µm pair) east at x + 370.
    /// </summary>
    public static (Component Feed, Component Coupler) FeedCoupler(SyntheticCanvas c, string id, double x, double y)
    {
        var feed = c.Place(Straight, $"{id}_feed", x, y + 21);
        var coupler = c.Place(Coupler, $"{id}_dc", x + 120, y);
        c.Wire(feed, "b0", coupler, "in1");
        return (feed, coupler);
    }

    /// <summary>
    /// 2x2 coupler with a tap waveguide on <c>out1</c>, a solid 370 x 60 µm block: inputs
    /// <c>coupler.in1</c> / <c>coupler.in2</c> (y + 26 / y + 34, an 8 µm pair) west at x.
    /// </summary>
    public static (Component Coupler, Component Tap) CouplerTap(SyntheticCanvas c, string id, double x, double y)
    {
        var coupler = c.Place(Coupler, $"{id}_dc", x, y);
        var tap = c.Place(Straight, $"{id}_tap", x + 270, y + 21);
        c.Wire(coupler, "out1", tap, "a0");
        return (coupler, tap);
    }

    /// <summary>The parts of one <see cref="Mzi"/> cell.</summary>
    internal sealed record MziParts(Component Feed, Component Split, Component Upper, Component Lower, Component Comb)
    {
        public IEnumerable<Component> All => new[] { Feed, Split, Upper, Lower, Comb };
    }
}
