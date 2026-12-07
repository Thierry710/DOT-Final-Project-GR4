/* ===== 8c. PAGES (part 3): admin only - users and the audit log ===== */
// A small picture for each kind of audit entry (the server sends plain sentences).
function auditIcon(action) {
  const a = String(action).toLowerCase(), ic = a.includes("lock") || a.includes("reused") ? "alert" : a.includes("login") ? "user" : a.includes("role") || a.includes("user ") ? "users"
    : a.includes("cancel") ? "x" : a.includes("quality") ? "scale" : "list";
  return `<span class="feed-ic${ic === "alert" ? " warn" : ""}">${icon(ic)}</span>`;
}
const strength = pw => { let s = 0; if (pw.length >= 8) s++; if (pw.length >= 12) s++; if (/[A-Za-z]/.test(pw) && /\d/.test(pw)) s++; if (/[^A-Za-z0-9]/.test(pw) && /[A-Z]/.test(pw)) s++; return pw.length < 8 || !/[A-Za-z]/.test(pw) || !/\d/.test(pw) ? 0 : Math.min(4, Math.max(1, s)); };
function makePassword() {
  const A = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz", N = "23456789", S = "!@#$%&*?", all = A + N + S, r = n => { const a = new Uint32Array(1); crypto.getRandomValues(a); return a[0] % n; };
  const out = [A[r(A.length)], N[r(N.length)], S[r(S.length)]]; while (out.length < 14) out.push(all[r(all.length)]);
  for (let i = out.length - 1; i > 0; i--) { const j = r(i + 1); [out[i], out[j]] = [out[j], out[i]]; }
  return out.join("");
}

Object.assign(PAGES, {
  async users() {
    const u = await api.users(), me = session.user, count = r => u.filter(x => x.role === r).length;
    const chips = [["all", "All", u.length], ...ROLES.map(r => [r, roleName(r), count(r)]), ["inactive", "Deactivated", u.filter(x => !x.active).length]];
    const state = {q:"", chip:"all"};
    const draw = () => { const q = state.q.toLowerCase(), rows = u.filter(x => (state.chip === "all" || (state.chip === "inactive" ? !x.active : x.role === state.chip)) && (!q || `${x.username} ${x.name} ${x.role}`.toLowerCase().includes(q)));
      return rows.length ? `<div class="card tbl-wrap"><table class="tbl"><thead><tr><th>Person</th><th>Username</th><th>Role</th><th>Status</th><th>Created</th><th></th></tr></thead><tbody>${rows.map(x => { const self = String(x.id) === String(me.id);
        return `<tr><td data-label="Person"><span style="display:inline-flex;gap:.6rem;align-items:center"><span class="avatar" aria-hidden="true">${esc(initials(x.name || x.username))}</span><b>${esc(x.name)}</b>${self ? ` <span class="badge plain">You</span>` : ""}</span></td><td data-label="Username">${esc(x.username)}</td><td data-label="Role"><span class="role-pill">${esc(x.role)}</span></td>
          <td data-label="Status">${x.active ? `<span class="badge ok">${icon("check")} Active</span>` : `<span class="badge bad">${icon("x")} Deactivated</span>`}${x.locked ? ` <span class="badge bad">${icon("lock")} Locked</span>` : ""}</td><td data-label="Created">${esc(fmtDate(x.createdAt))}</td>
          <td class="end">${self ? `<span class="hint" title="The server does not allow changing your own account">That’s you</span>` : `<button type="button" class="btn ghost sm" data-role-change="${esc(x.id)}" data-name="${esc(x.name)}" data-role="${esc(x.role)}">Change role</button> <button type="button" class="btn ${x.active ? "ghost" : ""} sm" data-user="${esc(x.id)}" data-name="${esc(x.name)}" data-on="${x.active ? "0" : "1"}">${x.active ? "Deactivate" : "Activate"}</button> <button type="button" class="btn ghost sm" data-reset-password="${esc(x.id)}" data-name="${esc(x.name)}">Reset password</button>${x.locked ? ` <button type="button" class="btn ghost sm" data-unlock="${esc(x.id)}" data-name="${esc(x.name)}">Unlock</button>` : ""}`}</td></tr>`; }).join("")}</tbody></table></div>` : `<div class="card">${empty("search", "No accounts match", "Try a different search or filter.")}</div>`; };
    return {html:`${pageHead("Users", "Create accounts and manage who can do what. Changes take effect on the person’s next request.", `<button type="button" class="btn" data-new-user>${icon("plus")} Create an account</button>`)}
      ${toolbar({search:"Search name or username…", chips})}<div id="results">${draw()}</div>`,
      mount: () => { current = {state, update: () => { $("#results").innerHTML = draw(); }}; }};
  },

  async audit() {
    const users = await api.users(), state = {page:1, userId:"", batchId:""};
    const load = async () => { const r = await api.auditLogs({page:state.page, pageSize:20, userId:state.userId, batchId:state.batchId});
      return `${r.items.length ? `<div class="card tbl-wrap"><table class="tbl"><thead><tr><th>When</th><th>Who</th><th>What happened</th><th>Batch</th></tr></thead><tbody>${r.items.map(a => `<tr><td data-label="When" style="white-space:nowrap">${esc(fmtWhen(a.at, a.time))}</td><td data-label="Who">${esc(a.user || "System")}</td>
        <td data-label="What happened"><span style="display:inline-flex;gap:.6rem;align-items:center;text-align:left">${auditIcon(a.action)}${esc(a.action)}</span></td><td data-label="Batch">${a.batchId ? `<a class="id" href="#batch-${esc(a.batchId)}">${esc(a.batchId)}</a>` : "—"}</td></tr>`).join("")}</tbody></table>${pager(r)}</div>`
        : `<div class="card">${empty("shield", "Nothing recorded", state.userId || state.batchId ? "No entries match these filters." : "Important actions will be listed here.")}</div>`}`; };
    return {html:`${pageHead("Audit log", "The security and admin trail: sign-ins, lock-outs, account changes, rejected batches. Newest first.")}
      <div class="toolbar"><label class="search"><span class="sr">Filter by batch ID</span>${icon("search")}<input type="search" id="abatch" placeholder="Filter by batch ID…" autocomplete="off"></label>
        <label style="margin:0"><span class="sr">Filter by person</span><select id="auser" style="min-width:12rem"><option value="">Everyone</option>${users.map(x => `<option value="${esc(x.id)}">${esc(x.name || x.username)} (${esc(x.role)})</option>`).join("")}</select></label></div>
      <div id="results">${await load()}</div>`,
      mount: () => { const redraw = async () => { $("#results").style.opacity = ".5"; try { $("#results").innerHTML = await load(); } catch (e) { toast(e.message, true); } $("#results").style.opacity = ""; }; let t;
        $("#auser").onchange = e => { state.userId = e.target.value; state.page = 1; redraw(); };
        $("#abatch").oninput = e => { clearTimeout(t); t = setTimeout(() => { state.batchId = e.target.value; state.page = 1; redraw(); }, 350); };
        current = {page: n => { state.page = n; redraw(); }}; }};
  }
});
