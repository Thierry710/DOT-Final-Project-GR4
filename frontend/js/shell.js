/* ===== 7. SHELL: collapsible sidebar + routing ===== */
function showShell() {
  const u = session.user;
  $("#app").innerHTML = `<a class="skip" href="#view">Skip to main content</a><div class="shell">
    <aside class="side" id="side" aria-label="Main menu">
      <div class="brand">☕ <span>Coffee Tracker</span></div>
      <nav id="nav"></nav>
      <button class="link" id="collapse" aria-label="Collapse menu"><span class="ic" aria-hidden="true">«</span><span class="lbl">Collapse</span></button>
      <button class="link" id="out"><span class="ic" aria-hidden="true">⏻</span><span class="lbl">Sign out</span></button>
    </aside>
    <div class="scrim" id="scrim"></div>
    <div class="main"><header class="top">
      <button class="btn ghost" id="burger" aria-label="Open or close menu">☰</button>
      <span class="who">${esc(u.name)}<br>${u.role}</span>${themeBtn()}</header>
      <main class="content" id="view" tabindex="-1"></main></div></div>`;
  $("#nav").innerHTML = MENU[u.role].map(m => `<a href="#${m[0]}" data-r="${m[0]}"><span class="ic" aria-hidden="true">${m[2]}</span><span class="lbl">${m[1]}</span></a>`).join("");
  const side = $("#side"), narrow = () => matchMedia("(max-width:760px)").matches;
  const toggle = () => narrow() ? (side.classList.toggle("open"), $("#scrim").classList.toggle("show")) : side.classList.toggle("collapsed");
  $("#burger").onclick = toggle; $("#collapse").onclick = toggle; $("#scrim").onclick = toggle; $("#out").onclick = logout;
  $("#nav").onclick = () => { side.classList.remove("open"); $("#scrim").classList.remove("show"); };
  route();
}
async function route() {
  if (!session) return;
  const r = location.hash.slice(1) || "overview", u = session.user, view = $("#view");
  document.querySelectorAll("#nav a").forEach(a => a.toggleAttribute("aria-current", false) || (a.dataset.r === r && a.setAttribute("aria-current", "page")));
  if (!allowed(u.role, r)) {
    view.innerHTML = `<h1>Page not available</h1><p>Your role (${u.role}) can’t open this page. Use the menu to go somewhere else.</p>`; return;
  }
  view.innerHTML = `<p class="hint" role="status">Loading…</p>`;
  try { view.innerHTML = await PAGES[r.startsWith("order-") ? "order" : r](r); view.focus(); }
  catch (err) { view.innerHTML = `<div class="err" role="alert">Could not load this page: ${esc(err.message)}</div>`; }
}
window.addEventListener("hashchange", route);
