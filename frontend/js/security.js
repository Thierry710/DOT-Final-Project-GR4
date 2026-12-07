/* ===== 6c. FORCED PASSWORD CHANGE + SECURITY SETTINGS (change password, two-factor) ===== */

// Full-screen and blocking: shown right after sign-in when the account still carries a
// temporary password (just created, or just reset by an admin). Nothing else is reachable
// until the password is changed, since the server rejects every other request meanwhile.
function showForcedPasswordChange() {
  $("#app").innerHTML = `<a class="skip" href="#f3">Skip to the form</a><div class="login">
    <aside class="login-art">${logo("inline")}
      <div><h2>Let’s set a password only you know.</h2><p>Your account was created (or reset) with a temporary password. Choose a new one before continuing.</p></div>
      <span class="hint" style="color:#a8937f">© ${new Date().getFullYear()} ${esc(BRAND)}</span>${brandRing("ring")}</aside>
    <div class="login-form"><div class="login-tools">${themeBtn()}</div>
      <div class="login-card"><h1>Change your password</h1><p class="hint">Enter your current (temporary) password and a new one.</p>
        ${changePasswordFormHtml("f3")}
      </div></div></div>`;
  mountChangePasswordForm("f3", () => { location.hash = afterLogin || "overview"; afterLogin = ""; showShell(); });
}

const changePasswordFormHtml = id => `<form id="${id}" novalidate>
  <label for="${id}-cur">Current password</label><input id="${id}-cur" type="password" autocomplete="current-password" required>
  <label for="${id}-new">New password</label><input id="${id}-new" type="password" autocomplete="new-password" required>
  <p class="hint" style="margin-top:.3rem">At least 8 characters, with letters and numbers.</p>
  <div id="${id}-err"></div>
  <p style="margin-top:1.2rem"><button class="btn" id="${id}-go" style="width:100%">Change password <span class="arr">${icon("arrow")}</span></button></p></form>`;

function mountChangePasswordForm(id, onDone) {
  const f = $(`#${id}`), go = $(`#${id}-go`), err = $(`#${id}-err`);
  f.onsubmit = async e => {
    e.preventDefault();
    const cur = $(`#${id}-cur`).value, next = $(`#${id}-new`).value;
    err.innerHTML = ""; go.classList.add("busy"); go.disabled = true;
    try { await api.changePassword(cur, next); toast("Password changed."); onDone(); }
    catch (ex) { err.innerHTML = `<div class="err" role="alert">${icon("alert")}<span>${esc(ex.message)}</span></div>`; go.classList.remove("busy"); go.disabled = false; }
  };
}

PAGES.security = async function () {
  const u = session.user;
  return {
    html: `${pageHead("Security", "Manage your password and two-factor authentication.")}
      <div class="split">
        <div class="card"><h2>Change password</h2>${changePasswordFormHtml("secpw")}</div>
        <div class="card"><h2>Two-factor authentication</h2>
          <p class="hint">${u.twoFactorEnabled ? "Two-factor authentication is on. You will be asked for a code from your authenticator app every time you log in." : "Add a second step at login using a code from an authenticator app (such as Google Authenticator or Authy)."}</p>
          <p style="margin-top:1rem">${u.twoFactorEnabled
            ? `<button type="button" class="btn ghost" id="sec-disable">${icon("x")} Turn off two-factor authentication</button>`
            : `<button type="button" class="btn" id="sec-enable">${icon("shield")} Turn on two-factor authentication</button>`}</p>
        </div>
      </div>`,
    mount: () => {
      mountChangePasswordForm("secpw", () => {});
      if (u.twoFactorEnabled) $("#sec-disable").onclick = disableTwoFactorFlow;
      else $("#sec-enable").onclick = enableTwoFactorFlow;
    }
  };
};

async function enableTwoFactorFlow() {
  let setup;
  try { setup = await api.setupTwoFactor(); } catch (e) { toast(e.message, true); return; }
  const r = await dialog({
    title: "Turn on two-factor authentication",
    body: `<p class="modal-text">Scan this code with an authenticator app, then enter the 6-digit code it shows.</p>
      <div style="display:flex;justify-content:center;margin:1rem 0">${QR.svg(setup.otpAuthUri, {label:"Two-factor QR code"}).replace("<svg ", '<svg style="width:200px;height:200px" ')}</div>
      <p class="hint" style="text-align:center;word-break:break-all">Can’t scan it? Enter this key by hand: <b>${esc(setup.secret)}</b></p>
      <label for="2fa-code">6-digit code</label><input id="2fa-code" inputmode="numeric" pattern="[0-9]*" maxlength="6" autocomplete="one-time-code" style="margin-top:.4rem">
      <div id="2fa-err"></div>`,
    actions: `<button type="button" class="btn ghost" data-close>Cancel</button><button type="button" class="btn" id="2fa-ok" autofocus>Turn on</button>`,
    onMount: d => {
      d.querySelector("#2fa-ok").onclick = async () => {
        const code = d.querySelector("#2fa-code").value.trim(), btn = d.querySelector("#2fa-ok"), err = d.querySelector("#2fa-err");
        if (!/^\d{6}$/.test(code)) { err.innerHTML = `<div class="err" role="alert">${icon("alert")}<span>Enter the 6-digit code.</span></div>`; return; }
        btn.classList.add("busy"); btn.disabled = true;
        try { await api.enableTwoFactor(code); d.close_(true); }
        catch (ex) { err.innerHTML = `<div class="err" role="alert">${icon("alert")}<span>${esc(ex.message)}</span></div>`; btn.classList.remove("busy"); btn.disabled = false; }
      };
    }
  });
  if (r === true) { toast("Two-factor authentication is on."); route(); }
}

async function disableTwoFactorFlow() {
  const r = await dialog({
    title: "Turn off two-factor authentication",
    body: `<p class="modal-text">Enter your password to confirm.</p><label for="2fa-off-pw">Password</label><input id="2fa-off-pw" type="password" autocomplete="current-password"><div id="2fa-off-err"></div>`,
    actions: `<button type="button" class="btn ghost" data-close>Cancel</button><button type="button" class="btn danger" id="2fa-off-ok" autofocus>Turn off</button>`,
    onMount: d => {
      d.querySelector("#2fa-off-ok").onclick = async () => {
        const pw = d.querySelector("#2fa-off-pw").value, btn = d.querySelector("#2fa-off-ok"), err = d.querySelector("#2fa-off-err");
        btn.classList.add("busy"); btn.disabled = true;
        try { await api.disableTwoFactor(pw); d.close_(true); }
        catch (ex) { err.innerHTML = `<div class="err" role="alert">${icon("alert")}<span>${esc(ex.message)}</span></div>`; btn.classList.remove("busy"); btn.disabled = false; }
      };
    }
  });
  if (r === true) { toast("Two-factor authentication is off."); route(); }
}
