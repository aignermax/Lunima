using System.Numerics;
using MathNet.Numerics.LinearAlgebra;

namespace CAP_Core.LightCalculation;

/// <summary>
/// Largest round-trip gain (spectral radius) over the feedback loops of a single-hop matrix.
/// Feed-forward parts have no loops and contribute nothing, so only the strongly connected
/// components of the transfer graph are examined. Each loop block's spectral radius is taken
/// from Gelfand's formula ρ = lim ‖Bᵏ‖^(1/k), evaluated with k = 2⁴⁰ by normalized repeated
/// squaring: no eigen-solver (degenerate blocks are handled) and an overestimate of at most
/// ln(cond)/2⁴⁰, far below any physical round-trip gain difference.
/// </summary>
internal static class LoopGainEstimator
{
    private const int Squarings = 40;

    /// <summary>Spectral radius of the matrix's loop part; 0 for a loop-free (feed-forward) circuit.</summary>
    internal static double LargestLoopGain(Matrix<Complex> m)
    {
        double largest = 0;
        foreach (var component in StronglyConnectedComponents(m))
        {
            if (component.Count == 1 && m[component[0], component[0]] == Complex.Zero)
                continue;
            largest = Math.Max(largest, SpectralRadius(Block(m, component)));
        }
        return largest;
    }

    private static Matrix<Complex> Block(Matrix<Complex> m, IReadOnlyList<int> indices)
    {
        var block = Matrix<Complex>.Build.Dense(indices.Count, indices.Count);
        for (int r = 0; r < indices.Count; r++)
            for (int c = 0; c < indices.Count; c++)
                block[r, c] = m[indices[r], indices[c]];
        return block;
    }

    private static double SpectralRadius(Matrix<Complex> block)
    {
        double norm = block.FrobeniusNorm();
        if (norm == 0) return 0;
        var power = block.Divide(norm);
        double logScale = Math.Log(norm); // block^(2^j) = power · exp(logScale)
        for (int j = 1; j <= Squarings; j++)
        {
            power = power.Multiply(power);
            norm = power.FrobeniusNorm();
            if (norm == 0) return 0;
            power = power.Divide(norm);
            logScale = 2 * logScale + Math.Log(norm);
        }
        return Math.Exp(logScale / Math.Pow(2, Squarings));
    }

    /// <summary>Tarjan's algorithm (iterative) over edges in → out where M[out, in] ≠ 0.</summary>
    private static List<List<int>> StronglyConnectedComponents(Matrix<Complex> m)
    {
        int n = m.RowCount;
        var successors = new List<int>[n];
        for (int i = 0; i < n; i++) successors[i] = new List<int>();
        foreach (var (row, col, value) in m.EnumerateIndexed(Zeros.AllowSkip))
            if (value != Complex.Zero) successors[col].Add(row);

        var index = new int[n];
        var low = new int[n];
        var onStack = new bool[n];
        Array.Fill(index, -1);
        var stack = new Stack<int>();
        var result = new List<List<int>>();
        int counter = 0;
        var work = new Stack<(int Node, int Next)>();
        for (int start = 0; start < n; start++)
        {
            if (index[start] >= 0) continue;
            work.Push((start, 0));
            while (work.Count > 0)
            {
                var (node, next) = work.Pop();
                if (next == 0)
                {
                    index[node] = low[node] = counter++;
                    stack.Push(node);
                    onStack[node] = true;
                }
                if (next < successors[node].Count)
                {
                    work.Push((node, next + 1));
                    int succ = successors[node][next];
                    if (index[succ] < 0) work.Push((succ, 0));
                    else if (onStack[succ]) low[node] = Math.Min(low[node], index[succ]);
                    continue;
                }
                if (low[node] == index[node])
                {
                    var component = new List<int>();
                    int member;
                    do { member = stack.Pop(); onStack[member] = false; component.Add(member); }
                    while (member != node);
                    result.Add(component);
                }
                if (work.Count > 0)
                {
                    var parent = work.Peek().Node;
                    low[parent] = Math.Min(low[parent], low[node]);
                }
            }
        }
        return result;
    }
}
