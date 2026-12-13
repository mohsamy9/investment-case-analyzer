namespace CaseAnalyzer.Core;

/// <summary>One assumption that can be stressed, and how to apply a multiplier to it.</summary>
public sealed record Driver(string Name, Func<Adjustments, double, Adjustments> Apply)
{
    public static IReadOnlyList<Driver> All { get; } = new Driver[]
    {
        new("Traffic", (a, f) => a with { Traffic = a.Traffic * f }),
        new("Prices", (a, f) => a with { Prices = a.Prices * f }),
        new("Interconnect cost", (a, f) => a with { InterconnectCost = a.InterconnectCost * f }),
        new("Opex", (a, f) => a with { Opex = a.Opex * f }),
        new("Capex", (a, f) => a with { Capex = a.Capex * f }),
        new("Discount rate", (a, f) => a with { DiscountRate = a.DiscountRate * f }),
        new("Tax rate", (a, f) => a with { TaxRate = a.TaxRate * f })
    };
}

public sealed record TornadoBar(string Driver, double NpvAtLow, double NpvAtHigh, double Swing);

public sealed record Scenario(string Name, Adjustments Adjustments);

public sealed record ScenarioResult(string Name, double Npv, double? Irr, int? PaybackYear);

/// <summary>How far an assumption can move before the NPV reaches zero (e.g. -0.27 = 27% below plan).</summary>
public sealed record Breakeven(string Driver, double? ChangeAtZeroNpv);

public sealed record Triangular(double Min, double Mode, double Max)
{
    /// <summary>Inverse transform sampling of a triangular distribution.</summary>
    public double Sample(Random random)
    {
        var u = random.NextDouble();
        var cut = (Mode - Min) / (Max - Min);
        return u < cut
            ? Min + Math.Sqrt(u * (Max - Min) * (Mode - Min))
            : Max - Math.Sqrt((1 - u) * (Max - Min) * (Max - Mode));
    }
}

/// <summary>Uncertainty on each driver, as a multiplier of the plan (1 = as planned).</summary>
public sealed record MonteCarloOptions
{
    public int Runs { get; init; } = 10_000;
    public int Seed { get; init; } = 42;
    public Triangular Traffic { get; init; } = new(0.80, 1.00, 1.20);
    public Triangular Prices { get; init; } = new(0.90, 1.00, 1.10);
    public Triangular Opex { get; init; } = new(0.90, 1.00, 1.10);
    public Triangular Capex { get; init; } = new(0.95, 1.00, 1.15);
}

public sealed record HistogramBin(double From, double To, int Count);

public sealed record MonteCarloResult(
    int Runs,
    double MeanNpv,
    double StandardDeviation,
    double P5,
    double P50,
    double P95,
    double ProbabilityOfLoss,
    IReadOnlyList<HistogramBin> Histogram);

public static class RiskAnalysis
{
    public static double NpvOf(BusinessCase c, Adjustments a) => CashFlowModel.Build(c, a)[^1].CumulativePresentValue;

    /// <summary>Moves each driver down and up by <paramref name="step"/> (e.g. 0.2 = ±20%), sorted by impact on the NPV.</summary>
    public static IReadOnlyList<TornadoBar> Tornado(BusinessCase c, Adjustments baseline, double step = 0.2) =>
        Driver.All
            .Select(d =>
            {
                var low = NpvOf(c, d.Apply(baseline, 1 - step));
                var high = NpvOf(c, d.Apply(baseline, 1 + step));
                return new TornadoBar(d.Name, low, high, Math.Abs(high - low));
            })
            .OrderByDescending(b => b.Swing)
            .ToList();

    public static IReadOnlyList<Scenario> DefaultScenarios { get; } = new[]
    {
        new Scenario("Pessimistic", new Adjustments { Traffic = 0.80, Prices = 0.90, Opex = 1.10, Capex = 1.15 }),
        new Scenario("Base", Adjustments.None),
        new Scenario("Optimistic", new Adjustments { Traffic = 1.10, Prices = 1.05, Opex = 0.95, Capex = 0.95 })
    };

    public static IReadOnlyList<ScenarioResult> Scenarios(BusinessCase c, Adjustments baseline, IEnumerable<Scenario>? scenarios = null) =>
        (scenarios ?? DefaultScenarios)
            .Select(s =>
            {
                var combined = Combine(baseline, s.Adjustments);
                var metrics = Metrics.Compute(CashFlowModel.Build(c, combined));
                return new ScenarioResult(s.Name, metrics.Npv, metrics.Irr, metrics.PaybackYear);
            })
            .ToList();

    /// <summary>
    /// For each driver, the change that brings the NPV to zero, searched between -95% and +400%.
    /// Null when the NPV keeps the same sign over that range.
    /// </summary>
    public static IReadOnlyList<Breakeven> Breakevens(BusinessCase c, Adjustments baseline) =>
        Driver.All
            .Select(d =>
            {
                double Npv(double factor) => NpvOf(c, d.Apply(baseline, factor));
                var factor = Metrics.Bisect(Npv, 0.05, 1.0, 1e-7) ?? Metrics.Bisect(Npv, 1.0, 5.0, 1e-7);
                return new Breakeven(d.Name, factor is null ? null : factor.Value - 1);
            })
            .ToList();

    public static MonteCarloResult MonteCarlo(BusinessCase c, Adjustments baseline, MonteCarloOptions? options = null)
    {
        options ??= new MonteCarloOptions();
        if (options.Runs < 1) throw new ArgumentOutOfRangeException(nameof(options), "Runs must be at least 1.");

        var random = new Random(options.Seed);
        var npvs = new double[options.Runs];
        for (var i = 0; i < options.Runs; i++)
        {
            var draw = baseline with
            {
                Traffic = baseline.Traffic * options.Traffic.Sample(random),
                Prices = baseline.Prices * options.Prices.Sample(random),
                Opex = baseline.Opex * options.Opex.Sample(random),
                Capex = baseline.Capex * options.Capex.Sample(random)
            };
            npvs[i] = NpvOf(c, draw);
        }

        Array.Sort(npvs);
        var mean = npvs.Average();
        var std = Math.Sqrt(npvs.Sum(v => (v - mean) * (v - mean)) / npvs.Length);
        return new MonteCarloResult(
            options.Runs,
            mean,
            std,
            Percentile(npvs, 0.05),
            Percentile(npvs, 0.50),
            Percentile(npvs, 0.95),
            npvs.Count(v => v < 0) / (double)npvs.Length,
            Histogram(npvs, 24));
    }

    private static Adjustments Combine(Adjustments a, Adjustments b) => new()
    {
        Traffic = a.Traffic * b.Traffic,
        Prices = a.Prices * b.Prices,
        InterconnectCost = a.InterconnectCost * b.InterconnectCost,
        Opex = a.Opex * b.Opex,
        Capex = a.Capex * b.Capex,
        DiscountRate = a.DiscountRate * b.DiscountRate,
        TaxRate = a.TaxRate * b.TaxRate
    };

    /// <summary>Linear interpolation between closest ranks; input must be sorted.</summary>
    private static double Percentile(double[] sorted, double p)
    {
        var position = p * (sorted.Length - 1);
        var lower = (int)Math.Floor(position);
        var upper = (int)Math.Ceiling(position);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * (position - lower);
    }

    private static IReadOnlyList<HistogramBin> Histogram(double[] sorted, int bins)
    {
        var min = sorted[0];
        var max = sorted[^1];
        if (max - min < 1e-9) return new[] { new HistogramBin(min, max, sorted.Length) };

        var width = (max - min) / bins;
        var counts = new int[bins];
        foreach (var v in sorted)
        {
            counts[Math.Min((int)((v - min) / width), bins - 1)]++;
        }

        return counts.Select((n, i) => new HistogramBin(min + i * width, min + (i + 1) * width, n)).ToList();
    }
}

public sealed record AnalysisResult(
    string CaseName,
    string CaseDescription,
    double DiscountRate,
    Adjustments Adjustments,
    IReadOnlyList<YearCashFlow> Years,
    CaseMetrics Metrics,
    IReadOnlyList<TornadoBar> Tornado,
    IReadOnlyList<ScenarioResult> Scenarios,
    IReadOnlyList<Breakeven> Breakevens,
    MonteCarloResult MonteCarlo);

/// <summary>Runs the full analysis of a case in one call.</summary>
public static class Analyzer
{
    public static AnalysisResult Run(BusinessCase c, Adjustments? adjustments = null, double sensitivityStep = 0.2, MonteCarloOptions? monteCarlo = null)
    {
        var errors = c.Validate();
        if (errors.Count > 0) throw new InvalidDataException(string.Join(" ", errors));

        var a = adjustments ?? Adjustments.None;
        var years = CashFlowModel.Build(c, a);
        return new AnalysisResult(
            c.Name,
            c.Description,
            c.DiscountRate * a.DiscountRate,
            a,
            years,
            Metrics.Compute(years),
            RiskAnalysis.Tornado(c, a, sensitivityStep),
            RiskAnalysis.Scenarios(c, a),
            RiskAnalysis.Breakevens(c, a),
            RiskAnalysis.MonteCarlo(c, a, monteCarlo));
    }
}
