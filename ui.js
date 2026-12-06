/* ===== 5. SMALL HELPERS ===== */
const $ = s => document.querySelector(s);
const esc = t => String(t).replace(/[&<>"]/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;"}[c]));
function badge(stage) {
  if (stage === FAILED) return `<span class="badge bad"><span aria-hidden="true">✕</span> Failed</span>`;
  if (stage === "Delivered" || stage === "Passed") return `<span class="badge"><span aria-hidden="true">✓</span> ${esc(stageName(stage))}</span>`;
  if (stage === "Sorting") return `<span class="badge warn"><span aria-hidden="true">!</span> Sorting, waiting for grading</span>`;
  return `<span class="badge plain"><span aria-hidden="true">◐</span> ${esc(stageName(stage))}</span>`;
}
// Errors stay longer than good news, because they can be long (for example the moisture message).
function toast(msg, bad = false) {
  const t = document.createElement("div"); t.className = "toast"; t.setAttribute("role", bad ? "alert" : "status"); t.textContent = msg;
  document.body.append(t); setTimeout(() => t.remove(), bad ? 8000 : 2500);
}
const tile = (n, label) => `<div class="card tile"><b>${n}</b><span>${label}</span></div>`;
const batchRow = (b, actions = "") => `<div class="card row"><div class="info"><strong>${esc(b.code)}</strong> · ${esc(b.variety)}${b.weight ? `, ${esc(b.weight)} ${esc(b.unit)}` : ""}<br>${badge(b.stage)}</div><div>${actions}</div></div>`;

/* ===== light / dark mode: the choice is remembered on this device (the only thing saved in the browser) ===== */
const isDark = () => document.documentElement.dataset.theme ? document.documentElement.dataset.theme === "dark" : matchMedia("(prefers-color-scheme:dark)").matches;
const themeLabel = () => isDark() ? "☀ Light mode" : "☾ Dark mode";
const themeBtn = () => `<button type="button" class="btn ghost theme-btn">${themeLabel()}</button>`;
function setTheme(t) {
  document.documentElement.dataset.theme = t;
  try { localStorage.setItem("theme", t); } catch (e) { /* private mode: just skip saving */ }
  document.querySelectorAll(".theme-btn").forEach(b => { b.textContent = themeLabel(); });
}
try { const t = localStorage.getItem("theme"); if (t === "dark" || t === "light") document.documentElement.dataset.theme = t; } catch (e) { /* nothing saved */ }
