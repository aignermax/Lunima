using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Scene;

/// <summary>
/// Guesses what a GDS layer that is not drawn as material is for, from the words foundries use in
/// layer names and descriptions. Only wording is read: a layer with no recognisable word stays
/// <see cref="OtherLayerCategory.Unassigned"/> rather than being given a meaning it may not have.
/// </summary>
public static class OtherLayerCategorizer
{
    private static readonly string[] OpeningWords = { "open" };
    private static readonly string[] MarkerWords =
        { "devrec", "floorplan", "outline", "label", "lbl", "recognition", "bounding", "text", "pinrec" };
    private static readonly string[] ShapingWords = { "etch", "slab", "trench", "rib", "shallow", "deep" };

    /// <summary>Returns the category for a layer called <paramref name="name"/>.</summary>
    public static OtherLayerCategory Categorize(string? name, string? description)
    {
        var words = Words(name).Concat(Words(description)).ToList();
        if (StartsAny(words, OpeningWords))
            return OtherLayerCategory.Opening;
        if (StartsAny(words, MarkerWords))
            return OtherLayerCategory.Marker;
        return StartsAny(words, ShapingWords) ? OtherLayerCategory.Shaping : OtherLayerCategory.Unassigned;
    }

    // Whole words, split at anything that is not a letter ("SLAB150" -> "slab", "PAD_OPEN" -> "pad", "open"),
    // so "DISTRIBUTION" does not count as a "rib" etch.
    private static IEnumerable<string> Words(string? text) =>
        Regex.Split((text ?? string.Empty).ToLowerInvariant(), "[^a-z]+").Where(word => word.Length > 0);

    private static bool StartsAny(List<string> words, string[] stems) =>
        words.Any(word => stems.Any(stem => word.StartsWith(stem, StringComparison.Ordinal)));
}
