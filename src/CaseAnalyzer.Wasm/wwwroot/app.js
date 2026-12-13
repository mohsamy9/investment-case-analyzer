"use strict";

const GREEN = "#006a4e", RED = "#c0392b", BLUE = "#2f5d8a", GREY = "#9aa5b1";
const BASE_RATES = { discountRate: 10, taxRate: 28 };
const charts = {};
let baseNpv = null;
let timer = null;

const eur = v => `${(v / 1e6).toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} M€`;
const keur = v => { const k = Math.round(v / 1000); return (k === 0 ? 0 : k).toLocaleString("en-US"); };
const pct = (v, d = 1) => v == null ? "n/a" : `${(v * 100).toFixed(d)}%`;
const signedPct = v => `${v > 0 ? "+" : ""}${Math.round(v * 100)}%`;

// ---------- inputs ----------

function readAdjustments() {
  const a = {};
  document.querySelectorAll(".slider").forEach(s => {
    const key = s.dataset.key;
    const value = Number(s.querySelector("input").value);
    a[key] = s.classList.contains("rate") ? Math.max(value, 0.0001) / BASE_RATES[key] : 1 + value / 100;
  });
  return a;
}

function readMonteCarlo() {
  const mc = { runs: Number(document.getElementById("runs").value), seed: 42 };
  document.querySelectorAll(".mc-inputs tbody tr").forEach(row => {
    const [low, high] = [...row.querySelectorAll("input")].map(i => 1 + Number(i.value) / 100);
    mc[row.dataset.key] = { min: low, mode: 1, max: high };
  });
  return mc;
}

function refreshSliderLabels() {
  document.querySelectorAll(".slider").forEach(s => {
    const v = Number(s.querySelector("input").value);
    s.querySelector("output").textContent = s.classList.contains("rate") ? `${v}%` : `${v > 0 ? "+" : ""}${v}%`;
  });
}

function schedule() {
  refreshSliderLabels();
  clearTimeout(timer);
  timer = setTimeout(analyze, 150);
}

document.querySelectorAll("#assumptions input, #assumptions select").forEach(el => el.addEventListener("input", schedule));
document.getElementById("case-select").addEventListener("change", () => { baseNpv = null; analyze(); });
document.getElementById("reset").addEventListener("click", () => {
  document.querySelectorAll(".slider").forEach(s => {
    const input = s.querySelector("input");
    input.value = s.classList.contains("rate") ? BASE_RATES[s.dataset.key] : 0;
  });
  schedule();
});

// ---------- .NET engine (WebAssembly) ----------

const callEngine = async (method, ...args) =>
  JSON.parse(await DotNet.invokeMethodAsync("CaseAnalyzer.Wasm", method, ...args));

// ---------- analysis ----------

async function analyze() {
  const error = document.getElementById("error");
  try {
    const body = await callEngine("Analyze", JSON.stringify({
      caseId: document.getElementById("case-select").value,
      adjustments: readAdjustments(),
      sensitivityStep: Number(document.getElementById("step").value),
      monteCarlo: readMonteCarlo()
    }));
    if (body.error) throw new Error(body.error);
    error.hidden = true;
    render(body);
  } catch (e) {
    error.textContent = e.message;
    error.hidden = false;
  }
}

function render(r) {
  if (baseNpv === null) baseNpv = r.metrics.npv;
  document.getElementById("case-description").textContent = r.caseDescription;
  renderKpis(r);
  renderCashFlows(r);
  renderTornado(r);
  renderBreakeven(r);
  renderScenarios(r);
  renderMonteCarlo(r);
  renderYears(r);
}

function renderKpis(r) {
  const m = r.metrics, mc = r.monteCarlo;
  const delta = m.npv - baseNpv;
  const deltaText = Math.abs(delta) < 1 ? "as planned" : `${delta > 0 ? "+" : ""}${eur(delta)} vs plan`;
  const payback = m.paybackYears == null ? "never" : `${m.paybackYears.toFixed(1)} yrs`;
  document.getElementById("kpis").innerHTML = [
    kpi(eur(m.npv), `NPV at ${pct(r.discountRate)}`, m.npv >= 0 ? "good" : "bad", deltaText),
    kpi(pct(m.irr), "IRR", m.irr != null && m.irr >= r.discountRate ? "good" : "bad", `hurdle ${pct(r.discountRate)}`),
    kpi(payback, "Discounted payback", m.paybackYear != null && m.paybackYear <= 7 ? "good" : "bad", m.paybackYear == null ? "" : `positive in year ${m.paybackYear}`),
    kpi(eur(m.peakFunding), "Peak funding need", "", "lowest cumulative discounted cash"),
    kpi(pct(mc.probabilityOfLoss), "Probability of loss", mc.probabilityOfLoss < 0.2 ? "good" : "bad", `${mc.runs.toLocaleString("en-US")} simulations`)
  ].join("");
}

function kpi(value, label, tone, sub) {
  return `<div class="kpi"><div class="value ${tone}">${value}</div><div class="label">${label}</div><div class="delta muted">${sub}</div></div>`;
}

function upsert(id, config) {
  if (charts[id]) {
    charts[id].data = config.data;
    charts[id].options = config.options;
    charts[id].update("none");
  } else {
    charts[id] = new Chart(document.getElementById(id), config);
  }
}

const moneyAxis = { ticks: { callback: v => `${(v / 1e6).toFixed(1)} M€` }, grid: { color: "#eef0f3" } };

function renderCashFlows(r) {
  upsert("cashflow-chart", {
    data: {
      labels: r.years.map(y => `Y${y.year}`),
      datasets: [
        { type: "bar", label: "Free cash flow", data: r.years.map(y => y.freeCashFlow), backgroundColor: r.years.map(y => y.freeCashFlow >= 0 ? GREEN : RED), order: 2 },
        { type: "line", label: "Cumulative discounted cash flow", data: r.years.map(y => y.cumulativePresentValue), borderColor: BLUE, backgroundColor: BLUE, tension: 0.2, order: 1 }
      ]
    },
    options: {
      maintainAspectRatio: false,
      animation: false,
      scales: { y: moneyAxis },
      plugins: {
        legend: {
          labels: {
            generateLabels: () => [
              { text: "Free cash flow", fillStyle: GREEN, strokeStyle: GREEN, datasetIndex: 0 },
              { text: "Cumulative discounted cash flow", fillStyle: BLUE, strokeStyle: BLUE, datasetIndex: 1 }
            ]
          }
        },
        tooltip: { callbacks: { label: c => `${c.dataset.label}: ${eur(c.raw)}` } }
      }
    }
  });
}

function renderTornado(r) {
  const npv = r.metrics.npv;
  const step = Number(document.getElementById("step").value);
  document.getElementById("tornado-caption").textContent =
    `NPV when each assumption moves by ±${Math.round(step * 100)}%, the others staying at their current value. Longest bars matter most.`;
  upsert("tornado-chart", {
    type: "bar",
    data: {
      labels: r.tornado.map(b => b.driver),
      datasets: [
        { label: `-${Math.round(step * 100)}%`, data: r.tornado.map(b => [npv, b.npvAtLow]), backgroundColor: r.tornado.map(b => b.npvAtLow < npv ? RED : GREEN) },
        { label: `+${Math.round(step * 100)}%`, data: r.tornado.map(b => [npv, b.npvAtHigh]), backgroundColor: r.tornado.map(b => b.npvAtHigh < npv ? RED : GREEN) }
      ]
    },
    options: {
      indexAxis: "y",
      maintainAspectRatio: false,
      animation: false,
      scales: { x: moneyAxis, y: { stacked: true } },
      plugins: {
        legend: { display: false },
        tooltip: { callbacks: { label: c => `${c.dataset.label}: NPV ${eur(c.raw[1])}` } }
      }
    }
  });
}

function renderBreakeven(r) {
  const words = {
    "Traffic": ["below", "above"], "Prices": ["below", "above"],
    "Interconnect cost": ["below", "above"], "Opex": ["below", "above"], "Capex": ["below", "above"],
    "Discount rate": ["below", "above"], "Tax rate": ["below", "above"]
  };
  document.querySelector("#breakeven tbody").innerHTML = r.breakevens.map(b => {
    if (b.changeAtZeroNpv == null) return `<tr><td>${b.driver}</td><td class="num muted">no breakeven in range</td></tr>`;
    const [down, up] = words[b.driver] || ["below", "above"];
    const text = `${Math.abs(b.changeAtZeroNpv * 100).toFixed(1)}% ${b.changeAtZeroNpv < 0 ? down : up} current value`;
    const tight = Math.abs(b.changeAtZeroNpv) < 0.1;
    return `<tr><td>${b.driver}</td><td class="num ${tight ? "bad" : ""}">${text}</td></tr>`;
  }).join("");
}

function renderScenarios(r) {
  document.querySelector("#scenarios tbody").innerHTML = r.scenarios.map(s =>
    `<tr><td>${s.name}</td><td class="num ${s.npv >= 0 ? "good" : "bad"}">${eur(s.npv)}</td><td class="num">${pct(s.irr)}</td><td class="num">${s.paybackYear == null ? "never" : `year ${s.paybackYear}`}</td></tr>`
  ).join("");
}

function renderMonteCarlo(r) {
  const mc = r.monteCarlo;
  document.getElementById("mc-caption").textContent =
    `${mc.runs.toLocaleString("en-US")} random draws of traffic, prices, opex and capex. ` +
    `Mean NPV ${eur(mc.meanNpv)}, 90% of outcomes between ${eur(mc.p5)} and ${eur(mc.p95)}, ` +
    `probability of losing money ${pct(mc.probabilityOfLoss)}.`;
  upsert("mc-chart", {
    type: "bar",
    data: {
      labels: mc.histogram.map(b => eur((b.from + b.to) / 2)),
      datasets: [{ label: "Simulations", data: mc.histogram.map(b => b.count), backgroundColor: mc.histogram.map(b => (b.from + b.to) / 2 < 0 ? RED : GREEN), barPercentage: 1, categoryPercentage: 0.95 }]
    },
    options: {
      maintainAspectRatio: false,
      animation: false,
      scales: { x: { ticks: { maxRotation: 0, autoSkip: true, maxTicksLimit: 8 } }, y: { title: { display: true, text: "Simulations" } } },
      plugins: { legend: { display: false }, tooltip: { callbacks: { title: c => `NPV around ${c[0].label}` } } }
    }
  });
}

function renderYears(r) {
  const rows = [
    ["Traffic (M minutes)", y => (y.trafficMinutes / 1e6).toLocaleString("en-US", { maximumFractionDigits: 0 })],
    ["Gross revenue", y => keur(y.grossRevenue)],
    ["Interconnect cost", y => keur(-y.interconnectCost)],
    ["Sales", y => keur(y.sales)],
    ["Opex", y => keur(-y.opex)],
    ["Pre-tax profit", y => keur(y.preTaxProfit)],
    ["Depreciation", y => keur(y.depreciation)],
    ["Tax", y => keur(-y.tax)],
    ["Capex", y => keur(-y.capex)],
    ["Free cash flow", y => keur(y.freeCashFlow)],
    ["Present value", y => keur(y.presentValue)],
    ["Cumulative PV", y => keur(y.cumulativePresentValue)]
  ];
  const head = `<thead><tr><th></th>${r.years.map(y => `<th class="num">Y${y.year}</th>`).join("")}</tr></thead>`;
  const body = rows.map(([label, f], i) =>
    `<tr class="${i === 9 ? "total" : ""}"><td>${label}</td>${r.years.map(y => `<td class="num">${f(y)}</td>`).join("")}</tr>`
  ).join("");
  document.getElementById("years").innerHTML = head + `<tbody>${body}</tbody>`;
}

// ---------- start ----------

(async () => {
  refreshSliderLabels();
  const loading = document.getElementById("loading");
  let cases;
  try {
    await Blazor.start();
    cases = await callEngine("ListCases");
  } catch (e) {
    console.error(e);
    loading.textContent = "The .NET runtime could not start. Reload the page, or try a recent browser with WebAssembly enabled.";
    loading.className = "error";
    return;
  }
  document.getElementById("case-select").innerHTML = cases
    .map(c => `<option value="${c.id}">${c.name}</option>`).join("");
  await analyze();
  loading.hidden = true;
  const layout = document.querySelector(".layout");
  layout.inert = false;
  layout.removeAttribute("aria-busy");
})();
