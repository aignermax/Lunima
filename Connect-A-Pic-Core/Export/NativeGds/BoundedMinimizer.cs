namespace CAP_Core.Export.NativeGds;

/// <summary>
/// Brent's bounded scalar minimisation (golden section with parabolic interpolation), with the
/// same steps, tolerances and iteration cap as SciPy's <c>fminbound</c>, so a curve solved here
/// matches the one Nazca solves with it.
/// </summary>
public static class BoundedMinimizer
{
    /// <summary>Absolute tolerance on the minimiser's position (SciPy's default <c>xtol</c>).</summary>
    public const double DefaultTolerance = 1e-5;

    /// <summary>Maximum objective evaluations (SciPy's default <c>maxfun</c>).</summary>
    public const int MaxEvaluations = 500;

    private static readonly double SqrtEpsilon = Math.Sqrt(2.2e-16);
    private static readonly double GoldenMean = 0.5 * (3.0 - Math.Sqrt(5.0));

    /// <summary>The position of the minimum of <paramref name="function"/> in [<paramref name="lower"/>, <paramref name="upper"/>].</summary>
    public static double Minimize(Func<double, double> function, double lower, double upper, double tolerance = DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(function);
        double a = lower, b = upper;
        double fulc = a + GoldenMean * (b - a);
        double nfc = fulc, xf = fulc, rat = 0, e = 0;
        double fx = function(xf);
        var evaluations = 1;
        double ffulc = fx, fnfc = fx;
        double xm = 0.5 * (a + b);
        double tol1 = SqrtEpsilon * Math.Abs(xf) + tolerance / 3.0, tol2 = 2.0 * tol1;

        while (Math.Abs(xf - xm) > tol2 - 0.5 * (b - a))
        {
            var golden = true;
            if (Math.Abs(e) > tol1)
            {
                golden = false;
                var r = (xf - nfc) * (fx - ffulc);
                var q = (xf - fulc) * (fx - fnfc);
                var p = (xf - fulc) * q - (xf - nfc) * r;
                q = 2.0 * (q - r);
                if (q > 0.0)
                    p = -p;
                q = Math.Abs(q);
                r = e;
                e = rat;
                if (Math.Abs(p) < Math.Abs(0.5 * q * r) && p > q * (a - xf) && p < q * (b - xf))
                {
                    rat = p / q;
                    var x0 = xf + rat;
                    if (x0 - a < tol2 || b - x0 < tol2)
                        rat = tol1 * SignOrOne(xm - xf);
                }
                else
                {
                    golden = true;
                }
            }
            if (golden)
            {
                e = xf >= xm ? a - xf : b - xf;
                rat = GoldenMean * e;
            }

            var x = xf + SignOrOne(rat) * Math.Max(Math.Abs(rat), tol1);
            var fu = function(x);
            evaluations++;
            if (fu <= fx)
            {
                if (x >= xf) a = xf; else b = xf;
                (fulc, ffulc) = (nfc, fnfc);
                (nfc, fnfc) = (xf, fx);
                (xf, fx) = (x, fu);
            }
            else
            {
                if (x < xf) a = x; else b = x;
                if (fu <= fnfc || nfc == xf)
                {
                    (fulc, ffulc) = (nfc, fnfc);
                    (nfc, fnfc) = (x, fu);
                }
                else if (fu <= ffulc || fulc == xf || fulc == nfc)
                {
                    (fulc, ffulc) = (x, fu);
                }
            }

            xm = 0.5 * (a + b);
            tol1 = SqrtEpsilon * Math.Abs(xf) + tolerance / 3.0;
            tol2 = 2.0 * tol1;
            if (evaluations >= MaxEvaluations)
                break;
        }
        return xf;
    }

    /// <summary>NumPy's <c>sign(v) + (v == 0)</c>: the sign, with zero counted as positive.</summary>
    private static double SignOrOne(double value) => value > 0 ? 1 : value < 0 ? -1 : 1;
}
