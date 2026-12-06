/* ===== 6. LOG IN (username + password) ===== */
const DEMO_ACCOUNTS = [["admin", "Admin"], ["producer1", "Producer"], ["inspector1", "Inspector"], ["warehouse1", "Warehouse"], ["client1", "Client"]];
let afterLogin = "";   // a page the person wanted before signing in (for example a link to a batch)

function showLogin(error = "", keepUser = "") {
  const msgs = error ? `<div class="err" role="alert">${icon("alert")}<span>${esc(error)}</span></div>` : "";
  $("#app").innerHTML = `<a class="skip" href="#f">Skip to the form</a><div class="login">
    <aside class="login-art">${logo("inline")}
      <div><h2>Know where every bag has been.</h2><p>Sign in to follow, check and move coffee through its journey.</p>
        <ul><li>${icon("bean")} Every step recorded with a date and time</li><li>${icon("shield")} Your role decides what you can see and do</li><li>${icon("qr")} A QR label for every batch</li></ul></div>
      <span class="hint" style="color:#a8937f">© ${new Date().getFullYear()} ${esc(BRAND)}</span>${brandRing("ring")}</aside>
    <div class="login-form"><div class="login-tools">${themeBtn()}</div>
      <div class="login-card"><a href="#" class="back plainlink" id="back" style="display:inline-flex;gap:.3rem;align-items:center;margin-bottom:1.2rem;text-decoration:none;font-weight:500">${icon("left")} Back to introduction</a>
        <h1>Welcome back</h1><p class="hint">Enter your username and password to continue.</p>
        <form id="f" novalidate><label for="u">Username</label><input id="u" autocomplete="username" autocapitalize="none" spellcheck="false" required value="${esc(keepUser)}">
        <label for="p">Password</label><div class="input-wrap"><input id="p" type="password" autocomplete="current-password" required><button type="button" class="btn icon ghost sm" id="eye" aria-label="Show password">${icon("eye")}</button></div>
        <div class="capslock" id="caps">${icon("alert")} Caps Lock is on</div>${msgs}
        <p style="margin-top:1.2rem"><button class="btn" id="go" style="width:100%">Log in <span class="arr">${icon("arrow")}</span></button></p></form>
        <p class="hint">No account yet? An administrator creates accounts. Ask your administrator.</p>
        ${SHOW_DEMO_LOGINS ? `<div class="demo"><span class="hint">Local development: sample accounts (password <b>Pass@123</b>)</span><div class="chips">${DEMO_ACCOUNTS.map(a => `<button type="button" class="chip" data-demo="${a[0]}">${a[1]}</button>`).join("")}</div></div>` : ""}
      </div></div></div>`;
  $("#back").onclick = e => { e.preventDefault(); showLanding(); };
  const pw = $("#p"); (keepUser ? pw : $("#u")).focus();
  $("#eye").onclick = () => { const show = pw.type === "password"; pw.type = show ? "text" : "password"; $("#eye").innerHTML = icon(show ? "eyeoff" : "eye"); $("#eye").setAttribute("aria-label", show ? "Hide password" : "Show password"); };
  pw.addEventListener("keyup", e => $("#caps").classList.toggle("on", !!(e.getModifierState && e.getModifierState("CapsLock"))));
  document.querySelectorAll("[data-demo]").forEach(b => b.onclick = () => { $("#u").value = b.dataset.demo; pw.value = "Pass@123"; $("#f").requestSubmit(); });
  $("#f").onsubmit = async e => {
    e.preventDefault();
    const u = $("#u").value.trim(), p = pw.value;
    if (!u || !p) return showLogin("Enter your username and your password.", u);
    $("#go").classList.add("busy"); $("#go").disabled = true;
    try { await api.login(u, p); start(); }
    catch (err) { showLogin(err.message, u); }
  };
}

function start() { location.hash = afterLogin || "overview"; afterLogin = ""; showShell(); }
async function logout() {
  try { await api.logout(); } catch (e) { /* the screen still signs out even if the server could not be reached */ }
  session = null; showLanding();
}
