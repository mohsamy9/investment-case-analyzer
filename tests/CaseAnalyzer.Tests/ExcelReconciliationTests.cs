using CaseAnalyzer.Core;

namespace CaseAnalyzer.Tests;

/// <summary>
/// The engine must give exactly the figures of the original Excel workbook
/// (values read from the saved workbook, rounded to the euro).
/// </summary>
public class ExcelReconciliationTests
{
    private static readonly BusinessCase ExcelCase = BusinessCase.LoadBuiltIn("telecom-switch-excel");

    private static void Near(double expected, double actual, double tolerance = 1.0) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"Expected {expected:N2}, got {actual:N2}");

    [Fact]
    public void Built_in_cases_are_valid()
    {
        Assert.Empty(ExcelCase.Validate());
        Assert.Empty(BusinessCase.LoadBuiltIn("telecom-switch").Validate());
    }

    [Fact]
    public void Sales_match_the_workbook_year_by_year()
    {
        double[] expected = { 0, 3_600_000, 5_800_000, 8_408_400, 10_833_440, 13_083_186, 15_165_521, 17_088_130, 18_858_499, 20_483_904, 21_971_412 };
        var years = CashFlowModel.Build(ExcelCase);
        for (var t = 0; t <= 10; t++) Near(expected[t], years[t].Sales);
    }

    [Fact]
    public void Opex_matches_the_workbook_year_by_year()
    {
        double[] expected = { 630_000, 3_060_240, 4_912_800, 6_677_864, 8_294_919, 9_772_982, 11_120_585, 12_345_801, 13_456_265, 14_459_197, 15_061_422 };
        var years = CashFlowModel.Build(ExcelCase);
        for (var t = 0; t <= 10; t++) Near(expected[t], years[t].Opex);
    }

    [Fact]
    public void Free_cash_flows_match_the_workbook_year_by_year()
    {
        double[] expected = { -7_953_600, 556_627, 806_784, 1_413_986, 995_735, 1_579_347, 2_136_353, 2_666_476, 3_169_608, 3_645_790, 5_311_193 };
        var years = CashFlowModel.Build(ExcelCase);
        for (var t = 0; t <= 10; t++) Near(expected[t], years[t].FreeCashFlow);
    }

    [Fact]
    public void Npv_irr_and_payback_match_the_workbook()
    {
        var metrics = Metrics.Compute(CashFlowModel.Build(ExcelCase));

        Near(3_589_038.40, metrics.Npv, 0.01);
        Assert.NotNull(metrics.Irr);
        Near(0.166650663, metrics.Irr!.Value, 1e-6);
        Assert.Equal(9, metrics.PaybackYear);
    }

    [Fact]
    public void Correcting_the_year_10_hosting_cost_lowers_the_npv_by_its_after_tax_present_value()
    {
        var excel = Metrics.Compute(CashFlowModel.Build(ExcelCase with { AddCardCountToOpex = false })).Npv;
        var corrected = Metrics.Compute(CashFlowModel.Build(BusinessCase.LoadBuiltIn("telecom-switch"))).Npv;

        var expectedGap = 300_000 * (1 - 0.28) / Math.Pow(1.10, 10);
        Near(expectedGap, excel - corrected, 0.01);
    }

    [Fact]
    public void Card_count_quirk_adds_the_number_of_cards_to_opex()
    {
        var withQuirk = CashFlowModel.Build(ExcelCase);
        var withoutQuirk = CashFlowModel.Build(ExcelCase with { AddCardCountToOpex = false });

        // Year 1: 120 million minutes -> 240 cards -> 240 added to OPEX by the workbook.
        Near(240, withQuirk[1].Opex - withoutQuirk[1].Opex, 1e-6);
    }
}
