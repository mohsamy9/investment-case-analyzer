namespace CaseAnalyzer.Core;

/// <summary>
/// Multipliers applied on top of the business case, used for sensitivity analysis,
/// scenarios and Monte Carlo. 1.0 means "as planned".
/// </summary>
public sealed record Adjustments
{
    public double Traffic { get; init; } = 1;
    public double Prices { get; init; } = 1;
    public double InterconnectCost { get; init; } = 1;
    public double Opex { get; init; } = 1;
    public double Capex { get; init; } = 1;
    public double DiscountRate { get; init; } = 1;
    public double TaxRate { get; init; } = 1;

    public static Adjustments None { get; } = new();
}

public sealed record YearCashFlow(
    int Year,
    double TrafficMinutes,
    double GrossRevenue,
    double InterconnectCost,
    double Sales,
    double Opex,
    double Capex,
    double PreTaxProfit,
    double Depreciation,
    double Tax,
    double ProfitAfterTax,
    double FreeCashFlow,
    double PresentValue,
    double CumulativePresentValue);

/// <summary>
/// Turns the assumptions into yearly cash flows, following the structure of the original Excel model:
/// sales = gross revenue - interconnect; pre-tax profit = sales - opex;
/// tax = (pre-tax profit - depreciation) x tax rate (a loss gives a tax credit);
/// free cash flow = pre-tax profit - tax - capex; present value at the discount rate.
/// </summary>
public static class CashFlowModel
{
    public static IReadOnlyList<YearCashFlow> Build(BusinessCase c, Adjustments? adjustments = null)
    {
        var a = adjustments ?? Adjustments.None;
        var rate = c.DiscountRate * a.DiscountRate;
        var taxRate = c.TaxRate * a.TaxRate;
        var years = new List<YearCashFlow>(c.Years + 1);
        var cumulative = 0.0;

        for (var t = 0; t <= c.Years; t++)
        {
            var traffic = t == 0 ? 0 : c.TrafficMinutes[t - 1] * a.Traffic;

            var localMinutes = traffic * c.LocalTrafficShare;
            var internationalMinutes = traffic - localMinutes;
            var grossRevenue = (localMinutes * c.LocalPricePerMinute.At(t)
                                + internationalMinutes * c.InternationalPricePerMinute.At(t)) * a.Prices;
            var interconnect = traffic * c.InterconnectCostPerMinute.At(t) * a.InterconnectCost;
            var sales = grossRevenue - interconnect;

            var opex = OpexForYear(c, t, traffic, sales) * a.Opex;
            var capex = c.Capex.Sum(line => line.Amounts[t]) * a.Capex;

            var preTax = sales - opex;
            var depreciation = c.Depreciation[t];
            var tax = (preTax - depreciation) * taxRate;
            var afterTax = preTax - tax;
            var freeCashFlow = afterTax - capex;
            var presentValue = freeCashFlow / Math.Pow(1 + rate, t);
            cumulative += presentValue;

            years.Add(new YearCashFlow(t, traffic, grossRevenue, interconnect, sales, opex, capex,
                preTax, depreciation, tax, afterTax, freeCashFlow, presentValue, cumulative));
        }

        return years;
    }

    private static double OpexForYear(BusinessCase c, int t, double traffic, double sales)
    {
        var fixedCosts = c.FixedOpex.Sum(line => line.Amounts[t]);
        var operations = c.OperationsCost.At(t);
        var gna = sales * c.GnaShareOfSales;

        var cards = traffic / 1_000_000 * c.CardsPerMillionMinutes;
        var links = t == 0
            ? 0
            : c.Links.Sum(l => l.CostPerCard * cards * l.ShareOfCards * Math.Pow(1 + l.AnnualChange, t - 1));

        var excelQuirk = c.AddCardCountToOpex ? cards : 0;

        return fixedCosts + operations + gna + links + excelQuirk;
    }
}
