/* ===== 8. PAGES (part 1): overview, orders, order detail, place an order ===== */
const orderLine = o => `<span class="t">Order ${esc(o.id)} · ${esc(o.variety)}, ${fmtQty(o)}</span>`;
const stageGroups = {active:b => b.stage !== "Delivered" && b.stage !== FAILED, done:b => b.stage === "Delivered", failed:b => b.stage === FAILED};

// A row for one batch with its action button(s).
function batchCard(b, i = 0, showProducer = false) {
  const s = stepFor(session.user.role, b.stage);
  return `<div class="card item row" style="--i:${i}"><div class="info"><a class="t plainlink" href="#batch-${esc(b.code)}" style="text-decoration:none">${esc(b.code)}</a> ${badge(b.stage)}
    <div class="meta"><span>${icon("bean")}${esc(b.variety)} · ${fmtQty(b)}</span><span>${icon("pin")}${esc(b.origin)}</span>${showProducer && b.producer ? `<span>${icon("user")}${esc(b.producer)}</span>` : ""}</div></div>
    <div class="actions">${s ? `<button type="button" class="btn sm" data-step="${esc(b.code)}" data-stage="${esc(b.stage)}">${icon(s.icon)} ${esc(s.label)}</button>` : ""}<a class="btn ghost sm" href="#batch-${esc(b.code)}">Details</a></div></div>`;
}
function orderCard(o, i = 0, who = "") {
  const role = session.user.role, canCancel = (role === "client" || role === "admin") && o.status === "Open";
  return `<div class="card item row" style="--i:${i}"><div class="info">${orderLine(o)} ${orderBadge(o)}
    <div class="meta"><span>${icon("calendar")}Needed by ${esc(fmtDate(o.requestedDate))}${o.status === "Open" || o.status === "Fulfilling" ? ` (${esc(dueText(o.requestedDate))})` : ""}</span><span>${icon("bean")}${o.batchCount} batch${o.batchCount === 1 ? "" : "es"}</span>${who ? `<span>${icon("user")}${esc(who)}</span>` : ""}</div></div>
    <div class="actions">${canCancel ? `<button type="button" class="btn ghost sm" data-cancel="${esc(o.id)}">Cancel order</button>` : ""}<a class="btn sm" href="#order-${esc(o.id)}">See progress</a></div></div>`;
}

const PAGES = {
  async overview() {
    const u = session.user, r = u.role;
    const [o, b, users, audit] = await Promise.all([["client", "producer", "admin"].includes(r) ? api.orders() : [], r !== "client" ? api.batches() : [], r === "admin" ? api.users() : [], r === "admin" ? api.auditLogs({pageSize:6}) : null]);
    const n = f => b.filter(f).length, mine = (...st) => n(x => st.includes(x.stage)), os = (...st) => o.filter(x => st.includes(x.status)).length;
    const tiles = {
      client:[tile(o.length, "My orders", "orders"), tile(os("Open"), "Waiting for a producer", "clock"), tile(os("Fulfilling"), "In progress", "truck"), tile(os("Completed"), "Completed", "checkc")],
      producer:[tile(os("Open", "Fulfilling"), "Open orders", "orders"), tile(b.length, "My batches", "bean"), tile(mine("Harvested", "Processed"), "Waiting for me", "clock"), tile(mine(FAILED), "Failed", "x")],
      inspector:[tile(mine("Received", "Sorting"), "Waiting for me", "clock"), tile(mine("InTransit"), "On the way here", "truck"), tile(mine("Passed"), "Passed", "check"), tile(mine(FAILED), "Failed", "x")],
      warehouse:[tile(n(x => canMove("warehouse", x.stage)), "Ready for me", "clock"), tile(mine("Stored"), "In storage", "warehouse"), tile(mine("Exported"), "On the way out", "truck"), tile(mine("Delivered"), "Delivered", "checkc")],
      admin:[tile(users.filter(x => x.active).length, "Active users", "users", `${users.length} accounts in total`), tile(o.length, "Orders", "orders", `${os("Open", "Fulfilling")} open`), tile(b.length, "Batches", "bean", `${n(stageGroups.active)} in progress`), tile(mine(FAILED), "Failed batches", "x")]
    }[r].map((t, i) => t.replace('class="card tile"', `class="card tile" style="--i:${i}"`));
    const todo = b.filter(x => canMove(r, x.stage)).slice(0, 5);
    let left = "";
    if (r === "client") left = `<div class="card"><h2>Your latest orders</h2>${o.length ? `<div class="list">${o.slice(0, 4).map((x, i) => orderCard(x, i)).join("")}</div>` : empty("orders", "No orders yet", "Place your first order and follow it from here.", `<a class="btn" href="#place">${icon("plus")} Place an order</a>`)}</div>`;
    else if (r === "admin") left = `<div class="card"><h2>Recent activity</h2>${audit.items.length ? `<ul class="feed">${audit.items.map(a => `<li>${auditIcon(a.action)}<div><b>${esc(a.action)}</b><span class="hint">${esc(a.user || "System")} · ${esc(fmtWhen(a.at, a.time))}</span></div></li>`).join("")}</ul><p style="margin:1rem 0 0"><a class="plainlink" href="#audit">Open the full audit log</a></p>` : `<p class="hint">Nothing recorded yet.</p>`}</div>`;
    else left = `<div class="card"><h2>${todo.length ? "Waiting for you" : "All caught up"}</h2>${todo.length ? `<div class="list">${todo.map((x, i) => batchCard(x, i)).join("")}</div>` : empty("checkc", "Nothing is waiting for you", "New work shows up here as soon as a batch reaches your stage.")}</div>`;
    const right = r === "client" ? `<div class="card"><h2>Need a quick look?</h2><p class="hint">Every batch has a QR label. Scan it, or type the batch ID, to see where the coffee has been.</p><a class="btn ghost" href="#track">${icon("qr")} Track a batch</a></div>`
      : `<div class="card"><h2>Batches by stage</h2>${b.length ? stageBars(b) : `<p class="hint">No batches yet.</p>`}</div>`;
    return `${pageHead(`${greeting()}, ${u.name.split(" ")[0]}`, `Here is where things stand today.`, r === "client" ? `<a class="btn" href="#place">${icon("plus")} Place an order</a>` : "")}<div class="tiles">${tiles.join("")}</div><div class="split">${left}${right}</div>`;
  },

  async orders() {
    const role = session.user.role, o = await api.orders();
    if (role === "producer") {   // producers use this page to find an order to put a batch on
      const open = o.filter(x => x.status === "Open" || x.status === "Fulfilling");
      return {html:`${pageHead("Open orders", "Orders that still need coffee. Register a batch to start fulfilling one.")}
        ${open.length ? `<div class="list">${open.map((x, i) => `<div class="card item row" style="--i:${i}"><div class="info">${orderLine(x)} ${orderBadge(x)}<div class="meta"><span>${icon("calendar")}Needed by ${esc(fmtDate(x.requestedDate))} (${esc(dueText(x.requestedDate))})</span><span>${icon("bean")}${x.batchCount} batch${x.batchCount === 1 ? "" : "es"} so far</span></div></div>
          <div class="actions"><button type="button" class="btn sm" data-register="${esc(x.id)}">${icon("plus")} Register a batch</button></div></div>`).join("")}</div>` : empty("orders", "There are no open orders", "When a client places an order it shows up here.")}`};
    }
    const admin = role === "admin", count = s => o.filter(x => x.status === s).length;
    const chips = [["all", "All", o.length], ["Open", "Open", count("Open")], ["Fulfilling", "Fulfilling", count("Fulfilling")], ["Completed", "Completed", count("Completed")], ["Cancelled", "Cancelled", count("Cancelled")]];
    const state = {q:"", chip:"all"};
    const draw = () => {
      const q = state.q.toLowerCase(), rows = o.filter(x => (state.chip === "all" || x.status === state.chip) && (!q || `${x.id} ${x.variety} ${x.client} ${x.status}`.toLowerCase().includes(q)));
      return rows.length ? rows.map((x, i) => orderCard(x, i, admin ? x.client : "")).join("") : empty("search", "No orders match", "Try a different search or filter.");
    };
    return {html:`${pageHead(admin ? "All orders" : "My orders", admin ? "Every order in the system." : "Follow your orders from request to delivery.", admin ? "" : `<a class="btn" href="#place">${icon("plus")} Place an order</a>`)}
      ${o.length ? `${toolbar({search:admin ? "Search order, variety or client…" : "Search order or variety…", chips})}<div class="list" id="results">${draw()}</div>`
        : empty("orders", admin ? "There are no orders yet" : "You have no orders yet", admin ? "Orders placed by clients appear here." : "Use “Place an order” to start one.", admin ? "" : `<a class="btn" href="#place">${icon("plus")} Place an order</a>`)}`,
      mount: v => { current = {state, update: () => { $("#results").innerHTML = draw(); }}; }};
  },

  async order(id) {
    const role = session.user.role, o = await api.order(id).catch(e => { if (e.status === 404) return null; throw e; });
    if (!o) return empty("search", "Order not found", "This order doesn’t exist, or it isn’t yours.", `<a class="btn" href="#orders">Back to orders</a>`);
    const done = o.batches.filter(b => b.stage === "Delivered").length, failed = o.batches.filter(b => b.stage === FAILED).length, staff = role === "admin";
    const batches = o.batches.map((b, i) => `<div class="card item" style="--i:${i}"><div class="row"><div class="info"><span class="t">${staff ? `<a class="plainlink" href="#batch-${esc(b.code)}" style="text-decoration:none">${esc(b.code)}</a>` : esc(b.code)}</span> ${badge(b.stage)}
        <div class="meta"><span>${icon("bean")}${esc(b.variety)} · ${fmtQty(b)}</span>${b.origin ? `<span>${icon("pin")}${esc(b.origin)}</span>` : ""}</div></div>
        <div class="actions">${b.stage === "Exported" ? `<button type="button" class="btn" data-deliver="${esc(b.id)}" data-order="${esc(o.id)}">${icon("checkc")} Confirm it arrived</button>` : ""}<button type="button" class="btn ghost sm" data-copy="${esc(traceLink(b.code))}">${icon("link")} Copy tracking link</button></div></div>
      <div class="mt" style="margin-top:1.2rem">${pipeline(b.stage)}</div><details class="mt" style="margin-top:1rem"><summary class="plainlink" style="cursor:pointer;font-weight:500">Show the full history</summary>${timeline(b.history, b.stage)}</details></div>`).join("");
    return `<div class="crumbs"><a href="#orders">${icon("left")} Back to orders</a></div>
      ${pageHead(`Order ${o.id}`, `${esc(o.variety)} · ${fmtQty(o)} · needed by ${esc(fmtDate(o.requestedDate))}`, `${orderBadge(o)}${o.status === "Open" ? `<button type="button" class="btn ghost" data-cancel="${esc(o.id)}">Cancel order</button>` : ""}`)}
      <div class="tiles">${tile(o.batches.length, "Batches", "bean")}${tile(done, "Delivered", "checkc")}${tile(failed, "Failed", "x")}${tile(o.batches.length - done - failed, "On the way", "truck")}</div>
      ${o.batches.length ? `<div class="list">${batches}</div>` : `<div class="card">${empty("leaf", "No batch yet", "A producer will register the first batch for this order. You will see it here.")}</div>`}`;
  },

  async place() {
    const today = day(0), plus = n => { const d = new Date(Date.now() + n * 864e5), p = x => String(x).padStart(2, "0"); return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`; };
    return {html:`${pageHead("Place an order", "Tell us what you need and when. A producer will pick it up.")}
      <div class="split"><form class="card" id="orderform" novalidate><h2>What do you need?</h2>
        <label id="ov-l">Variety</label><div class="choice" role="radiogroup" aria-labelledby="ov-l">${VARIETIES.map((v, i) => `<input type="radio" name="variety" id="v${i}" value="${v}"${i === 0 ? " checked" : ""}><label for="v${i}">${v}</label>`).join("")}</div>
        <div class="reqform" style="margin-top:.4rem"><div><label for="oq">Quantity</label><input id="oq" name="quantity" type="number" min="0.01" step="0.01" inputmode="decimal" placeholder="e.g. 500"></div>
        <div><label for="ou">Unit</label><select id="ou" name="unit">${UNITS.map(u => `<option>${esc(u)}</option>`).join("")}</select></div></div>
        <label for="od">Needed by</label><input id="od" name="requestedDate" type="date" min="${today}">
        <div class="quick">${[["In 2 weeks", 14], ["In 1 month", 30], ["In 3 months", 90]].map(q => `<button type="button" class="chip" data-date="${plus(q[1])}">${q[0]}</button>`).join("")}</div>
        <div id="oerr"></div><p style="margin:1.4rem 0 0"><button class="btn" id="ogo">${icon("check")} Place order</button></p></form>
        <aside class="card"><h2>Your order</h2><div class="summary-box" id="osum" aria-live="polite"></div><p class="hint" style="margin-top:1rem">You can cancel an order while it is still open (no batch registered yet). Once a producer starts, you follow it here and confirm the delivery.</p></aside></div>`,
      mount: v => {
        const f = $("#orderform"), sum = () => { const d = new FormData(f), q = d.get("quantity");
          $("#osum").innerHTML = `<dl class="kv"><dt>Variety</dt><dd>${esc(d.get("variety"))}</dd><dt>Quantity</dt><dd>${q ? esc(fmtNum(q)) + " " + esc(d.get("unit")) : "—"}</dd><dt>Needed by</dt><dd>${d.get("requestedDate") ? esc(fmtDate(d.get("requestedDate"))) + ` (${esc(dueText(d.get("requestedDate")))})` : "—"}</dd></dl>`; };
        f.addEventListener("input", sum); f.addEventListener("change", sum); sum();
        v.querySelectorAll("[data-date]").forEach(b => b.onclick = () => { $("#od").value = b.dataset.date; sum(); });
        f.onsubmit = async e => { e.preventDefault(); const d = new FormData(f), btn = $("#ogo"); btn.classList.add("busy"); btn.disabled = true; $("#oerr").innerHTML = "";
          try { await api.placeOrder({variety:d.get("variety"), quantity:Number(d.get("quantity")), unit:d.get("unit"), requestedDate:d.get("requestedDate")}); toast("Order placed"); location.hash = "orders"; }
          catch (err) { $("#oerr").innerHTML = `<div class="err" role="alert">${icon("alert")}<span>${esc(err.message)}</span></div>`; btn.classList.remove("busy"); btn.disabled = false; } };
      }};
  }
};
// The link a QR label points to. Anyone can open it without logging in.
const traceLink = id => `${location.origin}${location.pathname}#trace-${id}`;
