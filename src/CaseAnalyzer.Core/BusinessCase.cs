using System.Reflection;
using System.Text.Json;

namespace CaseAnalyzer.Core;

/// <summary>A value that starts at <see cref="Start"/> in year 1 and changes by <see cref="AnnualChange"/> each year after.</summary>
public sealed record Curve(double Start, double AnnualChange)
{
    public double At(int year) => year < 1 ? 0 : Start * Math.Pow(1 + AnnualChange, year - 1);
}

/// <summary>A cost line with one amount per year, from year 0 to the last year.</summary>
public sealed record CostLine(string Name, double[] Amounts);

/// <summary>Leased line cost, driven by the number of interface cards in use.</summary>
public sealed record LinkCost(string Name, double CostPerCard, double ShareOfCards, double AnnualChange);

/// <summary>
/// Assumptions of an investment business case: an international voice switch that buys
/// and resells call minutes. Year 0 is the investment year; years 1..N are operations.
/// </summary>
public sealed record BusinessCase
{
    public required string Name { get; init; }
    public string Description { get; init; } = string.Empty;
    public required int Years { get; init; }
    public required double DiscountRate { get; init; }
    public required double TaxRate { get; init; }

    /// <summary>Minutes of traffic for years 1..N (length N).</summary>
    public required double[] TrafficMinutes { get; init; }

    /// <summary>Share of traffic billed at the local price; the rest is billed at the international price.</summary>
    public required double LocalTrafficShare { get; init; }
    public required Curve LocalPricePerMinute { get; init; }
    public required Curve InternationalPricePerMinute { get; init; }

    /// <summary>Amount paid back to other operators for every minute carried.</summary>
    public required Curve InterconnectCostPerMinute { get; init; }

    /// <summary>Investment lines, one amount per year from year 0 (length N+1).</summary>
    public required CostLine[] Capex { get; init; }

    /// <summary>Tax depreciation per year from year 0 (length N+1).</summary>
    public required double[] Depreciation { get; init; }

    /// <summary>Operating costs given year by year (maintenance, hosting, one-off fees...).</summary>
    public required CostLine[] FixedOpex { get; init; }

    /// <summary>Running cost of operating the switch, from year 1.</summary>
    public required Curve OperationsCost { get; init; }

    /// <summary>General and administrative costs as a share of net sales.</summary>
    public required double GnaShareOfSales { get; init; }

    /// <summary>Interface cards needed per million minutes of traffic.</summary>
    public required double CardsPerMillionMinutes { get; init; }
    public required LinkCost[] Links { get; init; }

    /// <summary>
    /// Reproduces a quirk of the original workbook: the OPEX total range also summed the row that counts
    /// interface cards (a number of cards, not euros). Only true in the "original Excel figures" case.
    /// </summary>
    public bool AddCardCountToOpex { get; init; }

    /// <summary>Checks that every series has the right length. Returns an empty list when the case is valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Years < 1) errors.Add("Years must be at least 1.");
        if (TrafficMinutes.Length != Years) errors.Add($"TrafficMinutes must have {Years} values (years 1..{Years}).");
        if (Depreciation.Length != Years + 1) errors.Add($"Depreciation must have {Years + 1} values (years 0..{Years}).");
        foreach (var line in Capex.Concat(FixedOpex))
        {
            if (line.Amounts.Length != Years + 1) errors.Add($"'{line.Name}' must have {Years + 1} values (years 0..{Years}).");
        }
        if (DiscountRate <= -1) errors.Add("DiscountRate must be above -100%.");
        if (LocalTrafficShare is < 0 or > 1) errors.Add("LocalTrafficShare must be between 0 and 1.");
        return errors;
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static BusinessCase FromJson(string json) =>
        JsonSerializer.Deserialize<BusinessCase>(json, JsonOptions) ?? throw new InvalidDataException("Empty business case.");

    /// <summary>Loads one of the cases shipped with the library ("telecom-switch" or "telecom-switch-excel").</summary>
    public static BusinessCase LoadBuiltIn(string name)
    {
        var resource = $"CaseAnalyzer.Core.Cases.{name}.json";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
            ?? throw new ArgumentException($"Unknown built-in case '{name}'.", nameof(name));
        using var reader = new StreamReader(stream);
        return FromJson(reader.ReadToEnd());
    }
}
