using System.Text.RegularExpressions;

namespace UnitTests.Scope;

/// <summary>
/// Finds terms of the retired optical-logic feature set in text. A word boundary in a term
/// (a space, or a capital letter in a camel-case term) also matches a hyphen, an underscore
/// or nothing, so "truth table" catches "TruthTable" and "truth-table", and "LogicNetwork"
/// catches "logic network"; matching ignores case.
/// </summary>
public static class ForbiddenTermScanner
{
    /// <summary>Terms that must not appear in production source, translations or shipped examples.</summary>
    public static IReadOnlyList<string> Terms { get; } = new[]
    {
        "Make gate", "truth table", "optical RAM", "saturable absorber",
        "optical transistor", "IsaPlayground", "LogicNetwork",
        "logic gate", "half adder", "full adder", "optical logic", "photonic logic", "photonic CPU",
        // The same claims in the other languages the app and the landing page ship in.
        "Logikgatter", "Wahrheitstabelle", "optische Logik", "Halbaddierer", "Volladdierer",
        "puerta lógica", "tabla de verdad", "lógica óptica", "semisumador", "sumador completo",
        "論理ゲート", "真理値表", "光論理", "半加算器", "全加算器",
        "逻辑门", "真值表", "光逻辑", "光学逻辑", "半加器", "全加器",
    };

    private static readonly IReadOnlyList<(string Term, Regex Pattern)> Patterns =
        Terms.Select(term => (term, ToPattern(term))).ToList();

    /// <summary>One occurrence of a forbidden term.</summary>
    /// <param name="Source">Where the text came from (a repository-relative path).</param>
    /// <param name="Line">1-based line number.</param>
    /// <param name="Term">The forbidden term that matched.</param>
    public sealed record Hit(string Source, int Line, string Term)
    {
        /// <inheritdoc />
        public override string ToString() => $"{Source}:{Line}: '{Term}'";
    }

    /// <summary>Every forbidden term in <paramref name="text"/>, line by line.</summary>
    /// <param name="text">The text to scan.</param>
    /// <param name="source">Name reported for hits.</param>
    public static IReadOnlyList<Hit> Scan(string text, string source)
    {
        var hits = new List<Hit>();
        var lines = text.Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            foreach (var (term, pattern) in Patterns)
            {
                if (pattern.IsMatch(lines[index]))
                    hits.Add(new Hit(source, index + 1, term));
            }
        }
        return hits;
    }

    private static Regex ToPattern(string term)
    {
        var words = Regex.Split(term, @" |(?<=[a-z])(?=[A-Z])").Select(Regex.Escape);
        return new Regex(string.Join(@"[\s_-]?", words), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
