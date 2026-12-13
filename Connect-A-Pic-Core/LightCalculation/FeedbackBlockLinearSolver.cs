using System.Numerics;
using MathNet.Numerics.LinearAlgebra;

namespace CAP_Core.LightCalculation;

/// <summary>Exact block substitution with pivoted LU inside every strongly connected feedback block.</summary>
internal static class FeedbackBlockLinearSolver
{
    private const int DirectSolveSize = 256;

    internal static Matrix<Complex> Solve(Matrix<Complex> coefficients, Matrix<Complex> rightHandSide)
    {
        if (coefficients.RowCount <= DirectSolveSize) return coefficients.LU().Solve(rightHandSide);
        var incoming = Enumerable.Range(0, coefficients.RowCount)
            .Select(_ => new List<(int Column, Complex Value)>()).ToArray();
        var outgoing = Enumerable.Range(0, coefficients.RowCount).Select(_ => new List<int>()).ToArray();
        foreach (var (row, column, value) in coefficients.EnumerateIndexed(Zeros.AllowSkip))
        {
            if (value == Complex.Zero) continue;
            incoming[row].Add((column, value));
            outgoing[column].Add(row);
        }
        var blocks = OrderedBlocks(outgoing, incoming);
        if (blocks.Count == 1) return UnitDiagonalReduction.Solve(coefficients, rightHandSide);
        var solution = Matrix<Complex>.Build.Dense(coefficients.RowCount, rightHandSide.ColumnCount);
        foreach (var block in blocks) SolveBlock(block, incoming, rightHandSide, solution);
        return solution;
    }

    private static void SolveBlock(int[] block, List<(int Column, Complex Value)>[] incoming,
        Matrix<Complex> rightHandSide, Matrix<Complex> solution)
    {
        var local = block.Select((node, index) => (node, index)).ToDictionary(p => p.node, p => p.index);
        var coefficients = Matrix<Complex>.Build.Sparse(block.Length, block.Length);
        var rhs = Matrix<Complex>.Build.Dense(block.Length, rightHandSide.ColumnCount);
        for (var row = 0; row < block.Length; row++)
        {
            rhs.SetRow(row, rightHandSide.Row(block[row]));
            foreach (var (column, value) in incoming[block[row]])
            {
                if (local.TryGetValue(column, out var localColumn)) coefficients[row, localColumn] = value;
                else
                    for (var source = 0; source < rhs.ColumnCount; source++)
                        rhs[row, source] -= value * solution[column, source];
            }
        }
        // Every feedback edge stays inside its block; substitution only crosses the acyclic block graph.
        var solved = UnitDiagonalReduction.Solve(coefficients, rhs);
        for (var row = 0; row < block.Length; row++) solution.SetRow(block[row], solved.Row(row));
    }

    private static List<int[]> OrderedBlocks(List<int>[] outgoing, List<(int Column, Complex Value)>[] incoming)
    {
        var visited = new bool[outgoing.Length];
        var finished = new List<int>(outgoing.Length);
        for (var start = 0; start < outgoing.Length; start++)
            if (!visited[start]) FinishDepthFirst(start, outgoing, visited, finished);
        Array.Clear(visited);
        var blocks = new List<int[]>();
        foreach (var start in finished.AsEnumerable().Reverse())
        {
            if (visited[start]) continue;
            var members = new List<int>();
            var pending = new Stack<int>();
            pending.Push(start);
            visited[start] = true;
            while (pending.TryPop(out var node))
            {
                members.Add(node);
                foreach (var (predecessor, _) in incoming[node])
                {
                    if (visited[predecessor]) continue;
                    visited[predecessor] = true;
                    pending.Push(predecessor);
                }
            }
            blocks.Add(members.ToArray());
        }
        return blocks;
    }

    private static void FinishDepthFirst(int start, List<int>[] outgoing, bool[] visited, List<int> finished)
    {
        var pending = new Stack<(int Node, int Next)>();
        pending.Push((start, 0));
        visited[start] = true;
        while (pending.TryPop(out var frame))
        {
            if (frame.Next == outgoing[frame.Node].Count)
            {
                finished.Add(frame.Node);
                continue;
            }
            pending.Push((frame.Node, frame.Next + 1));
            var next = outgoing[frame.Node][frame.Next];
            if (visited[next]) continue;
            visited[next] = true;
            pending.Push((next, 0));
        }
    }
}
