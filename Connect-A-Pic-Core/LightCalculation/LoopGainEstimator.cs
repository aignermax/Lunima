using System.Numerics;

namespace CAP_Core.LightCalculation;

/// <summary>
/// Graph helpers over the sparse single-hop transfer graph (edge in → out where
/// M[out, in] ≠ 0) and a spectral-radius estimate for one feedback loop (strongly
/// connected component). Everything works on the sparse entries: no dense copies of the
/// whole matrix, no eigen-solver.
/// </summary>
internal sealed class LoopGainEstimator
{
    private const int WarmUpSteps = 2048;
    private const int MeasureSteps = 4096;

    private readonly List<(int Row, int Col, Complex Value)> _entries = new();
    private readonly List<int>[] _successors;
    private readonly List<int>[] _predecessors;

    /// <summary>Indexes the non-zero entries of an n × n single-hop matrix.</summary>
    internal LoopGainEstimator(int size, IEnumerable<(int Row, int Col, Complex Value)> entries)
    {
        _successors = new List<int>[size];
        _predecessors = new List<int>[size];
        for (int i = 0; i < size; i++)
        {
            _successors[i] = new List<int>();
            _predecessors[i] = new List<int>();
        }
        foreach (var entry in entries)
        {
            if (entry.Value == Complex.Zero) continue;
            _entries.Add(entry);
            _successors[entry.Col].Add(entry.Row);
            _predecessors[entry.Row].Add(entry.Col);
        }
    }

    /// <summary>All indices reachable from <paramref name="starts"/> (inclusive), along or against the edges.</summary>
    internal HashSet<int> Reachable(IEnumerable<int> starts, bool forward)
    {
        var adjacency = forward ? _successors : _predecessors;
        var seen = new HashSet<int>(starts);
        var queue = new Queue<int>(seen);
        while (queue.Count > 0)
            foreach (var next in adjacency[queue.Dequeue()])
                if (seen.Add(next)) queue.Enqueue(next);
        return seen;
    }

    /// <summary>
    /// Strongly connected components that form a loop (more than one node, or a self-loop),
    /// by Tarjan's algorithm (iterative).
    /// </summary>
    internal List<List<int>> Loops()
    {
        int n = _successors.Length;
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
                if (next < _successors[node].Count)
                {
                    work.Push((node, next + 1));
                    int succ = _successors[node][next];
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
                    if (component.Count > 1 || _successors[node].Contains(node))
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

    /// <summary>Loops up to this many nodes get the exact dense estimate.</summary>
    internal const int DenseLimit = 128;

    /// <summary>
    /// Relative uncertainty of the sparse estimate for larger loops; within this band of 1
    /// the lasing verdict is undecidable (see <see cref="SpectralRadius"/>).
    /// </summary>
    internal const double SparseUncertainty = 1e-4;

    /// <summary>
    /// Spectral radius ρ of the loop block (per-hop growth factor of a circulating field).
    /// Loops of at most <see cref="DenseLimit"/> nodes: Gelfand's formula ρ = lim ‖Bᵏ‖^(1/k)
    /// with k = 2⁴⁰ by normalized repeated squaring of the dense block, exact to ~1e-12
    /// whatever the hop magnitudes or the ring's period. Larger loops: sparse power
    /// iteration, with ln ρ taken as the least-squares slope of the cumulative log-norms
    /// over 4096 steps after a 2048-step warm-up; this averages out the oscillation of
    /// rings whose period does not divide the window and is accurate to well below
    /// <see cref="SparseUncertainty"/>. <paramref name="exact"/> says which path was used.
    /// </summary>
    internal double SpectralRadius(IReadOnlyCollection<int> loop, out bool exact)
    {
        var local = new Dictionary<int, int>();
        foreach (var node in loop) local[node] = local.Count;
        var block = _entries
            .Where(e => local.ContainsKey(e.Row) && local.ContainsKey(e.Col))
            .Select(e => (Row: local[e.Row], Col: local[e.Col], e.Value))
            .ToList();
        exact = local.Count <= DenseLimit;
        return exact ? DenseRadius(local.Count, block) : SparseRadius(local.Count, block);
    }

    private static double DenseRadius(int size, List<(int Row, int Col, Complex Value)> block)
    {
        var power = MathNet.Numerics.LinearAlgebra.Matrix<Complex>.Build.Dense(size, size);
        foreach (var (row, col, value) in block) power[row, col] = value;
        double norm = power.FrobeniusNorm();
        if (norm == 0) return 0;
        power = power.Divide(norm);
        double logScale = Math.Log(norm); // B^(2^j) = power · exp(logScale)
        const int squarings = 40;
        for (int j = 0; j < squarings; j++)
        {
            power = power.Multiply(power);
            norm = power.FrobeniusNorm();
            if (norm == 0) return 0;
            power = power.Divide(norm);
            logScale = 2 * logScale + Math.Log(norm);
        }
        return Math.Exp(logScale / Math.Pow(2, squarings));
    }

    private static double SparseRadius(int size, List<(int Row, int Col, Complex Value)> block)
    {
        var random = new Random(17);
        var v = new Complex[size];
        for (int i = 0; i < size; i++)
            v[i] = new Complex(random.NextDouble() + 0.1, random.NextDouble() - 0.5);
        double cumulative = 0, sumX = 0, sumY = 0, sumXX = 0, sumXY = 0;
        for (int step = 0; step < WarmUpSteps + MeasureSteps; step++)
        {
            var next = new Complex[size];
            foreach (var (row, col, value) in block)
                next[row] += value * v[col];
            double norm = Math.Sqrt(next.Sum(x => x.Real * x.Real + x.Imaginary * x.Imaginary));
            if (norm == 0) return 0;
            for (int i = 0; i < size; i++) next[i] /= norm;
            cumulative += Math.Log(norm);
            v = next;
            if (step < WarmUpSteps) continue;
            double x = step;
            sumX += x; sumY += cumulative; sumXX += x * x; sumXY += x * cumulative;
        }
        double n = MeasureSteps;
        double slope = (n * sumXY - sumX * sumY) / (n * sumXX - sumX * sumX);
        return Math.Exp(slope);
    }
}
