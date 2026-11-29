using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 169 task 3.4 — the Domain pricing kernel (AC-06, AC-07, HV windows). Independent reference
/// values marked "library erfc" were computed with Python 3.11 <c>math.erfc</c> from the same formulas.
/// </summary>
public sealed class OptionPricingKernel169Tests
{
    private static readonly double IranRate = Math.Log(1.415);

    // ── Normal distribution ──────────────────────────────────────────────────

    [Fact]
    public void NormalCdf_MatchesKnownValues()
    {
        Assert.Equal(0.5, NormalDistribution.Cdf(0));
        Assert.Equal(0.9750021048517795, NormalDistribution.Cdf(1.96), 1e-15);
        Assert.Equal(0.15865525393145707, NormalDistribution.Cdf(-1), 1e-16);
        Assert.Equal(0.9986501019683699, NormalDistribution.Cdf(3), 1e-15);
        Assert.Equal(0.6179114221889526, NormalDistribution.Cdf(0.3), 1e-15);
        Assert.Equal(0.3989422804014327, NormalDistribution.Pdf(0), 1e-16);
        Assert.True(double.IsNaN(NormalDistribution.Cdf(double.NaN)));
    }

    [Theory]
    [InlineData(-5, 2.8665157187919455e-07)]
    [InlineData(-10, 7.619853024160595e-24)]
    [InlineData(-20, 2.753624118606332e-89)]
    public void NormalCdf_KeepsRelativePrecisionInTheTails(double x, double expected)
    {
        var actual = NormalDistribution.Cdf(x);

        Assert.True(Math.Abs(actual - expected) / expected < 1e-13, $"N({x}) = {actual:R}, expected {expected:R}");
        Assert.Equal(1 - expected, NormalDistribution.Cdf(-x), 1e-15);
    }

    [Theory]
    [InlineData(0.5, 0.4795001221869534)]
    [InlineData(-1.5, 1.9661051464753108)]
    [InlineData(3, 2.209049699858544e-05)]
    [InlineData(10, 2.088487583762545e-45)]
    public void Erfc_CoversAllThreeCodyRanges(double x, double expected) =>
        Assert.True(Math.Abs(NormalDistribution.Erfc(x) - expected) / expected < 1e-14, $"erfc({x}) = {NormalDistribution.Erfc(x):R}");

    [Fact]
    public void NormalCdf_IsSymmetricMonotoneAndBounded()
    {
        var previous = 0.0;
        for (var x = -40.0; x <= 40.0; x += 0.03125)
        {
            var value = NormalDistribution.Cdf(x);
            Assert.InRange(value, 0.0, 1.0);
            Assert.True(value >= previous, $"N is not monotone at {x}");
            Assert.Equal(1.0, value + NormalDistribution.Cdf(-x), 1e-15);
            previous = value;
        }

        Assert.Equal(0.0, NormalDistribution.Cdf(-40));
        Assert.Equal(1.0, NormalDistribution.Cdf(40));
        Assert.Equal(0.0, NormalDistribution.Cdf(double.NegativeInfinity));
        Assert.Equal(1.0, NormalDistribution.Cdf(double.PositiveInfinity));
    }

    // ── Black–Scholes–Merton reference values (AC-06) ────────────────────────

    [Fact]
    public void HullExample_MatchesTheReferenceValues()
    {
        // Hull, Options, Futures and Other Derivatives: S=49, K=50, r=5%, σ=20%, T=0.3846 (20 weeks), call.
        var valuation = BlackScholesMerton.Value(OptionRight.Call, PricingInputs.Create(49, 50, 0.3846, 0.20, 0.05));
        var greeks = valuation.Greeks;

        // AC-06 tolerances against the four-decimal reference: 1e-4 for the price, 1e-3 for Greeks. Hull's
        // vega 12.1055 is for T = 20/52 exactly; at T = 0.3846 it is 12.1052 (inside the tolerance).
        Assert.Equal(2.4005, valuation.Price, 1e-4);
        Assert.Equal(0.5216, greeks.Delta, 1e-3);
        Assert.Equal(0.0655, greeks.Gamma, 1e-3);
        Assert.Equal(-4.3054, greeks.ThetaPerYear, 1e-3);
        Assert.Equal(12.1055, greeks.VegaPerUnitVolatility, 1e-3);
        Assert.Equal(8.9066, greeks.RhoPerUnitRate, 1e-3);

        // Library erfc, same inputs: agreement to double precision.
        Assert.Equal(2.4004610869656666, valuation.Price, 1e-12);
        Assert.Equal(0.5216016339715761, greeks.Delta, 1e-13);
        Assert.Equal(0.06554537725247868, greeks.Gamma, 1e-14);
        Assert.Equal(-4.305389964546104, greeks.ThetaPerYear, 1e-12);
        Assert.Equal(12.105242754243843, greeks.VegaPerUnitVolatility, 1e-11);
        Assert.Equal(8.906574098800945, greeks.RhoPerUnitRate, 1e-12);

        // Display units.
        Assert.Equal(-4.305389964546104 / 365, greeks.ThetaPerCalendarDay, 1e-14);
        Assert.Equal(0.12105242754243843, greeks.VegaPerVolatilityPoint, 1e-13);
        Assert.Equal(0.08906574098800945, greeks.RhoPerPercentagePoint, 1e-14);
    }

    [Fact]
    public void Feature168Reference_CallAndPut()
    {
        var inputs = PricingInputs.Create(42, 40, 0.5, 0.20, 0.10);

        Assert.Equal(4.759422392871528, BlackScholesMerton.Price(OptionRight.Call, inputs), 1e-12);
        Assert.Equal(0.8085993729000958, BlackScholesMerton.Price(OptionRight.Put, inputs), 1e-12);
    }

    public static TheoryData<double, double, double, double, double, double> Grid()
    {
        var data = new TheoryData<double, double, double, double, double, double>();
        foreach (var spot in new[] { 80.0, 100.0, 125.0 })
        foreach (var years in new[] { 0.05, 0.5, 2.0 })
        foreach (var volatility in new[] { 0.1, 0.4, 1.0 })
        foreach (var rate in new[] { 0.0, 0.05, IranRate })
        foreach (var dividendYield in new[] { 0.0, 0.03 })
            data.Add(spot, 100, years, volatility, rate, dividendYield);
        return data;
    }

    [Theory]
    [MemberData(nameof(Grid))]
    public void PutCallParity_HoldsWithADividendYield(double spot, double strike, double years, double volatility, double rate, double dividendYield)
    {
        var inputs = PricingInputs.Create(spot, strike, years, volatility, rate, dividendYield);

        var call = BlackScholesMerton.Price(OptionRight.Call, inputs);
        var put = BlackScholesMerton.Price(OptionRight.Put, inputs);

        Assert.Equal(spot * Math.Exp(-dividendYield * years) - strike * Math.Exp(-rate * years), call - put, 1e-11 * Math.Max(spot, strike));
        Assert.Equal(
            BlackScholesMerton.Greeks(OptionRight.Call, inputs).Delta - BlackScholesMerton.Greeks(OptionRight.Put, inputs).Delta,
            Math.Exp(-dividendYield * years), 1e-14);
    }

    [Theory]
    [MemberData(nameof(Grid))]
    public void Greeks_MatchCentralFiniteDifferences(double spot, double strike, double years, double volatility, double rate, double dividendYield)
    {
        foreach (var right in new[] { OptionRight.Call, OptionRight.Put })
        {
            double Price(double s = double.NaN, double t = double.NaN, double v = double.NaN, double r = double.NaN) =>
                BlackScholesMerton.Price(right, PricingInputs.Create(
                    double.IsNaN(s) ? spot : s, strike, double.IsNaN(t) ? years : t,
                    double.IsNaN(v) ? volatility : v, double.IsNaN(r) ? rate : r, dividendYield));

            var greeks = BlackScholesMerton.Greeks(right, PricingInputs.Create(spot, strike, years, volatility, rate, dividendYield));
            var ds = spot * 1e-4;
            var dsGamma = spot * 1e-4;
            const double dt = 1e-6;
            const double dv = 1e-6;
            const double dr = 1e-6;

            AssertClose(right, "delta", greeks.Delta, (Price(s: spot + ds) - Price(s: spot - ds)) / (2 * ds));
            AssertClose(right, "gamma", greeks.Gamma, (Price(s: spot + dsGamma) - 2 * Price() + Price(s: spot - dsGamma)) / (dsGamma * dsGamma));
            // Theta is the value change as calendar time passes, i.e. −∂V/∂T.
            AssertClose(right, "theta", greeks.ThetaPerYear, -(Price(t: years + dt) - Price(t: years - dt)) / (2 * dt));
            AssertClose(right, "vega", greeks.VegaPerUnitVolatility, (Price(v: volatility + dv) - Price(v: volatility - dv)) / (2 * dv));
            AssertClose(right, "rho", greeks.RhoPerUnitRate, (Price(r: rate + dr) - Price(r: rate - dr)) / (2 * dr));
        }

        static void AssertClose(OptionRight right, string greek, double analytic, double numeric) =>
            Assert.True(Math.Abs(analytic - numeric) <= 1e-6 + 1e-5 * Math.Abs(analytic),
                $"{right} {greek}: analytic {analytic:R}, finite difference {numeric:R}");
    }

    [Fact]
    public void DividendYield_LowersTheCallAndRaisesThePut()
    {
        var without = PricingInputs.Create(1489, 1500, 90 / 365d, 0.4, IranRate);
        var with = PricingInputs.Create(1489, 1500, 90 / 365d, 0.4, IranRate, 0.05);

        Assert.True(BlackScholesMerton.Price(OptionRight.Call, with) < BlackScholesMerton.Price(OptionRight.Call, without));
        Assert.True(BlackScholesMerton.Price(OptionRight.Put, with) > BlackScholesMerton.Price(OptionRight.Put, without));
    }

    // ── Expiry and volatility limits ─────────────────────────────────────────

    [Theory]
    [InlineData(OptionRight.Call, 1489, 1000)]
    [InlineData(OptionRight.Call, 1489, 1600)]
    [InlineData(OptionRight.Put, 1489, 1600)]
    [InlineData(OptionRight.Put, 1489, 1000)]
    public void NearExpiry_ThePriceTendsToThePayoff(OptionRight right, double spot, double strike)
    {
        var payoff = BlackScholesMerton.Payoff(right, spot, strike);

        Assert.Equal(payoff, BlackScholesMerton.Price(right, PricingInputs.Create(spot, strike, 1e-12, 0.5, IranRate)), 1e-6);
        Assert.Equal(payoff, BlackScholesMerton.Price(right, PricingInputs.Create(spot, strike, 1e-20, 0.5, IranRate)), 1e-9);
    }

    [Fact]
    public void Payoff_IsTheIntrinsicValueAtExpiry()
    {
        Assert.Equal(489, BlackScholesMerton.Payoff(OptionRight.Call, 1489, 1000));
        Assert.Equal(0, BlackScholesMerton.Payoff(OptionRight.Call, 1489, 1600));
        Assert.Equal(111, BlackScholesMerton.Payoff(OptionRight.Put, 1489, 1600));
        Assert.Equal(0, BlackScholesMerton.Payoff(OptionRight.Put, 1489, 1000));
    }

    [Fact]
    public void VanishingVolatility_GivesTheDiscountedForwardIntrinsicValue_AndNoGammaOrVega()
    {
        var inputs = PricingInputs.Create(1489, 1000, 0.5, 1e-12, IranRate, 0.02);
        var discountedSpot = 1489 * Math.Exp(-0.02 * 0.5);
        var discountedStrike = 1000 * Math.Exp(-IranRate * 0.5);

        var call = BlackScholesMerton.Value(OptionRight.Call, inputs);
        var put = BlackScholesMerton.Value(OptionRight.Put, inputs);

        Assert.Equal(discountedSpot - discountedStrike, call.Price, 1e-9);
        Assert.Equal(0, put.Price, 1e-12);
        Assert.Equal(Math.Exp(-0.02 * 0.5), call.Greeks.Delta, 1e-15);
        Assert.Equal(0, call.Greeks.Gamma);
        Assert.Equal(0, call.Greeks.VegaPerUnitVolatility);
        Assert.Equal(-IranRate * discountedStrike + 0.02 * discountedSpot, call.Greeks.ThetaPerYear, 1e-9);
        Assert.Equal(1000 * 0.5 * Math.Exp(-IranRate * 0.5), call.Greeks.RhoPerUnitRate, 1e-9);
        Assert.Equal(0, put.Greeks.Delta);
    }

    [Theory]
    [InlineData(0, 100, 0.5, 0.2, 0.05, 0, PricingInputsRejection.NonPositiveSpot)]
    [InlineData(100, -1, 0.5, 0.2, 0.05, 0, PricingInputsRejection.NonPositiveStrike)]
    [InlineData(100, 100, 0, 0.2, 0.05, 0, PricingInputsRejection.NonPositiveTimeToExpiry)]
    [InlineData(100, 100, 0.5, 0, 0.05, 0, PricingInputsRejection.NonPositiveVolatility)]
    [InlineData(100, 100, 0.5, double.NaN, 0.05, 0, PricingInputsRejection.NonPositiveVolatility)]
    [InlineData(100, 100, 0.5, 0.2, double.PositiveInfinity, 0, PricingInputsRejection.NonFiniteRate)]
    [InlineData(100, 100, 0.5, 0.2, 0.05, double.NaN, PricingInputsRejection.NonFiniteDividendYield)]
    [InlineData(100, 100, 0.5, 0.2, -0.01, -0.02, PricingInputsRejection.None)]
    public void PricingInputs_AreValidatedAtConstruction(
        double spot, double strike, double years, double volatility, double rate, double dividendYield, PricingInputsRejection expected)
    {
        Assert.Equal(expected, PricingInputs.TryCreate(spot, strike, years, volatility, rate, dividendYield, out var inputs));
        Assert.Equal(expected == PricingInputsRejection.None, inputs is not null);
        if (expected != PricingInputsRejection.None)
            Assert.Throws<ArgumentOutOfRangeException>(() => PricingInputs.Create(spot, strike, years, volatility, rate, dividendYield));
    }

    [Fact]
    public void Conventions_AreCalendarDaysOver365_AndTheContinuousRate()
    {
        Assert.Equal(30 / 365d, PricingConventions.YearsFromCalendarDays(30));
        Assert.Equal(Math.Log(1.415), PricingConventions.ContinuousRateFromAnnualEffective(0.415));
        Assert.Equal(240, PricingConventions.TradingDaysPerYear);
    }

    // ── Implied volatility (AC-07) ───────────────────────────────────────────

    [Fact]
    public void ImpliedVolatility_RoundTripsOnAGrid()
    {
        var tested = 0;
        var total = 0;
        foreach (var right in new[] { OptionRight.Call, OptionRight.Put })
        foreach (var moneyness in new[] { 0.7, 0.85, 1.0, 1.15, 1.3 })
        foreach (var days in new[] { 7, 30, 90, 365, 730 })
        foreach (var volatility in new[] { 0.05, 0.2, 0.5, 1.0, 2.0, 4.0 })
        foreach (var dividendYield in new[] { 0.0, 0.03 })
        {
            total++;
            const double spot = 1000;
            var strike = spot * moneyness;
            var years = days / 365d;
            var inputs = PricingInputs.Create(spot, strike, years, volatility, IranRate, dividendYield);
            // σ is identifiable from a price only when a 1e-4 change in σ moves the price well beyond the
            // solver's 1e-6 price tolerance; deep in-the-money, low-volatility prices sit on the floor.
            if (BlackScholesMerton.Vega(inputs) < 0.1) continue;

            var price = BlackScholesMerton.Price(right, inputs);
            var solved = ImpliedVolatilitySolver.Solve(right, price, spot, strike, years, IranRate, dividendYield);

            Assert.True(solved.IsSolved, $"{right} K/S={moneyness} {days}d σ={volatility} q={dividendYield}: {solved.Failure}");
            Assert.Equal(volatility, solved.Volatility!.Value, 1e-4);
            Assert.InRange(solved.Iterations, 0, ImpliedVolatilitySolver.MaxIterations);
            tested++;
        }

        Assert.True(tested >= total * 3 / 4, $"Only {tested} of {total} grid points were identifiable.");
    }

    [Fact]
    public void ImpliedVolatility_GivesAReasonWhenThereIsNoSolution()
    {
        const double spot = 1489;
        var years = 30 / 365d;
        var floor = spot - 1000 * Math.Exp(-IranRate * years);

        Assert.Equal(ImpliedVolatilityFailure.BelowIntrinsic,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, floor - 1, spot, 1000, years, IranRate).Failure);
        Assert.Equal(ImpliedVolatilityFailure.AboveUpperBound,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, spot, spot, 1000, years, IranRate).Failure);
        Assert.Equal(ImpliedVolatilityFailure.AboveUpperBound,
            ImpliedVolatilitySolver.Solve(OptionRight.Put, 1500, spot, 1400, years, IranRate).Failure);
        Assert.Equal(ImpliedVolatilityFailure.BelowIntrinsic,
            ImpliedVolatilitySolver.Solve(OptionRight.Put, 50, 1000, 1200, years, IranRate).Failure);
        Assert.Equal(ImpliedVolatilityFailure.ExpiryTooNear,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, 100, spot, 1500, 0.5 / 365, IranRate).Failure);
        Assert.Equal(ImpliedVolatilityFailure.ExpiryTooNear,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, 100, spot, 1500, 0, IranRate).Failure);
        Assert.Equal(ImpliedVolatilityFailure.InvalidInput,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, 0, spot, 1500, years, IranRate).Failure);
        Assert.Equal(ImpliedVolatilityFailure.InvalidInput,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, 100, double.NaN, 1500, years, IranRate).Failure);
        Assert.Equal(ImpliedVolatilityFailure.InvalidInput,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, 100, spot, 1500, -1, IranRate).Failure);

        // At-the-money, one year, no rate: price(σ = 1%) ≈ 3.99 and price(σ = 500%) ≈ 987.6 inside [0, 1000].
        Assert.Equal(ImpliedVolatilityFailure.BelowVolatilityRange,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, 1, 1000, 1000, 1, 0).Failure);
        Assert.Equal(ImpliedVolatilityFailure.AboveVolatilityRange,
            ImpliedVolatilitySolver.Solve(OptionRight.Call, 995, 1000, 1000, 1, 0).Failure);

        var failed = ImpliedVolatilitySolver.Solve(OptionRight.Call, floor - 1, spot, 1000, years, IranRate);
        Assert.Null(failed.Volatility);
        Assert.False(failed.IsSolved);
    }

    [Fact]
    public void ImpliedVolatility_AcceptsExactlyOneDayToExpiry()
    {
        var years = PricingConventions.YearsFromCalendarDays(1);
        var price = BlackScholesMerton.Price(OptionRight.Call, PricingInputs.Create(1489, 1500, years, 0.6, IranRate));

        Assert.Equal(0.6, ImpliedVolatilitySolver.Solve(OptionRight.Call, price, 1489, 1500, years, IranRate).Volatility!.Value, 1e-6);
    }

    // ── Historical volatility ────────────────────────────────────────────────

    [Fact]
    public void HistoricalVolatility_IsTheAnnualisedSampleStandardDeviationOfLogReturns()
    {
        decimal[] closes = [100m, 110m, 99m, 99m, 108.9m];

        var whole = HistoricalVolatility.OfSeries(closes, minimumReturns: 2);
        var lastTwo = HistoricalVolatility.ForWindow(closes, 2);

        // Library: statistics.stdev of ln(1.1), ln(0.9), 0, ln(1.1) × √240.
        Assert.Equal(1.4819335683010588, whole.AnnualizedVolatility!.Value, 1e-12);
        Assert.Equal((4, 4, HistoricalVolatilityFlag.None), (whole.WindowReturns, whole.ReturnsUsed, whole.Flag));
        Assert.Equal(1.0440707087740417, lastTwo.AnnualizedVolatility!.Value, 1e-12);
        Assert.Equal(2, lastTwo.ReturnsUsed);
        Assert.Equal(lastTwo.AnnualizedVolatility.Value * Math.Sqrt(252.0 / 240), HistoricalVolatility.ForWindow(closes, 2, 252).AnnualizedVolatility!.Value, 1e-12);
    }

    [Fact]
    public void HistoricalVolatility_AlternatingSeries_MatchesTheClosedForm()
    {
        var closes = Enumerable.Range(0, 91).Select(index => 1000m * (index % 2 == 0 ? 1.00m : 1.02m)).ToArray();

        // 45 returns of +ln 1.02 and 45 of −ln 1.02: mean 0, sample variance 90 ln²(1.02) ÷ 89.
        Assert.Equal(Math.Log(1.02) * Math.Sqrt(90.0 / 89 * 240), HistoricalVolatility.ForWindow(closes, 90).AnnualizedVolatility!.Value, 1e-12);
        Assert.Equal(0.30849965733337903, HistoricalVolatility.OfSeries(closes, 20).AnnualizedVolatility!.Value, 1e-12);
    }

    [Fact]
    public void StandardWindows_AreShownOnlyWithAllTheirReturns()
    {
        var closes = Enumerable.Range(0, 61).Select(index => 1000m + index % 7 * 10).ToArray();

        var windows = HistoricalVolatility.ForStandardWindows(closes);

        Assert.Equal([30, 60, 90], windows.Select(window => window.WindowReturns));
        Assert.Equal([30, 60, 0], windows.Select(window => window.ReturnsUsed));
        Assert.NotNull(windows[0].AnnualizedVolatility);
        Assert.NotNull(windows[1].AnnualizedVolatility);
        Assert.Null(windows[2].AnnualizedVolatility);
        Assert.Equal(HistoricalVolatilityFlag.InsufficientHistory, windows[2].Flag);
        // The 30-return window uses only the latest 31 closes.
        Assert.Equal(HistoricalVolatility.OfSeries(closes[^31..], 30).AnnualizedVolatility, windows[0].AnnualizedVolatility);
    }

    [Fact]
    public void HistoricalVolatility_RejectsNonPositiveClosesInsideTheWindowOnly()
    {
        var closes = Enumerable.Range(0, 40).Select(index => 1000m + index % 3 * 15).ToArray();
        var olderZero = closes.ToArray();
        olderZero[0] = 0;
        var recentNegative = closes.ToArray();
        recentNegative[^2] = -5;

        Assert.Equal(HistoricalVolatilityFlag.None, HistoricalVolatility.ForWindow(olderZero, 30).Flag);
        Assert.Equal(HistoricalVolatilityFlag.NonPositiveClose, HistoricalVolatility.ForWindow(recentNegative, 30).Flag);
        Assert.Equal(HistoricalVolatilityFlag.NonPositiveClose, HistoricalVolatility.OfSeries(olderZero, 20).Flag);
        Assert.Null(HistoricalVolatility.OfSeries(olderZero, 20).AnnualizedVolatility);
    }

    [Fact]
    public void HistoricalVolatility_ShortOrInvalidRequests_GiveNoFigure()
    {
        var closes = Enumerable.Range(0, 21).Select(index => 1000m + index % 2 * 20).ToArray();

        Assert.Equal(HistoricalVolatilityFlag.None, HistoricalVolatility.OfSeries(closes, 20).Flag);
        Assert.Equal(HistoricalVolatilityFlag.InsufficientHistory, HistoricalVolatility.OfSeries(closes[1..], 20).Flag);
        Assert.Equal(HistoricalVolatilityFlag.InsufficientHistory, HistoricalVolatility.ForWindow(closes, 30).Flag);
        Assert.Equal(HistoricalVolatilityFlag.InsufficientHistory, HistoricalVolatility.ForWindow([], 30).Flag);
        Assert.Equal(HistoricalVolatilityFlag.InvalidInput, HistoricalVolatility.ForWindow(closes, 1).Flag);
        Assert.Equal(HistoricalVolatilityFlag.InvalidInput, HistoricalVolatility.ForWindow(closes, 10, 0).Flag);
        Assert.Equal(0, HistoricalVolatility.ForWindow(Enumerable.Repeat(1000m, 31).ToArray(), 30).AnnualizedVolatility);
    }

    // ── Determinism ──────────────────────────────────────────────────────────

    [Fact]
    public void Kernel_IsDeterministic()
    {
        var inputs = PricingInputs.Create(1489, 1500, 37 / 365d, 0.47, IranRate, 0.01);
        var closes = Enumerable.Range(0, 91).Select(index => 1000m + index * 3 % 17).ToArray();

        var first = (BlackScholesMerton.Value(OptionRight.Put, inputs),
            ImpliedVolatilitySolver.Solve(OptionRight.Call, 123.45, 1489, 1500, 37 / 365d, IranRate),
            HistoricalVolatility.ForStandardWindows(closes));
        for (var run = 0; run < 3; run++)
        {
            Assert.Equal(first.Item1, BlackScholesMerton.Value(OptionRight.Put, inputs));
            Assert.Equal(first.Item2, ImpliedVolatilitySolver.Solve(OptionRight.Call, 123.45, 1489, 1500, 37 / 365d, IranRate));
            Assert.Equal(first.Item3, HistoricalVolatility.ForStandardWindows(closes));
        }
    }
}
