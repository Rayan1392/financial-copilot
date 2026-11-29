namespace FinancialCopilot.Domain.Financial.Options.Pricing;

/// <summary>
/// The standard normal distribution in double precision. The cumulative distribution goes through the
/// complementary error function of W. J. Cody ("Rational Chebyshev approximations for the error function",
/// Mathematics of Computation 23, 1969; the CALERF routine), whose relative error is about 1e-15 over the
/// whole real line, so tails deep in or out of the money keep their significant digits. It replaces the
/// Abramowitz–Stegun 7.1.26 formula (absolute error about 1.5e-7) that Feature 168 used.
/// </summary>
public static class NormalDistribution
{
    private const double InverseSqrtTwo = 0.70710678118654752440;
    private const double InverseSqrtTwoPi = 0.39894228040143267794;
    private const double InverseSqrtPi = 0.56418958354775628695;

    // Below this |x| erf(x) = 2x/√π to working precision.
    private const double ErfSmall = 1.11e-16;

    // Above this x erfc(x) underflows to zero in double precision.
    private const double ErfcBig = 26.543;

    private static readonly double[] A = [3.16112374387056560e00, 1.13864154151050156e02, 3.77485237685302021e02, 3.20937758913846947e03, 1.85777706184603153e-1];
    private static readonly double[] B = [2.36012909523441209e01, 2.44024637934444173e02, 1.28261652607737228e03, 2.84423683343917062e03];

    private static readonly double[] C =
    [
        5.64188496988670089e-1, 8.88314979438837594e00, 6.61191906371416295e01, 2.98635138197400131e02,
        8.81952221241769090e02, 1.71204761263407058e03, 2.05107837782607147e03, 1.23033935479799725e03,
        2.15311535474403846e-8
    ];

    private static readonly double[] D =
    [
        1.57449261107098347e01, 1.17693950891312499e02, 5.37181101862009858e02, 1.62138957456669019e03,
        3.29079923573345963e03, 4.36261909014324716e03, 3.43936767414372164e03, 1.23033935480374942e03
    ];

    private static readonly double[] P =
    [
        3.05326634961232344e-1, 3.60344899949804439e-1, 1.25781726111229246e-1, 1.60837851487422766e-2,
        6.58749161529837803e-4, 1.63153871373020978e-2
    ];

    private static readonly double[] Q =
    [
        2.56852019228982242e00, 1.87295284992346725e00, 5.27905102951428412e-1, 6.05183413124413191e-2,
        2.33520497626869185e-3
    ];

    /// <summary>N(x): probability that a standard normal variable is at most <paramref name="x"/>.</summary>
    public static double Cdf(double x)
    {
        if (double.IsNaN(x)) return double.NaN;
        return 0.5 * Erfc(-x * InverseSqrtTwo);
    }

    /// <summary>n(x): density of the standard normal distribution.</summary>
    public static double Pdf(double x) => InverseSqrtTwoPi * Math.Exp(-0.5 * x * x);

    /// <summary>Complementary error function erfc(x) = 1 − erf(x) (Cody, CALERF with JINT = 1).</summary>
    public static double Erfc(double x)
    {
        if (double.IsNaN(x)) return double.NaN;

        var y = Math.Abs(x);
        double result;
        if (y <= 0.46875)
        {
            var ysq = y > ErfSmall ? y * y : 0.0;
            var numerator = A[4] * ysq;
            var denominator = ysq;
            for (var i = 0; i < 3; i++)
            {
                numerator = (numerator + A[i]) * ysq;
                denominator = (denominator + B[i]) * ysq;
            }

            // erf(x) for small |x|; erfc follows directly, sign included.
            return 1.0 - x * (numerator + A[3]) / (denominator + B[3]);
        }

        if (y <= 4.0)
        {
            var numerator = C[8] * y;
            var denominator = y;
            for (var i = 0; i < 7; i++)
            {
                numerator = (numerator + C[i]) * y;
                denominator = (denominator + D[i]) * y;
            }

            result = ScaleByExpMinusSquare(y, (numerator + C[7]) / (denominator + D[7]));
        }
        else if (y >= ErfcBig)
        {
            result = 0.0;
        }
        else
        {
            var ysq = 1.0 / (y * y);
            var numerator = P[5] * ysq;
            var denominator = ysq;
            for (var i = 0; i < 4; i++)
            {
                numerator = (numerator + P[i]) * ysq;
                denominator = (denominator + Q[i]) * ysq;
            }

            result = ysq * (numerator + P[4]) / (denominator + Q[4]);
            result = ScaleByExpMinusSquare(y, (InverseSqrtPi - result) / y);
        }

        return x < 0 ? 2.0 - result : result;
    }

    // exp(−y²)·value, with y² split so the rounding error of y² does not reach the exponent (Cody).
    private static double ScaleByExpMinusSquare(double y, double value)
    {
        var head = Math.Truncate(y * 16.0) / 16.0;
        var tail = (y - head) * (y + head);
        return Math.Exp(-head * head) * Math.Exp(-tail) * value;
    }
}
