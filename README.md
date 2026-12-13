# Investment Case Analyzer

[![Tests](https://github.com/mohsamy9/investment-case-analyzer/actions/workflows/tests.yml/badge.svg)](https://github.com/mohsamy9/investment-case-analyzer/actions/workflows/tests.yml)

A C# engine and dashboard to evaluate an investment business case: **NPV, IRR, payback**, then **sensitivity analysis, breakeven points, scenarios and Monte Carlo simulation**, to measure how much the decision depends on the assumptions.

It started from a business case I built in Excel during my engineering studies (a telecom operator investing in an international voice switch). The engine reproduces the workbook to the cent, and porting it to code revealed two errors in the original spreadsheet. See the [analysis notes](docs/analysis-notes.md).

**[Live demo](https://investment-case-analyzer.vercel.app)**: the engine runs in your browser, nothing to install.

![Dashboard](docs/dashboard.png)

## Features

- **Financial model in code**: traffic → revenue → interconnect, opex, capex, depreciation, tax → free cash flow → NPV, IRR, discounted payback, peak funding need.
- **Reconciliation with Excel**: automated tests check the engine against the original workbook year by year (NPV 3,589,038.40 €, IRR 16.67%, payback year 9).
- **Sensitivity (tornado chart)**: each assumption moved by ±10/20/30%, ranked by impact on the NPV.
- **Breakeven**: how far each assumption can move before the NPV reaches zero (e.g. prices 6% below plan).
- **Scenarios**: pessimistic, base, optimistic.
- **Monte Carlo simulation**: 10,000 random draws (triangular distributions, seeded so results are reproducible) giving the NPV distribution, percentiles and probability of loss.
- **Interactive dashboard**: sliders on every assumption, everything recalculated instantly; switch between the corrected case and the original Excel figures.

## Tech stack

| Layer | Choice |
|---|---|
| Language / runtime | C# 12, .NET 8 |
| Engine | `CaseAnalyzer.Core` class library, no external dependency; cases stored as JSON resources |
| Algorithms | IRR by Newton-Raphson with bisection fallback; breakeven by bisection; inverse-transform sampling for Monte Carlo |
| Web | ASP.NET Core Minimal API + static dashboard (Chart.js, bundled locally) |
| Browser version | Blazor WebAssembly (.NET 8): same engine and dashboard, no server |
| Tests | xUnit: Excel reconciliation, financial maths, risk analysis |

## Run it

Requirements: [.NET 8 SDK](https://dotnet.microsoft.com/download). Nothing else to install or configure.

```bash
dotnet run --project src/CaseAnalyzer.Web
```

Open the URL shown in the console.

```bash
dotnet test
```

## Run in the browser (WebAssembly)

`CaseAnalyzer.Wasm` runs the same C# engine inside the browser, so the dashboard can be hosted as static files. JavaScript calls .NET directly instead of the API, with the same JSON requests and responses.

```bash
dotnet run --project src/CaseAnalyzer.Wasm
```

To build the static site (no extra workload needed), then serve `out/wwwroot` with any static file server:

```bash
dotnet publish src/CaseAnalyzer.Wasm -c Release -o out
```

`vercel.json` runs this same command on Vercel, after installing the .NET 8 SDK.

## API

Served by `CaseAnalyzer.Web`.

| Method | Route | Description |
|---|---|---|
| GET | `/api/cases` | Built-in business cases |
| GET | `/api/cases/{id}` | Assumptions of a case |
| POST | `/api/analyze` | Full analysis. Body: `caseId`, optional `adjustments` (multipliers, 1 = plan), `sensitivityStep`, `monteCarlo` (runs, seed, ranges) |

Example:

```json
{ "caseId": "telecom-switch", "adjustments": { "prices": 0.95, "opex": 1.05 }, "sensitivityStep": 0.2 }
```

## Project structure

```
src/
  CaseAnalyzer.Core/     Business case model, cash-flow model, metrics, risk analysis
    Cases/               telecom-switch.json (corrected), telecom-switch-excel.json (as in the workbook)
  CaseAnalyzer.Web/      Minimal API and dashboard (wwwroot)
  CaseAnalyzer.Wasm/     The same dashboard with the engine compiled for the browser (static site)
tests/
  CaseAnalyzer.Tests/    Excel reconciliation, metrics and risk tests
docs/
  analysis-notes.md      Model structure, Excel errors found, findings and recommendation
```

## Design choices

- **The model is data, not code**: a business case is a JSON file, so another case can be analysed without touching the engine.
- **Every stress test goes through one model**: sensitivity, breakeven, scenarios and Monte Carlo all apply multipliers to the same cash-flow model, so their results are consistent.
- **Reproducible simulations**: the Monte Carlo seed is fixed, so the same inputs always give the same result.
- **Excel quirks are explicit**: the original workbook's errors are reproduced only in a separate case and flagged, never hidden in the default model.
