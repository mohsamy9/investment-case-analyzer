using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CaseAnalyzer.Core;
using Microsoft.JSInterop;

namespace CaseAnalyzer.Wasm;

/// <summary>
/// Methods called from JavaScript. They take and return the same JSON as the API of CaseAnalyzer.Web;
/// a refused request returns { "error": "..." }, like the body of a 400 response.
/// </summary>
public static class AnalysisInterop
{
    // Same settings as ASP.NET Core, including its escaping rules.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    // Business cases shipped with the engine.
    private static readonly Dictionary<string, BusinessCase> Cases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["telecom-switch"] = BusinessCase.LoadBuiltIn("telecom-switch"),
        ["telecom-switch-excel"] = BusinessCase.LoadBuiltIn("telecom-switch-excel")
    };

    /// <summary>Same response as GET /api/cases.</summary>
    [JSInvokable]
    public static string ListCases() =>
        ToJson(Cases.Select(c => new { id = c.Key, c.Value.Name, c.Value.Description }));

    /// <summary>Same request and response as POST /api/analyze.</summary>
    [JSInvokable]
    public static string Analyze(string requestJson)
    {
        AnalyzeRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<AnalyzeRequest>(requestJson, JsonOptions);
        }
        catch (JsonException)
        {
            request = null;
        }

        if (request is null) return Error("The request is not valid.");

        if (!Cases.TryGetValue(request.CaseId ?? "telecom-switch", out var businessCase))
        {
            return Error($"Unknown case '{request.CaseId}'.");
        }

        var adjustments = request.Adjustments ?? Adjustments.None;
        var errors = Validate(request, adjustments);
        if (errors.Count > 0) return Error(string.Join(" ", errors));

        return ToJson(Analyzer.Run(businessCase, adjustments, request.SensitivityStep ?? 0.2, request.MonteCarlo ?? new MonteCarloOptions()));
    }

    private static string ToJson<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    private static string Error(string message) => ToJson(new { error = message });

    // Same rules as CaseAnalyzer.Web/Program.cs.
    private static List<string> Validate(AnalyzeRequest request, Adjustments a)
    {
        var errors = new List<string>();
        double[] factors = { a.Traffic, a.Prices, a.InterconnectCost, a.Opex, a.Capex, a.DiscountRate, a.TaxRate };
        if (factors.Any(f => f is <= 0 or > 5 || double.IsNaN(f)))
            errors.Add("Each adjustment must be a multiplier between 0 and 5.");

        if (request.SensitivityStep is { } step && step is <= 0 or >= 1)
            errors.Add("The sensitivity step must be between 0 and 1 (e.g. 0.2 for ±20%).");

        if (request.MonteCarlo is { } mc)
        {
            if (mc.Runs is < 100 or > 50_000)
                errors.Add("Monte Carlo runs must be between 100 and 50,000.");
            foreach (var (name, t) in new[] { ("traffic", mc.Traffic), ("prices", mc.Prices), ("opex", mc.Opex), ("capex", mc.Capex) })
            {
                if (!(t.Min > 0 && t.Min <= t.Mode && t.Mode <= t.Max && t.Max > t.Min))
                    errors.Add($"Monte Carlo range for {name} must satisfy 0 < min <= mode <= max and min < max.");
            }
        }

        return errors;
    }
}

public sealed record AnalyzeRequest(string? CaseId, Adjustments? Adjustments, double? SensitivityStep, MonteCarloOptions? MonteCarlo);
