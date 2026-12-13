namespace CaseAnalyzer.Core;

public sealed record CaseMetrics(
    double Npv,
    double? Irr,
    int? PaybackYear,
    double? PaybackYears,
    double TotalCapex,
    double TotalSales,
    double PeakFunding);

/// <summary>Investment decision indicators computed from the yearly cash flows.</summary>
public static class Metrics
{
    public static CaseMetrics Compute(IReadOnlyList<YearCashFlow> years)
    {
        var cashFlows = years.Select(y => y.FreeCashFlow).ToArray();
        var (paybackYear, paybackYears) = DiscountedPayback(years);
        return new CaseMetrics(
            Npv: years[^1].CumulativePresentValue,
            Irr: Irr(cashFlows),
            PaybackYear: paybackYear,
            PaybackYears: paybackYears,
            TotalCapex: years.Sum(y => y.Capex),
            TotalSales: years.Sum(y => y.Sales),
            PeakFunding: -years.Min(y => y.CumulativePresentValue));
    }

    public static double Npv(IReadOnlyList<double> cashFlows, double rate)
    {
        var npv = 0.0;
        for (var t = 0; t < cashFlows.Count; t++)
        {
            npv += cashFlows[t] / Math.Pow(1 + rate, t);
        }
        return npv;
    }

    /// <summary>
    /// Internal rate of return: the discount rate that makes the NPV zero.
    /// Newton-Raphson first (fast), bisection as a fallback (always converges when a sign change exists).
    /// Returns null when the cash flows never change sign.
    /// </summary>
    public static double? Irr(IReadOnlyList<double> cashFlows, double guess = 0.1)
    {
        if (!cashFlows.Any(cf => cf < 0) || !cashFlows.Any(cf => cf > 0))
        {
            return null;
        }

        var rate = guess;
        for (var i = 0; i < 50; i++)
        {
            var npv = Npv(cashFlows, rate);
            var derivative = 0.0;
            for (var t = 1; t < cashFlows.Count; t++)
            {
                derivative -= t * cashFlows[t] / Math.Pow(1 + rate, t + 1);
            }

            if (Math.Abs(derivative) < 1e-12) break;
            var next = rate - npv / derivative;
            if (next <= -0.9999 || double.IsNaN(next)) break;
            if (Math.Abs(next - rate) < 1e-10) return next;
            rate = next;
        }

        return Bisect(r => Npv(cashFlows, r), -0.9999, 10);
    }

    /// <summary>
    /// First year in which the cumulative discounted cash flow becomes positive (as in the Excel payback table),
    /// plus an interpolated value in years (e.g. 8.6).
    /// </summary>
    public static (int? Year, double? Years) DiscountedPayback(IReadOnlyList<YearCashFlow> years)
    {
        for (var i = 1; i < years.Count; i++)
        {
            if (years[i].CumulativePresentValue >= 0 && years[i - 1].CumulativePresentValue < 0)
            {
                var fraction = -years[i - 1].CumulativePresentValue / years[i].PresentValue;
                return (years[i].Year, years[i - 1].Year + fraction);
            }
        }

        return years.Count > 0 && years[0].CumulativePresentValue >= 0 ? (0, 0) : (null, null);
    }

    /// <summary>Finds x in [low, high] where f(x) = 0, or null if f does not change sign on the interval.</summary>
    public static double? Bisect(Func<double, double> f, double low, double high, double tolerance = 1e-9)
    {
        var fLow = f(low);
        var fHigh = f(high);
        if (double.IsNaN(fLow) || double.IsNaN(fHigh) || Math.Sign(fLow) == Math.Sign(fHigh))
        {
            return null;
        }

        for (var i = 0; i < 200 && high - low > tolerance; i++)
        {
            var mid = (low + high) / 2;
            var fMid = f(mid);
            if (Math.Sign(fMid) == Math.Sign(fLow))
            {
                low = mid;
                fLow = fMid;
            }
            else
            {
                high = mid;
            }
        }

        return (low + high) / 2;
    }
}
