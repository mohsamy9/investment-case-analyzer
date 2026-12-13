# Analysis notes

## 1. Starting point

During my engineering studies I built, in Excel, the business case of a telecom operator investing in an international voice switch abroad: 10-year cash flows, NPV at 10%, IRR and payback. My conclusion at the time was: *potentially profitable, but based on optimistic assumptions on sales growth and cost control*.

That conclusion was qualitative. This project turns the model into code so that the dependence on assumptions can be **measured**.

## 2. Model structure

| Block | Logic |
|---|---|
| Traffic | Minutes per year, from 120 M (year 1) to 1 bn (year 10) |
| Gross revenue | Half the minutes at the local price, half at the international price; both prices fall 4% a year |
| Interconnect | Amount paid to other operators per minute carried, falling 6% a year |
| Sales | Gross revenue - interconnect |
| Opex | Maintenance, hosting, set-up fees, operations (falling 4% a year), G&A (15% of sales), leased lines driven by the number of interface cards |
| Capex | Hardware, software, licence in year 0; interface cards in years 4 to 9 |
| Tax | (Pre-tax profit - depreciation) x 28%; a loss gives a tax credit, as in the original model |
| Free cash flow | Pre-tax profit - tax - capex |
| Decision indicators | NPV at 10%, IRR, discounted payback, peak funding need |

## 3. Reconciliation with the Excel workbook

The engine reproduces the workbook year by year (sales, opex, free cash flow) and its results: **NPV 3,589,038.40 €, IRR 16.67%, payback in year 9**. These checks are automated in `tests/CaseAnalyzer.Tests/ExcelReconciliationTests.cs`.

Porting the model to code revealed **two errors in the original workbook**:

1. **Year-10 hosting cost typed as text.** The cell contains `300000-` instead of `300000`. Excel ignores text in a sum, so the year-10 hosting cost was counted as 0. Impact: NPV overstated by about 79 k€ (300,000 x (1 - 28%) / 1.1^10).
2. **Number of cards added to the costs.** The OPEX total sums a range that also includes the row counting interface cards (a quantity, not euros). Impact: a few hundred euros a year, negligible, but the model mixes units.

Both are kept in the built-in case *original Excel figures* (to prove the reconciliation) and fixed in the default case. Corrected NPV: **3.51 M€**, IRR 16.6%.

## 4. What the risk analysis shows

| Finding | Detail |
|---|---|
| Prices are the key risk | A **6% fall in prices** below plan is enough to bring the NPV to zero. Prices also have the widest bar in the sensitivity chart. |
| Opex comes next | Opex **9% above plan** brings the NPV to zero. |
| Traffic matters less than expected | Traffic can fall about **21%** before the NPV reaches zero, because part of the costs (interconnect, lines, G&A) moves with traffic. |
| Payback is late | The project only pays back at the end of year 8 (discounted), with a peak funding need of 7.95 M€. |
| Scenarios | Pessimistic: NPV -9.3 M€, the project never pays back. Optimistic: NPV +11.1 M€, payback in year 6. |
| Monte Carlo | With traffic ±20%, prices ±10%, opex ±10% and capex -5%/+15%, the probability of losing money is about **17%**. |

**Recommendation that follows:** the decision depends far more on the pricing assumption than on the traffic forecast. Before investing, the operator should secure prices (contracts with minimum rates or volume commitments) and set a review point if prices fall more than about 5% below plan.

The Monte Carlo ranges are my own illustrative assumptions; they can be changed on the dashboard.
