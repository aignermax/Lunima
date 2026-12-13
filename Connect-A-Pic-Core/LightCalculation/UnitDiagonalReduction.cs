using System.Numerics;
using MathNet.Numerics.LinearAlgebra;

namespace CAP_Core.LightCalculation;

/// <summary>Exact substitution of unit-diagonal equations with one dependency, followed by pivoted LU.</summary>
internal static class UnitDiagonalReduction
{
    private const int DirectSolveSize = 256;
    private readonly record struct Substitution(int Node, int Predecessor, Complex Coefficient);

    internal static Matrix<Complex> Solve(Matrix<Complex> coefficients, Matrix<Complex> rightHandSide)
    {
        if (coefficients.RowCount <= DirectSolveSize) return coefficients.LU().Solve(rightHandSide);
        var rows = Enumerable.Range(0, coefficients.RowCount).Select(_ => new Dictionary<int, Complex>()).ToArray();
        var consumers = Enumerable.Range(0, coefficients.RowCount).Select(_ => new HashSet<int>()).ToArray();
        foreach (var (row, column, value) in coefficients.EnumerateIndexed(Zeros.AllowSkip))
        {
            if (value == Complex.Zero) continue;
            rows[row].Add(column, value);
            consumers[column].Add(row);
        }
        var rhs = rightHandSide.Clone();
        var substitutions = Reduce(rows, consumers, rhs);
        var eliminated = substitutions.Select(s => s.Node).ToHashSet();
        var remaining = Enumerable.Range(0, rows.Length).Where(node => !eliminated.Contains(node)).ToArray();
        var solution = SolveRemaining(rows, rhs, remaining);
        foreach (var step in substitutions.AsEnumerable().Reverse())
            for (var source = 0; source < rhs.ColumnCount; source++)
                solution[step.Node, source] = rhs[step.Node, source] - step.Coefficient * solution[step.Predecessor, source];
        return solution;
    }

    private static List<Substitution> Reduce(Dictionary<int, Complex>[] rows, HashSet<int>[] consumers,
        Matrix<Complex> rhs)
    {
        var pending = new Queue<int>(Enumerable.Range(0, rows.Length));
        var substitutions = new List<Substitution>();
        while (pending.TryDequeue(out var node))
        {
            // Unit pivots avoid dividing by small numbers; all other equations retain pivoted LU.
            if (rows[node].Count != 2 || !rows[node].TryGetValue(node, out var diagonal) || diagonal != Complex.One) continue;
            var dependency = rows[node].Single(p => p.Key != node);
            substitutions.Add(new(node, dependency.Key, dependency.Value));
            foreach (var target in consumers[node].Where(target => target != node).ToArray())
            {
                var factor = rows[target][node];
                rows[target].Remove(node);
                var updated = rows[target].GetValueOrDefault(dependency.Key) - factor * dependency.Value;
                if (updated == Complex.Zero)
                {
                    rows[target].Remove(dependency.Key);
                    consumers[dependency.Key].Remove(target);
                }
                else
                {
                    rows[target][dependency.Key] = updated;
                    consumers[dependency.Key].Add(target);
                }
                for (var source = 0; source < rhs.ColumnCount; source++) rhs[target, source] -= factor * rhs[node, source];
                pending.Enqueue(target);
            }
            consumers[dependency.Key].Remove(node);
            consumers[node].Clear();
            rows[node].Clear();
        }
        return substitutions;
    }

    private static Matrix<Complex> SolveRemaining(Dictionary<int, Complex>[] rows, Matrix<Complex> rhs, int[] remaining)
    {
        var local = remaining.Select((node, index) => (node, index)).ToDictionary(p => p.node, p => p.index);
        var reduced = Matrix<Complex>.Build.Dense(remaining.Length, remaining.Length);
        var reducedRhs = Matrix<Complex>.Build.Dense(remaining.Length, rhs.ColumnCount);
        for (var row = 0; row < remaining.Length; row++)
        {
            foreach (var (column, value) in rows[remaining[row]]) reduced[row, local[column]] = value;
            reducedRhs.SetRow(row, rhs.Row(remaining[row]));
        }
        var solved = reduced.LU().Solve(reducedRhs);
        var solution = Matrix<Complex>.Build.Dense(rows.Length, rhs.ColumnCount);
        for (var row = 0; row < remaining.Length; row++) solution.SetRow(remaining[row], solved.Row(row));
        return solution;
    }
}
