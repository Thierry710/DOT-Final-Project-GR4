/* ===== 8d. PUBLIC TRACKING: what anyone sees after scanning a label. No sign-in, stages and dates only. ===== */
function traceCard(t) {
  const verdict = t.stage === FAILED ? ["bad", "x", "This batch did not pass quality inspection."] : t.quality === "Passed" ? ["ok", "shield", `Passed quality inspection${t.checkedAt ? " on " + fmtDate(t.checkedAt) : ""}.`]
    : ["plain", "clock", t.stage === "Delivered" ? "Delivered." : "Quality inspection has not been completed yet."];
  return `<div class="card"><div class="trace-hero"><div><div class="eyebrow">Batch</div><div class="trace-id">${esc(t.id)}</div></div>${badge(t.stage)}</div>
    <div class="verdict ${verdict[0]}">${icon(verdict[1])}<span>${esc(verdict[2])}</span></div>
    ${kv([["Variety", t.variety], ["Quantity", `${fmtNum(t.weight)} ${t.unit}`], ["Grown at", t.origin], ["Harvested", fmtDate(t.harvestDate)]])}
    <h2 style="margin-top:1.6rem">Where it has been</h2>${pipeline(t.stage)}${timeline(t.history, t.stage)}</div>`;
}
const traceForm = (v = "") => `<form class="track-box" id="trackform2" aria-label="Track a batch" style="max-width:none"><label class="sr" for="trackid2">Batch ID</label><input id="trackid2" placeholder="BT-20261206-001" value="${esc(v)}" autocomplete="off" spellcheck="false"><button class="btn">${icon("search")} Track</button></form>`;
async function traceBody(id) {
  try { return traceCard(await api.trace(id)); }
  catch (e) { return `<div class="card">${empty(e.status === 404 || e.status === 400 ? "search" : "alert", e.status === 404 ? "Batch not found" : "Could not look this up", esc(e.message))}</div>`; }
}
function wireTrace(go) { const f = $("#trackform2"); if (f) f.onsubmit = e => { e.preventDefault(); const v = $("#trackid2").value.trim(); if (v) go(v); }; }

// Standalone page for people who are not signed in.
async function showTrace(id) {
  document.title = `Track ${id} · ${BRAND}`;
  $("#app").innerHTML = `<div class="trace-page"><header class="lnav stuck"><div class="wrap">${logo()}<a class="nl" href="#" id="home">Home</a>${themeBtn()}<button class="btn" data-login>Log in</button></div></header>
    <main class="trace-wrap"><h1>Track your coffee</h1><p class="sub" style="margin-bottom:1.2rem">Enter the batch ID printed on the bag, or scan its QR code.</p>${traceForm(id)}<div id="tres" class="mt" style="margin-top:1.4rem">${skeleton(2)}</div></main></div>`;
  $("#home").onclick = e => { e.preventDefault(); showLanding(); };
  document.querySelectorAll("[data-login]").forEach(b => b.onclick = () => { afterLogin = ""; showLogin(); });
  wireTrace(v => { location.hash = "trace-" + v; });
  const res = await traceBody(id); if ($("#tres")) { $("#tres").innerHTML = res; }
}
// Inside the app (signed in).
Object.assign(PAGES, {
  async track() { return {html:`${pageHead("Track a batch", "Look up any batch by its ID, the way a customer would after scanning the label.")}${traceForm()}`, mount: () => wireTrace(v => { location.hash = "trace-" + v; })}; },
  async trace(id) { return {html:`<div class="crumbs"><a href="#track">${icon("left")} Track another batch</a></div>${pageHead("Public view", "This is exactly what a customer sees: stages and dates, no staff names.")}${await traceBody(id)}`}; }
});
