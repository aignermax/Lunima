namespace CAP.Avalonia.Services;

/// <summary>
/// Maps stored learning-path chapter numbers onto the current three-chapter path
/// (1 Tutorial, 2 Chiplets, 3 Manufacturing). Preferences written before the
/// numbering marker existed use the earlier seven-chapter path, whose chapters 2–5
/// were retired; chapter 6 (chiplets) and 7 (manufacturing) moved to 2 and 3.
/// </summary>
public static class LearningChapterNumbering
{
    /// <summary>Marker value of preferences that use the current numbering.</summary>
    public const int CurrentVersion = 2;

    /// <summary>Number of chapters on the current learning path.</summary>
    public const int ChapterCount = 3;

    private const int LegacyChiplets = 6;
    private const int LegacyManufacturing = 7;

    /// <summary>
    /// Completed chapters in current numbering. Legacy chapters that no longer exist are
    /// dropped; out-of-range numbers are ignored.
    /// </summary>
    /// <param name="stored">Chapter numbers as stored.</param>
    /// <param name="version">Numbering marker stored with them (0 = legacy).</param>
    public static IReadOnlyList<int> Completed(IEnumerable<int>? stored, int version) =>
        (stored ?? Enumerable.Empty<int>())
            .Select(number => version >= CurrentVersion ? number : MapLegacyCompleted(number))
            .Where(IsValid)
            .Distinct()
            .Order()
            .ToArray();

    /// <summary>
    /// Last opened chapter in current numbering. A legacy chapter that was retired resumes
    /// at the chiplets chapter, the next one the user has not finished.
    /// </summary>
    /// <param name="stored">Chapter number as stored.</param>
    /// <param name="version">Numbering marker stored with it (0 = legacy).</param>
    public static int Last(int stored, int version)
    {
        if (version >= CurrentVersion)
            return Math.Clamp(stored, 1, ChapterCount);
        return stored switch
        {
            <= 1 => 1,
            LegacyManufacturing => 3,
            > LegacyManufacturing => 1,
            _ => 2,
        };
    }

    /// <summary>True for a chapter number of the current path.</summary>
    public static bool IsValid(int number) => number is >= 1 and <= ChapterCount;

    private static int MapLegacyCompleted(int number) => number switch
    {
        1 => 1,
        LegacyChiplets => 2,
        LegacyManufacturing => 3,
        _ => 0,
    };
}
