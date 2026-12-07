/* ===== 8e. ACTIONS: every button and form that changes something, in one place (click handlers for the pages) ===== */
const errLine = msg => `<div class="err" role="alert">${icon("alert")}<span>${esc(msg)}</span></div>`;
// Runs `work` while the button shows a spinner. Returns true when it worked; shows the error in `box` (or a toast) when it did not.
async function busy(btn, work, box) {
  if (btn) { btn.classList.add("busy"); btn.disabled = true; } if (box) box.innerHTML = "";
  try { await work(); return true; }
  catch (err) { if (box) box.innerHTML = errLine(err.message); else toast(err.message, true); return false; }
  finally { if (btn) { btn.classList.remove("busy"); btn.disabled = false; } }
}
function fieldHtml(f, id, ctx) {
  const dom = `f-${id}-${f.name}`.replace(/[^\w-]/g, "_"), req = f.required ? " required" : "", hint = f.hint ? `<p class="field-hint">${esc(f.hint)}</p>` : "";
  if (f.type === "select") {
    const opts = f.options === "locations" ? ctx.locations.map(l => [l.name, l.name]) : f.options;
    return `<div><label for="${dom}">${esc(f.label)}</label><select id="${dom}" name="${f.name}"${req}><option value="">Choose…</option>${opts.map(o => `<option value="${esc(o[0])}">${esc(o[1])}</option>`).join("")}</select>${hint}</div>`;
  }
  const attrs = ["min", "max", "step"].filter(k => f[k]).map(k => ` ${k}="${f[k]}"`).join(""), maxlen = f.type === "text" && f.max ? ` maxlength="${f.max}"` : "", date = f.type === "date" ? ` max="${day(0)}"` : "";
  return `<div><label for="${dom}">${esc(f.label)}</label><input id="${dom}" name="${f.name}" type="${f.type}"${f.type === "text" ? maxlen : attrs}${date}${req} autocomplete="off">${hint}</div>`;
}

// One dialog for every stage change. Steps with no fields just ask for a confirmation.
async function openStep(id, stage) {
  const step = stepFor(session.user.role, stage); if (!step) return toast("Your role can’t do this step.", true);
  let locations = [];
  if (step.fields.some(f => f.options === "locations")) { try { locations = await api.locations(); } catch (e) { return toast(e.message, true); } if (!locations.length) return toast("No storage locations exist yet. Ask an administrator.", true); }
  const failNote = stage === "Processed" ? `<p class="note">The server only lets a batch leave if its moisture is ${MOISTURE.min.toFixed(1)}% to ${MOISTURE.max.toFixed(1)}%.</p>` : "";
  const body = `<p class="hint">Batch <b>${esc(id)}</b> is now <b>${esc(stageName(stage))}</b>${step.to ? ` and will move to <b>${esc(step.to)}</b>` : ""}.</p>${failNote}
    ${step.fields.length ? `<form id="stepform" class="reqform" novalidate>${step.fields.map(f => fieldHtml(f, id, {locations})).join("")}</form>` : ""}<div id="ferr"></div>`;
  const ok = await dialog({title:step.label, body, wide:step.fields.length > 3, actions:`<button type="button" class="btn ghost" data-close>Cancel</button><button type="button" class="btn" data-ok>${icon(step.icon)} ${esc(step.label)}</button>`,
    onMount: d => { const form = d.querySelector("#stepform"), go = async () => {
        if (form && !form.reportValidity()) return;
        const vals = {}; if (form) for (const [k, v] of new FormData(form)) vals[k] = NUMBERS.includes(k) ? Number(v) : v;
        if (await busy(d.querySelector("[data-ok]"), () => api.advance(id, step, vals), d.querySelector("#ferr"))) d.close_(true); };
      d.querySelector("[data-ok]").onclick = go; if (form) form.onsubmit = e => { e.preventDefault(); go(); }; }});
  if (ok) { toast(`${id}: ${step.label.toLowerCase()} done`); route(); }
}

async function openRegister(orderId) {
  let order; try { order = await api.order(orderId); } catch (e) { return toast(e.message, true); }
  const body = `<div class="summary-box"><b>Order ${esc(order.id)}</b> · ${esc(order.variety)}, ${fmtQty(order)}<br><span class="hint">Needed by ${esc(fmtDate(order.requestedDate))} · the batch uses the same variety and unit.</span></div>
    <form id="regform" class="reqform" novalidate><div><label for="rw">Weight (${esc(order.unit)})</label><input id="rw" name="quantity" type="number" min="0.01" step="0.01" inputmode="decimal" required></div>
    <div><label for="rh">Harvest date</label><input id="rh" name="harvestDate" type="date" max="${day(0)}" required></div>
    <div class="wide"><label for="ro">Grown at (farm or area)</label><input id="ro" name="originLocation" maxlength="150" required autocomplete="off"></div></form><div id="ferr"></div>`;
  const ok = await dialog({title:"Register a batch", body, actions:`<button type="button" class="btn ghost" data-close>Cancel</button><button type="button" class="btn" data-ok>${icon("plus")} Register batch</button>`,
    onMount: d => { const form = d.querySelector("#regform"), go = async () => { if (!form.reportValidity()) return; const v = Object.fromEntries(new FormData(form));
        if (await busy(d.querySelector("[data-ok]"), () => api.registerBatch(order, {quantity:Number(v.quantity), originLocation:v.originLocation, harvestDate:v.harvestDate}), d.querySelector("#ferr"))) d.close_(true); };
      d.querySelector("[data-ok]").onclick = go; form.onsubmit = e => { e.preventDefault(); go(); }; }});
  if (ok) { toast("Batch registered"); location.hash = "batches"; route(); }
}

async function openNewUser() {
  const body = `<form id="uform" class="reqform" novalidate><div><label for="un">Username</label><input id="un" autocomplete="off" autocapitalize="none" spellcheck="false" maxlength="50" required><p class="field-hint">Letters, numbers, dot, dash or underscore.</p></div>
    <div><label for="uf">Full name</label><input id="uf" autocomplete="off" maxlength="100" required></div>
    <div class="wide"><label for="up">Temporary password</label><div class="input-wrap"><input id="up" type="text" autocomplete="new-password" spellcheck="false" required><button type="button" class="btn icon ghost sm" id="gen" aria-label="Generate a password" title="Generate a password">${icon("refresh")}</button></div>
      <div class="pw-meter" aria-hidden="true"><i id="pwbar"></i></div><p class="field-hint" id="pwtxt">At least 8 characters, with letters and numbers.</p></div>
    <div class="wide"><label id="ur-l">Role</label><div class="choice" role="radiogroup" aria-labelledby="ur-l">${ROLES.slice().reverse().map((r, i) => `<input type="radio" name="role" id="ur${i}" value="${r}"${r === "client" ? " checked" : ""}><label for="ur${i}">${roleName(r)}</label>`).join("")}</div></div></form><div id="ferr"></div>
    <p class="note" style="margin-top:1rem">Share the password in person or over a secure channel. The system has no “change password” feature yet, so this is the password they will keep using.</p>`;
  const ok = await dialog({title:"Create an account", body, actions:`<button type="button" class="btn ghost" data-close>Cancel</button><button type="button" class="btn" data-ok>${icon("plus")} Create account</button>`,
    onMount: d => { const form = d.querySelector("#uform"), pw = d.querySelector("#up"), labels = ["Too weak", "Weak", "Fair", "Good", "Strong"], colors = ["var(--bad)", "var(--bad)", "var(--warn)", "var(--ok)", "var(--ok)"];
      const meter = () => { const s = strength(pw.value); d.querySelector("#pwbar").style.setProperty("--w", (pw.value ? Math.max(8, s * 25) : 0) + "%"); d.querySelector("#pwbar").style.setProperty("--c", colors[s]); d.querySelector("#pwtxt").textContent = pw.value ? `${labels[s]}. At least 8 characters, with letters and numbers.` : "At least 8 characters, with letters and numbers."; };
      pw.oninput = meter; d.querySelector("#gen").onclick = () => { pw.value = makePassword(); meter(); pw.focus(); };
      const go = async () => { const v = Object.fromEntries(new FormData(form));
        if (await busy(d.querySelector("[data-ok]"), () => api.createUser({username:v.un || d.querySelector("#un").value.trim(), fullName:d.querySelector("#uf").value.trim(), password:pw.value, role:v.role}), d.querySelector("#ferr"))) d.close_(true); };
      d.querySelector("[data-ok]").onclick = go; form.onsubmit = e => { e.preventDefault(); go(); }; }});
  if (ok) { toast("Account created"); route(); }
}

async function openChangeRole(id, name, role) {
  const ok = await dialog({title:"Change role", body:`<p class="modal-text">What should <b>${esc(name)}</b> be able to do? Their current sessions end and the new role applies on their next sign-in.</p>
    <div class="choice" role="radiogroup" aria-label="Role">${ROLES.map((r, i) => `<input type="radio" name="role" id="cr${i}" value="${r}"${r === role ? " checked" : ""}><label for="cr${i}">${roleName(r)}</label>`).join("")}</div><div id="ferr"></div>`,
    actions:`<button type="button" class="btn ghost" data-close>Cancel</button><button type="button" class="btn" data-ok>Save role</button>`,
    onMount: d => d.querySelector("[data-ok]").onclick = async () => { const r = d.querySelector("input[name=role]:checked").value;
      if (r === role) return d.close_(null);
      if (await busy(d.querySelector("[data-ok]"), () => api.changeRole(id, r), d.querySelector("#ferr"))) d.close_(true); }});
  if (ok) { toast(`${name}’s role was updated`); route(); }
}

async function openResetPassword(id, name) {
  if (!await confirmBox({title:`Reset ${name}’s password?`, text:"A new temporary password is generated. They must change it on their next sign-in.", ok:"Reset password"})) return;
  let res;
  try { res = await api.resetPassword(id); } catch (err) { toast(err.message, true); return; }
  await dialog({title:"Temporary password", body:`<p class="modal-text">Copy this now and hand it to <b>${esc(name)}</b> directly. It will not be shown again.</p>
    <div class="input-wrap"><input id="tp" type="text" readonly value="${esc(res.temporaryPassword)}"><button type="button" class="btn icon ghost sm" id="tpcopy" aria-label="Copy">${icon("copy")}</button></div>`,
    actions:`<button type="button" class="btn" data-close>Done</button>`,
    onMount: d => { d.querySelector("#tpcopy").onclick = async () => { try { await navigator.clipboard.writeText(res.temporaryPassword); toast("Copied"); } catch (err) { toast("Could not copy. Select the text and copy it by hand.", true); } }; }});
  route();
}

async function openUnlock(id, name) {
  if (!await confirmBox({title:`Unlock ${name}’s account?`, text:"They can sign in again right away.", ok:"Unlock"})) return;
  if (await busy(null, () => api.unlockUser(id))) { toast("Account unlocked"); route(); }
}

/* ---- one click handler for the whole app ---- */
document.addEventListener("click", async e => {
  const t = e.target.closest("button, a"); if (!t) return;
  const d = t.dataset;
  if (t.matches("[data-retry]")) return route();
  if (t.matches(".theme-btn")) return setTheme(isDark() ? "light" : "dark");
  if (d.step) return openStep(d.step, d.stage);
  if (d.register) return openRegister(d.register);
  if (d.label) return openLabel(d.label);
  if (t.matches("[data-new-user]")) return openNewUser();
  if (d.roleChange) return openChangeRole(d.roleChange, d.name, d.role);
  if (d.resetPassword) return openResetPassword(d.resetPassword, d.name);
  if (d.unlock) return openUnlock(d.unlock, d.name);
  if (d.copy) { try { await navigator.clipboard.writeText(d.copy); toast("Link copied"); } catch (err) { toast("Could not copy. Select the link and copy it by hand.", true); } return; }
  if (d.chip !== undefined && current && current.state) { current.state.chip = d.chip; t.parentElement.querySelectorAll(".chip").forEach(c => { c.classList.toggle("on", c === t); c.setAttribute("aria-pressed", c === t); }); return current.update(); }
  if (d.page && current && current.page) return current.page(Number(d.page));
  if (d.jump) { e.preventDefault(); const el = document.getElementById(d.jump); if (el) el.scrollIntoView({behavior:reduceMotion() ? "auto" : "smooth", block:"start"}); return; }
  if (d.cancel) {
    if (!await confirmBox({title:"Cancel this order?", text:`Order ${esc(d.cancel)} will be cancelled. This can’t be undone.`, ok:"Yes, cancel the order", danger:true})) return;
    if (await busy(t, () => api.cancelOrder(d.cancel))) { toast("Order cancelled"); route(); } return;
  }
  if (d.deliver) {
    if (!await confirmBox({title:"Confirm delivery", text:`Confirm that batch <b>${esc(d.deliver)}</b> has arrived. The order completes when every batch is delivered.`, ok:"Yes, it arrived"})) return;
    if (await busy(t, () => api.confirmDelivery(d.order, d.deliver))) { toast("Delivery confirmed"); route(); } return;
  }
  if (d.user) {
    const on = d.on === "1";
    if (!on && !await confirmBox({title:`Deactivate ${d.name}?`, text:"They are signed out and cannot sign in again until you activate the account.", ok:"Deactivate", danger:true})) return;
    if (await busy(t, () => api.setUserActive(d.user, on))) { toast(on ? "Account activated" : "Account deactivated"); route(); }
  }
});
// search box on list pages
document.addEventListener("input", e => { const t = e.target; if (t.matches && t.matches("[data-filter=q]") && current && current.state) { current.state.q = t.value; current.update(); } });
