/* ===== 6. LOG IN (username + password) ===== */
const authShell = (inner, tagline) => `<div class="login"><aside class="login-art"><div class="mark" aria-hidden="true">☕</div><h2>${BRAND}</h2><p>${tagline}</p></aside><div class="login-form"><div class="login-tools">${themeBtn()}</div><div class="card"><a href="#" class="plainlink back" id="back">← Back to introduction</a>${inner}</div></div></div>`;

function showLogin(error = "") {
  const msgs = error ? `<div class="err" role="alert">${esc(error)}</div>` : "";
  $("#app").innerHTML = authShell(`<h1>Log in</h1><p class="hint">Welcome back. Enter your username and password.</p>
    <form id="f" novalidate><label for="u">Username</label><input id="u" autocomplete="username" required>
    <label for="p">Password</label><input id="p" type="password" autocomplete="current-password" required>${msgs}
    <p><button class="btn" id="go">Log in</button></p></form>
    <p class="hint">No account yet? An administrator creates accounts. Ask your administrator.</p>`, "Follow every batch from harvest to delivery.");
  $("#back").onclick = e => { e.preventDefault(); showLanding(); };
  $("#u").focus();
  $("#f").onsubmit = async e => {
    e.preventDefault(); $("#go").disabled = true;
    try { await api.login($("#u").value, $("#p").value); start(); }
    catch (err) { showLogin(err.message); }
  };
}

function start() { location.hash = "overview"; showShell(); }
async function logout() {
  try { await api.logout(); } catch (e) { /* the screen still signs out even if the server could not be reached */ }
  session = null; showLanding();
}
