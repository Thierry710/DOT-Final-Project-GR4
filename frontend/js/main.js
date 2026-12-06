/* ===== 9. START UP ===== */
// Auto sign-out after 5 minutes without activity
let idle;
const IDLE_MS = 5 * 60 * 1000;
const resetIdle = () => { clearTimeout(idle); if (session) idle = setTimeout(() => { logout().then(() => toast("Signed out after 5 minutes without activity.")); }, IDLE_MS); };
["click", "keydown", "touchstart"].forEach(ev => document.addEventListener(ev, resetIdle, {passive:true}));
// Skip link: move focus to the page content without changing the address
document.addEventListener("click", e => { if (e.target.closest(".skip")) { e.preventDefault(); $("#view").focus(); } });
// Light / dark mode button (appears on every screen)
document.addEventListener("click", e => { if (e.target.closest(".theme-btn")) setTheme(isDark() ? "light" : "dark"); });
// On page load, ask the server for a token with the refresh cookie. If it works the person is still signed in.
restoreSession().then(() => { resetIdle(); showShell(); }, () => showLanding());
