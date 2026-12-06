/* ===== 8b. PAGES (part 2): batch lists, queues and the batch detail page ===== */
const inRange = m => m >= MOISTURE.min && m <= MOISTURE.max;
const kv = rows => `<dl class="kv">${rows.filter(r => r[1] !== "" && r[1] != null).map(r => `<dt>${esc(r[0])}</dt><dd>${r[2] ? r[1] : esc(r[1])}</dd>`).join("")}</dl>`;   // r[2] = already-safe HTML

function batchTable(rows, role) {
  return `<div class="card tbl-wrap"><table class="tbl"><thead><tr><th>Batch</th><th>Variety</th><th class="num">Weight</th><th>Origin</th><th>Harvested</th><th>Stage</th><th></th></tr></thead><tbody>${rows.map(b => {
    const s = stepFor(role, b.stage);
    return `<tr><td data-label="Batch"><a class="id" href="#batch-${esc(b.code)}">${esc(b.code)}</a></td><td data-label="Variety">${esc(b.variety)}</td><td data-label="Weight" class="num">${fmtQty(b)}</td><td data-label="Origin">${esc(b.origin)}</td>
      <td data-label="Harvested">${esc(fmtDate(b.harvestDate))}</td><td data-label="Stage">${badge(b.stage)}</td>
      <td class="end">${s ? `<button type="button" class="btn sm" data-step="${esc(b.code)}" data-stage="${esc(b.stage)}">${icon(s.icon)} ${esc(s.label)}</button>` : `<a class="btn ghost sm" href="#batch-${esc(b.code)}">Details</a>`}</td></tr>`; }).join("")}</tbody></table></div>`;
}

Object.assign(PAGES, {
  async batches() {
    const role = session.user.role, b = await api.batches(), own = role === "producer";
    const mineWaiting = x => canMove(role, x.stage), n = f => b.filter(f).length;
    const chips = [["all", "All", b.length], ["active", "In progress", n(stageGroups.active)], ...(["producer", "inspector", "warehouse", "admin"].includes(role) ? [["waiting", "Waiting for me", n(mineWaiting)]] : []), ["done", "Delivered", n(stageGroups.done)], ["failed", "Failed", n(stageGroups.failed)]];
    const state = {q:"", chip:"all"};
    const draw = () => { const q = state.q.toLowerCase(), pick = state.chip === "all" ? () => true : state.chip === "waiting" ? mineWaiting : stageGroups[state.chip];
      const rows = b.filter(x => pick(x) && (!q || `${x.code} ${x.variety} ${x.origin} ${x.producer} ${stageName(x.stage)}`.toLowerCase().includes(q)));
      return rows.length ? batchTable(rows, role) : `<div class="card">${empty("search", "No batches match", "Try a different search or filter.")}</div>`; };
    return {html:`${pageHead(own ? "My batches" : "All batches", own ? "Every batch you registered, and what happens next." : "Every batch in the system, newest first.", own ? `<a class="btn" href="#orders">${icon("plus")} Register a batch</a>` : "")}
      ${b.length ? `${toolbar({search:"Search batch, variety, origin…", chips})}<div id="results">${draw()}</div>` : `<div class="card">${empty("bean", "No batches yet", own ? "Open an order and register your first batch." : "Batches appear here once a producer registers them.", own ? `<a class="btn" href="#orders">See open orders</a>` : "")}</div>`}`,
      mount: () => { current = {state, update: () => { $("#results").innerHTML = draw(); }}; }};
  },

  // Inspector: what is waiting to be sorted and graded.
  async queue() {
    const b = await api.batches(), ready = b.filter(x => x.stage === "Received"), grading = b.filter(x => x.stage === "Sorting"), coming = b.filter(x => x.stage === "InTransit");
    const sec = (title, sub, rows, ic) => `<div class="card" style="margin-bottom:1rem"><h2>${esc(title)} <span class="badge plain">${rows.length}</span></h2><p class="hint">${esc(sub)}</p>${rows.length ? `<div class="list">${rows.map((x, i) => batchCard(x, i)).join("")}</div>` : empty(ic, "Nothing here right now", "")}</div>`;
    return `${pageHead("Sorting queue", "Start sorting when a batch arrives, then grade it: pass or fail.")}
      <div class="tiles">${tile(ready.length, "Ready to sort", "box")}${tile(grading.length, "Waiting for your grade", "scale")}${tile(coming.length, "On the way here", "truck")}</div>
      ${sec("Ready to sort", "These batches have been received at the warehouse.", ready, "box")}${sec("Being graded", "Sorting has started. Give each one a pass or a fail.", grading, "scale")}`;
  },

  // Warehouse: everything it can move forward, grouped by what it will do.
  async stages() {
    const b = await api.batches(), order = ["InTransit", "Processed", "Passed", "Packed", "Stored", "Exported"];
    const groups = order.map(s => ({s, step:STEPS[s], rows:b.filter(x => x.stage === s)})), total = groups.reduce((a, g) => a + g.rows.length, 0);
    return `${pageHead("Stage updates", "Everything waiting for the warehouse, grouped by the next step.")}
      <div class="chips" style="margin-bottom:1.2rem" role="group" aria-label="Jump to a step">${groups.map(g => `<a class="chip" href="#stg-${g.s}" data-jump="stg-${g.s}">${esc(g.step.label)}<small>${g.rows.length}</small></a>`).join("")}</div>
      ${total ? groups.filter(g => g.rows.length).map(g => `<div class="card" id="stg-${g.s}" style="margin-bottom:1rem"><h2>${icon(g.step.icon)} ${esc(g.step.label)} <span class="badge plain">${g.rows.length}</span></h2><p class="hint">Moves a batch from <b>${esc(stageName(g.s))}</b> to <b>${esc(stageName(g.step.to))}</b></p>
        <div class="list">${g.rows.map((x, i) => batchCard(x, i)).join("")}</div></div>`).join("") : `<div class="card">${empty("checkc", "All caught up", "No batches are waiting for the warehouse right now.")}</div>`}`;
  },

  async batch(id) {
    const role = session.user.role, b = await api.batch(id).catch(e => { if (e.status === 404) return null; throw e; });
    if (!b) return empty("search", "Batch not found", "There is no batch with that ID, or it isn’t one of yours.", `<a class="btn" href="#batches">Back to batches</a>`);
    const s = stepFor(role, b.stage), p = b.processing, q = b.quality, st = b.storage, back = (MENU[session.user.role].find(m => ["batches", "queue", "stages"].includes(m[0])) || ["overview"])[0];
    const info = kv([["Order", role === "admin" ? `<a class="plainlink" href="#order-${esc(b.orderId)}">Order ${esc(b.orderId)}</a>` : `Order ${esc(b.orderId)}`, true], ["Variety", b.variety], ["Quantity", `${fmtNum(b.weight)} ${b.unit}`], ["Grown at", b.origin], ["Harvested", fmtDate(b.harvestDate)], ["Registered by", b.producer], ["Registered on", fmtDate(b.createdAt)]]);
    const proc = p ? kv([["Method", p.method], ["Started", fmtDate(p.start)], ["Finished", fmtDate(p.end)], ["Output weight", `${fmtNum(p.weight)} kg`], ["Moisture", `${fmtNum(p.moisture)} % ${inRange(p.moisture) ? `<span class="badge ok">${icon("check")} In range</span>` : `<span class="badge bad">${icon("x")} Outside ${MOISTURE.min}–${MOISTURE.max} %</span>`}`, true], ["Facility", p.facility]]) : `<p class="hint">Processing has not been recorded yet.</p>`;
    const insp = q ? kv([["Result", q.result === "Passed" ? `<span class="badge ok">${icon("check")} Passed</span>` : `<span class="badge bad">${icon("x")} Failed</span>`, true], ["Grade", q.grade], ["Remarks", q.remarks], ["Inspector", q.inspector], ["Checked", fmtWhen(q.at, q.time)]]) : `<p class="hint">Not inspected yet.</p>`;
    const store = st ? kv([["Location", st.location], ["Stored", fmtDate(st.storedAt)], ["Left the warehouse", fmtDate(st.dispatchedAt)], ["Handled by", st.operator]]) : `<p class="hint">Not in storage yet.</p>`;
    const link = traceLink(b.code);
    return {html:`<div class="crumbs"><a href="#${back}">${icon("left")} Back</a></div>
      ${pageHead(b.code, `${esc(b.variety)} · ${fmtQty(b)} · ${esc(b.origin)}`, `${badge(b.stage)}${s ? `<button type="button" class="btn" data-step="${esc(b.code)}" data-stage="${esc(b.stage)}">${icon(s.icon)} ${esc(s.label)}</button>` : ""}<button type="button" class="btn ghost" data-label="${esc(b.code)}">${icon("qr")} Label &amp; QR</button>`)}
      <div class="card"><h2>Progress</h2>${pipeline(b.stage)}<p class="hint" style="margin:.9rem 0 0">${b.stage === FAILED ? "This batch failed inspection. It stops here." : b.stage === "Delivered" ? "This batch has been delivered." : `Next: <b>${esc(STEPS[b.stage].label)}</b>, done by ${esc(whoMoves(b.stage))}.`}</p></div>
      <div class="split" style="margin-top:1rem"><div class="grid2" style="align-items:start"><div class="card"><h2>Batch</h2>${info}</div><div class="card"><h2>Processing</h2>${proc}</div><div class="card"><h2>Inspection</h2>${insp}</div><div class="card"><h2>Storage</h2>${store}</div></div>
        <div style="display:grid;gap:1rem"><div class="card"><h2>History</h2>${timeline(b.events, b.stage)}</div>
        <div class="card"><h2>Public tracking</h2><div style="display:flex;gap:1rem;align-items:center"><div style="width:96px;flex:none;background:#fff;border-radius:10px;padding:4px;line-height:0">${QR.svg(link, {label:"QR code for batch " + b.code})}</div><div><p class="hint" style="margin:0 0 .6rem">Anyone with this link sees stages and dates only.</p><button type="button" class="btn ghost sm" data-copy="${esc(link)}">${icon("link")} Copy link</button></div></div></div></div></div>`};
  }
});

// The printable label with the QR code.
async function openLabel(id) {
  let b; try { b = await api.batch(id); } catch (e) { return toast(e.message, true); }
  const link = traceLink(b.code), svg = QR.svg(link, {label:"QR code for batch " + b.code, margin:1});
  await dialog({title:"Batch label", wide:true, body:`<div class="label-print"><div class="label"><div class="qr">${svg}</div><div>${logo("inline")}<div class="lid">${esc(b.code)}</div>
    <div class="lsub">${esc(b.variety)} · ${esc(fmtNum(b.weight))} ${esc(b.unit)}<br>${esc(b.origin)} · harvested ${esc(fmtDate(b.harvestDate))}</div><div class="lscan">Scan to track this coffee</div></div></div></div>
    <p class="hint" style="margin-top:.8rem">The code opens <b>${esc(link)}</b>. It shows stages and dates only.</p>`,
    actions:`<button type="button" class="btn ghost" data-copy="${esc(link)}">${icon("link")} Copy link</button><button type="button" class="btn ghost" data-dl>${icon("download")} Download</button><button type="button" class="btn" data-print>${icon("print")} Print</button>`,
    onMount: d => { d.querySelector("[data-print]").onclick = () => print();
      d.querySelector("[data-dl]").onclick = () => { const a = document.createElement("a"); a.href = URL.createObjectURL(new Blob([svg], {type:"image/svg+xml"})); a.download = `${b.code}-qr.svg`; a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 1000); }; }});
}
