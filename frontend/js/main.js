/* ===== 9. START UP ===== */
// Auto sign-out after 5 minutes without activity. One minute before, a dialog asks if the person is still there.
let idle, asking = false;
const IDLE_MS = 5 * 60 * 1000, WARN_MS = 60 * 1000;
async function askStillThere() {
  if (!session || asking) return; asking = true; let left = WARN_MS / 1000, iv;
  const r = await dialog({title:"Still there?", body:`<p class="modal-text">For your safety you will be signed out in <b id="idleleft">${left}</b> seconds.</p>`,
    actions:`<button type="button" class="btn ghost" data-out>Sign out now</button><button type="button" class="btn" data-close autofocus>Stay signed in</button>`,
    onMount: d => { iv = setInterval(() => { left--; const s = d.querySelector("#idleleft"); if (s) s.textContent = left; if (left <= 0) d.close_("out"); }, 1000); d.querySelector("[data-out]").onclick = () => d.close_("out"); }});
  clearInterval(iv); asking = false;
  if (r === "out" || !session) { if (session) { await logout(); toast("Signed out after 5 minutes without activity."); } } else resetIdle();
}
const resetIdle = () => { if (asking) return; clearTimeout(idle); if (session) idle = setTimeout(askStillThere, IDLE_MS - WARN_MS); };
["click", "keydown", "touchstart"].forEach(ev => document.addEventListener(ev, resetIdle, {passive:true}));
// Skip link: move focus to the page content without changing the address
document.addEventListener("click", e => { if (e.target.closest(".skip")) { e.preventDefault(); const v = $("#view") || $("#main") || $("#f"); if (v) v.focus(); } });
// Keep the theme button in step with the system setting when no choice was saved
matchMedia("(prefers-color-scheme:dark)").addEventListener("change", () => document.querySelectorAll(".theme-btn").forEach(b => { b.outerHTML = themeBtn(); }));

// Address changes: inside the app when signed in; otherwise only the public tracking page is available.
function onHash() {
  if (session) return route();
  const h = location.hash.slice(1);
  if (h.startsWith("trace-")) showTrace(decodeURIComponent(h.slice(6)));
}
window.addEventListener("hashchange", onHash);

// On page load, ask the server for a token with the refresh cookie. If it works the person is still signed in.
restoreSession().then(() => { resetIdle(); if (session.user.mustChangePassword) showForcedPasswordChange(); else showShell(); }, () => {
  const h = location.hash.slice(1);
  if (h.startsWith("trace-")) return showTrace(decodeURIComponent(h.slice(6)));
  afterLogin = h && h !== "overview" && !h.startsWith("trace") ? h : "";
  showLanding();
});
