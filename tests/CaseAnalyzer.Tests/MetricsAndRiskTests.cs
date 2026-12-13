using CaseAnalyzer.Core;

namespace CaseAnalyzer.Tests;

public class MetricsTests
{
    [Fact]
    public void Npv_discounts_each_year()
    {
        var npv = Metrics.Npv(new[] { -100.0, 110.0 }, 0.10);
        Assert.True(Math.Abs(npv) < 1e-9);
    }

    [Fact]
    public void Irr_is_the_rate_that_makes_npv_zero()
    {
        var flows = new[] { -1000.0, 300, 400, 500, 200 };
        var irr = Metrics.Irr(flows);

        Assert.NotNull(irr);
        Assert.True(Math.Abs(Metrics.Npv(flows, irr!.Value)) < 1e-6);
    }

    [Fact]
    public void Irr_is_null_when_cash_flows_never_change_sign()
    {
        Assert.Null(Metrics.Irr(new[] { 100.0, 200, 300 }));
    }

    [Fact]
    public void Bisect_finds_a_root_and_returns_null_without_sign_change()
    {
        var root = Metrics.Bisect(x => x * x - 2, 0, 2);
        Assert.NotNull(root);
        Assert.True(Math.Abs(root!.Value - Math.Sqrt(2)) < 1e-6);
        Assert.Null(Metrics.Bisect(x => x * x + 1, -1, 1));
    }
}

public class RiskAnalysisTests
{
    private static readonly BusinessCase Case = BusinessCase.LoadBuiltIn("telecom-switch");

    [Fact]
    public void More_traffic_or_higher_prices_raise_the_npv_and_more_costs_lower_it()
    {
        var baseNpv = RiskAnalysis.NpvOf(Case, Adjustments.None);

        Assert.True(RiskAnalysis.NpvOf(Case, new Adjustments { Traffic = 1.1 }) > baseNpv);
        Assert.True(RiskAnalysis.NpvOf(Case, new Adjustments { Prices = 1.1 }) > baseNpv);
        Assert.True(RiskAnalysis.NpvOf(Case, new Adjustments { Opex = 1.1 }) < baseNpv);
        Assert.True(RiskAnalysis.NpvOf(Case, new Adjustments { Capex = 1.1 }) < baseNpv);
        Assert.True(RiskAnalysis.NpvOf(Case, new Adjustments { DiscountRate = 1.1 }) < baseNpv);
    }

    [Fact]
    public void Tornado_is_sorted_by_impact()
    {
        var bars = RiskAnalysis.Tornado(Case, Adjustments.None, 0.2);

        Assert.Equal(Driver.All.Count, bars.Count);
        for (var i = 1; i < bars.Count; i++) Assert.True(bars[i - 1].Swing >= bars[i].Swing);
    }

    [Fact]
    public void Breakeven_change_brings_the_npv_to_zero()
    {
        var traffic = RiskAnalysis.Breakevens(Case, Adjustments.None).Single(b => b.Driver == "Traffic");

        Assert.NotNull(traffic.ChangeAtZeroNpv);
        Assert.True(traffic.ChangeAtZeroNpv < 0);
        var npv = RiskAnalysis.NpvOf(Case, new Adjustments { Traffic = 1 + traffic.ChangeAtZeroNpv!.Value });
        Assert.True(Math.Abs(npv) < 10);
    }

    [Fact]
    public void Pessimistic_scenario_is_below_base_and_optimistic_is_above()
    {
        var results = RiskAnalysis.Scenarios(Case, Adjustments.None);
        var npv = results.ToDictionary(r => r.Name, r => r.Npv);

        Assert.True(npv["Pessimistic"] < npv["Base"]);
        Assert.True(npv["Base"] < npv["Optimistic"]);
    }

    [Fact]
    public void Monte_carlo_is_reproducible_with_a_seed_and_consistent()
    {
        var options = new MonteCarloOptions { Runs = 2000, Seed = 7 };
        var first = RiskAnalysis.MonteCarlo(Case, Adjustments.None, options);
        var second = RiskAnalysis.MonteCarlo(Case, Adjustments.None, options);

        Assert.Equal(first.MeanNpv, second.MeanNpv);
        Assert.True(first.P5 <= first.P50 && first.P50 <= first.P95);
        Assert.True(first.ProbabilityOfLoss is >= 0 and <= 1);
        Assert.Equal(2000, first.Histogram.Sum(b => b.Count));
    }

    [Fact]
    public void Triangular_samples_stay_within_bounds()
    {
        var distribution = new Triangular(0.7, 1.0, 1.1);
        var random = new Random(1);
        for (var i = 0; i < 10_000; i++)
        {
            var x = distribution.Sample(random);
            Assert.True(x >= 0.7 && x <= 1.1);
        }
    }

    [Fact]
    public void Invalid_case_is_rejected_with_a_clear_message()
    {
        var broken = Case with { TrafficMinutes = new[] { 1.0, 2.0 } };

        Assert.NotEmpty(broken.Validate());
        Assert.Throws<InvalidDataException>(() => Analyzer.Run(broken));
    }
}
