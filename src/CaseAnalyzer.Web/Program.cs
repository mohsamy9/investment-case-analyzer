using CaseAnalyzer.Core;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

// Business cases shipped with the engine.
var cases = new Dictionary<string, BusinessCase>(StringComparer.OrdinalIgnoreCase)
{
    ["telecom-switch"] = BusinessCase.LoadBuiltIn("telecom-switch"),
    ["telecom-switch-excel"] = BusinessCase.LoadBuiltIn("telecom-switch-excel")
};

var api = app.MapGroup("/api");

api.MapGet("/cases", () => cases.Select(c => new { id = c.Key, c.Value.Name, c.Value.Description }));

api.MapGet("/cases/{id}", (string id) =>
    cases.TryGetValue(id, out var c) ? Results.Ok(c) : Results.NotFound());

// Runs the full analysis with the assumptions chosen on the dashboard.
api.MapPost("/analyze", (AnalyzeRequest request) =>
{
    if (!cases.TryGetValue(request.CaseId ?? "telecom-switch", out var businessCase))
    {
        return Results.BadRequest(new { error = $"Unknown case '{request.CaseId}'." });
    }

    var adjustments = request.Adjustments ?? Adjustments.None;
    var errors = Validate(request, adjustments);
    if (errors.Count > 0)
    {
        return Results.BadRequest(new { error = string.Join(" ", errors) });
    }

    var result = Analyzer.Run(businessCase, adjustments, request.SensitivityStep ?? 0.2, request.MonteCarlo ?? new MonteCarloOptions());
    return Results.Ok(result);
});

app.Run();

static List<string> Validate(AnalyzeRequest request, Adjustments a)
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

public sealed record AnalyzeRequest(string? CaseId, Adjustments? Adjustments, double? SensitivityStep, MonteCarloOptions? MonteCarlo);

// Exposed for integration tests (WebApplicationFactory<Program>).
public partial class Program;
