/* ===== 8. PAGES ===== */
const fmtQty = o => `${esc(o.quantity)} ${esc(o.unit)}`;
const orderLine = o => `<strong>Order ${esc(o.id)}</strong> · ${esc(o.variety)}, ${fmtQty(o)}${o.requestedDate ? ` · needed by ${esc(o.requestedDate)}` : ""}`;

// A form (or a single button) for one step of a batch. `ctx.locations` fills the storage dropdown.
function stepControl(b, step, ctx = {}) {
  const field = f => {
    const id = `f-${b.id}-${f.name}`, req = f.required ? " required" : "";
    if (f.type === "select") {
      const opts = f.options === "locations" ? (ctx.locations || []).map(l => [l.name, l.name]) : f.options;
      return `<div><label for="${esc(id)}">${esc(f.label)}</label><select id="${esc(id)}" name="${f.name}"${req}><option value="">Choose…</option>${opts.map(o => `<option value="${esc(o[0])}">${esc(o[1])}</option>`).join("")}</select></div>`;
    }
    const attrs = ["min", "max", "step"].filter(k => f[k]).map(k => ` ${k}="${f[k]}"`).join("");
    return `<div><label for="${esc(id)}">${esc(f.label)}</label><input id="${esc(id)}" name="${f.name}" type="${f.type}"${attrs}${req}></div>`;
  };
  const form = `<form class="stepform reqform" data-batch="${esc(b.id)}" data-stage="${esc(b.stage)}">${step.fields.map(field).join("")}<div class="wide ferr"></div><p class="wide"><button class="btn">${esc(step.label)}</button></p></form>`;
  return step.fields.length ? `<details class="stepbox"><summary class="btn">${esc(step.label)}</summary>${form}</details>` : form;
}
const rowWithSteps = (b, role, ctx) => { const s = stepFor(role, b.stage); return batchRow(b, s ? stepControl(b, s, ctx) : ""); };

// Progress line for one batch. A failed batch stops at Sorting and then shows Failed.
function timeline(b) {
  const failed = b.stage === FAILED, cur = failed ? STAGES.indexOf("Sorting") : STAGES.indexOf(b.stage);
  const at = s => (b.history.find(h => h.stage === s) || {}).at || "";
  const steps = STAGES.map((s, i) => ({s, cls:i < cur || (i === cur && failed) ? "done" : i === cur ? "now" : "later", text:i <= cur ? at(s) : "Not reached yet"}));
  if (failed) steps.push({s:FAILED, cls:"fail", text:at(FAILED)});
  const reached = steps.filter(x => x.cls !== "later").length;
  return `<ol class="tl" aria-label="Progress of batch ${esc(b.code)}">${steps.map((x, i) => `<li class="${x.cls}${i < reached - 3 ? " old" : ""}" style="--i:${i}"><strong>${esc(stageName(x.s))}</strong><br><span class="hint">${esc(x.text)}</span></li>`).join("")}</ol>`;
}
const formErr = msg => `<div class="err" role="alert">${esc(msg)}</div>`;

const orderBadge = o => o.status === "Completed" ? `<span class="badge"><span aria-hidden="true">✓</span> Completed</span>`
  : o.status === "Cancelled" ? `<span class="badge bad"><span aria-hidden="true">✕</span> Cancelled</span>` : `<span class="badge plain"><span aria-hidden="true">◐</span> ${esc(o.status)}</span>`;

const PAGES = {
  async overview() {
    const u = session.user, r = u.role, hasBatches = r !== "client";
    const [o, b, users] = await Promise.all([["client", "producer", "admin"].includes(r) ? api.orders() : [], hasBatches ? api.batches() : [], r === "admin" ? api.users() : []]);
    const n = f => b.filter(f).length, mine = (...st) => n(x => st.includes(x.stage)), os = (...st) => o.filter(x => st.includes(x.status)).length;
    const tiles = {
      client:[tile(o.length, "My orders"), tile(os("Open"), "Waiting for a producer"), tile(os("Fulfilling"), "In progress"), tile(os("Completed"), "Completed")],
      producer:[tile(os("Open", "Fulfilling"), "Open orders"), tile(b.length, "My batches"), tile(mine("Harvested", "Processed"), "Waiting for me"), tile(mine(FAILED), "Failed")],
      inspector:[tile(mine("Received", "Sorting"), "Waiting for me"), tile(mine("Passed"), "Passed"), tile(mine(FAILED), "Failed")],
      warehouse:[tile(n(x => canMove("warehouse", x.stage)), "Ready for me"), tile(mine("Stored"), "Stored"), tile(mine("Delivered"), "Delivered")],
      admin:[tile(users.length, "Users"), tile(o.length, "Orders"), tile(b.length, "Batches")]
    }[r];
    return `<h1>Welcome, ${esc(u.name)}</h1><p class="hint">Here is where things stand today.</p><div class="tiles">${tiles.join("")}</div>`;
  },
  async orders() {
    const o = await api.orders(), role = session.user.role, admin = role === "admin";
    if (!o.length) return `<h1>${admin ? "All orders" : "My orders"}</h1><p>${admin ? "There are no orders yet." : "You have no orders yet. Use “Place an order” to start one."}</p>`;
    return `<h1>${admin ? "All orders" : "My orders"}</h1><div class="list">${o.map(x =>
      `<div class="card row"><div class="info">${orderLine(x)}${admin ? ` · ${esc(x.client)}` : ""}<br>${orderBadge(x)} <span class="hint">${x.batchCount} batch${x.batchCount === 1 ? "" : "es"}</span></div>
      <div class="actions">${x.status === "Open" && x.batchCount === 0 ? `<button class="btn bad" data-cancel="${esc(x.id)}">Cancel order</button>` : ""}<a class="plainlink" href="#order-${esc(x.id)}">See progress</a></div></div>`).join("")}</div>`;
  },
  async order(r) {
    const o = await api.order(r.slice(6)).catch(e => { if (e.status === 404) return null; throw e; });
    if (!o) return `<h1>Order not found</h1><p>This order doesn’t exist, or it isn’t yours.</p>`;
    return `<p><a class="plainlink" href="#orders">Back to orders</a></p><h1>Order ${esc(o.id)}</h1><p>${orderLine(o)}</p><p>${orderBadge(o)}</p>
      ${o.batches.length ? o.batches.map(b => `<h2 class="mt">Batch ${esc(b.code)}</h2><p>${badge(b.stage)} · ${esc(b.weight)} ${esc(b.unit)}${b.origin ? ` · ${esc(b.origin)}` : ""}
        ${b.stage === "Exported" ? `<button class="btn" data-deliver="${esc(b.id)}" data-order="${esc(o.id)}">Confirm it arrived</button>` : ""}</p>${timeline(b)}`).join("") : `<p>No batch has been registered for this order yet. A producer will start one.</p>`}
      <p class="hint">On a phone, only the latest updates are shown.</p>`;
  },
  async place() {
    return `<h1>Place an order</h1><div class="card"><form id="orderform" class="reqform" novalidate>
      <div><label for="ov">Variety</label><select id="ov">${VARIETIES.map(v => `<option>${esc(v)}</option>`).join("")}</select></div>
      <div><label for="oq">Quantity</label><input id="oq" type="number" min="0" step="any"></div>
      <div><label for="ou">Unit</label><select id="ou">${UNITS.map(u => `<option>${esc(u)}</option>`).join("")}</select></div>
      <div><label for="od">Needed by</label><input id="od" type="date" min="${day(0)}"></div>
      <div class="wide" id="oerr"></div><p class="wide"><button class="btn">Place order</button></p></form></div>`;
  },
  async batches() {
    const [o, b] = await Promise.all([api.orders(), api.batches()]);
    const open = o.filter(x => x.status === "Open" || x.status === "Fulfilling");
    const reg = x => `<details class="stepbox"><summary class="btn">Register a batch</summary><form class="regform reqform" data-order="${esc(x.id)}">
      <div><label for="rw-${esc(x.id)}">Weight (${esc(x.unit)})</label><input id="rw-${esc(x.id)}" name="quantity" type="number" min="0.01" step="any" required></div>
      <div><label for="ro-${esc(x.id)}">Grown at (origin)</label><input id="ro-${esc(x.id)}" name="originLocation" maxlength="150" required></div>
      <div><label for="rh-${esc(x.id)}">Harvest date</label><input id="rh-${esc(x.id)}" name="harvestDate" type="date" max="${day(0)}" required></div>
      <div class="wide ferr"></div><p class="wide"><button class="btn">Register batch</button></p></form></details>`;
    return `<h1>Orders and batches</h1><h2>Open orders</h2>${open.length ? `<div class="list">${open.map(x => `<div class="card row"><div class="info">${orderLine(x)}<br>${orderBadge(x)}</div><div>${reg(x)}</div></div>`).join("")}</div>` : `<p>There are no open orders.</p>`}
      <h2 class="mt">My batches</h2>${b.length ? `<div class="list">${b.map(x => rowWithSteps(x, "producer")).join("")}</div>` : `<p>You have not registered any batch yet.</p>`}
      <p class="hint">A batch can leave for transit only when its moisture is between ${MOISTURE.min.toFixed(1)}% and ${MOISTURE.max.toFixed(1)}%.</p>`;
  },
  async queue() {
    const q = (await api.batches()).filter(x => canMove("inspector", x.stage));
    return `<h1>Sorting queue</h1>${q.length ? `<div class="list">${q.map(x => rowWithSteps(x, "inspector")).join("")}</div>` : `<p>No batches are waiting for sorting or grading.</p>`}`;
  },
  async stages() {
    const [b, locations] = await Promise.all([api.batches(), api.locations()]);
    const q = b.filter(x => canMove("warehouse", x.stage));
    return `<h1>Stage updates</h1>${q.length ? `<div class="list">${q.map(x => rowWithSteps(x, "warehouse", {locations})).join("")}</div>` : `<p>No batches are ready to move.</p>`}`;
  },
  async users() {
    const u = await api.users();
    return `<h1>Users</h1><div class="card"><h2>Create an account</h2><form id="userform" class="reqform" novalidate>
      <div><label for="un">Username</label><input id="un" autocomplete="off"></div><div><label for="uf">Full name</label><input id="uf" autocomplete="off"></div>
      <div><label for="up">Temporary password</label><input id="up" type="password" autocomplete="new-password"><span class="hint">At least 8 characters, with letters and numbers</span></div>
      <div><label for="ur">Role</label><select id="ur">${ROLES.map(r => `<option value="${r}">${r[0].toUpperCase() + r.slice(1)}</option>`).join("")}</select></div>
      <div class="wide" id="uerr"></div><p class="wide"><button class="btn">Create account</button></p></form></div>
      <h2 class="mt">All users</h2><div class="card scroll"><table><thead><tr><th>Username</th><th>Name</th><th>Role</th><th>Status</th><th></th></tr></thead><tbody>${u.map(x => `<tr><td>${esc(x.username)}</td><td>${esc(x.name)}</td><td>${esc(x.role)}</td><td>${x.active ? "Active" : "Deactivated"}</td>
        <td><button class="btn ghost" data-user="${esc(x.id)}" data-on="${x.active ? "0" : "1"}">${x.active ? "Deactivate" : "Activate"}</button></td></tr>`).join("")}</tbody></table></div>`;
  }
};

/* ---- single buttons (cancel an order, confirm delivery, activate or deactivate an account) ---- */
document.addEventListener("click", async e => {
  const t = e.target.closest("button"); if (!t) return;
  const d = t.dataset, job = d.cancel ? [() => api.cancelOrder(d.cancel), "Order cancelled"] : d.deliver ? [() => api.confirmDelivery(d.order, d.deliver), "Delivery confirmed"]
    : d.user ? [() => api.setUserActive(d.user, d.on === "1"), "Account updated"] : null;
  if (!job) return;
  if (d.cancel && !confirm("Cancel this order?")) return;
  t.disabled = true;
  try { await job[0](); toast(job[1]); } catch (err) { toast(err.message, true); }
  route();
});

/* ---- forms ---- */
async function submitForm(e, work, errBox, done) {
  e.preventDefault();
  const form = e.target, btn = form.querySelector("button:not([type=button])"), box = form.querySelector(errBox) || $(errBox);
  if (btn) btn.disabled = true; if (box) box.innerHTML = "";
  try { await work(); toast(done); route(); }
  catch (err) { if (box) box.innerHTML = formErr(err.message); toast(err.message, true); if (btn) btn.disabled = false; }
}
document.addEventListener("submit", e => {
  const f = e.target;
  if (f.classList.contains("stepform")) {   // advance a batch (every step has its own form and endpoint)
    const step = STEPS[f.dataset.stage], vals = {};
    for (const [k, v] of new FormData(f)) vals[k] = NUMBERS.includes(k) ? Number(v) : v;
    return submitForm(e, async () => {
      await api.advance(f.dataset.batch, step, vals);
    }, ".ferr", "Batch updated");
  }
  if (f.classList.contains("regform")) {
    const v = Object.fromEntries(new FormData(f));
    return submitForm(e, async () => api.registerBatch(await api.order(f.dataset.order), {quantity:Number(v.quantity), originLocation:v.originLocation, harvestDate:v.harvestDate}), ".ferr", "Batch registered");
  }
  if (f.id === "orderform") return submitForm(e, () => api.placeOrder({variety:$("#ov").value.trim(), quantity:Number($("#oq").value), unit:$("#ou").value, requestedDate:$("#od").value}), "#oerr", "Order placed");
  if (f.id === "userform") return submitForm(e, () => api.createUser({username:$("#un").value.trim(), fullName:$("#uf").value.trim(), password:$("#up").value, role:$("#ur").value}), "#uerr", "Account created");
});
