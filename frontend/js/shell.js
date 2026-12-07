/* ===== 7. SHELL: collapsible sidebar, top bar and routing ===== */
let current = null;      // the page on screen: {update()} lets filters redraw only the list
let routeSeq = 0;        // so a slow page can never overwrite a newer one
const TITLES = {overview:"Overview", orders:"Orders", place:"Place an order", batches:"Batches", queue:"Sorting queue", stages:"Stage updates", users:"Users", audit:"Audit log", track:"Track a batch"};

function showShell() {
  const u = session.user, ph = u.role === "client" ? "Go to order number…" : "Go to batch ID…";
  $("#app").innerHTML = `<a class="skip" href="#view">Skip to main content</a><div class="shell">
    <aside class="side" id="side" aria-label="Main menu">
      <div class="brand">${logo()}</div>
      <nav id="nav" aria-label="Pages"><div class="nav-label">Menu</div></nav>
      <button class="link" id="collapse" aria-label="Collapse menu">${icon("left")}<span class="lbl">Collapse</span></button>
      <button class="link" id="out">${icon("logout")}<span class="lbl">Sign out</span></button>
      <div class="side-user"><span class="avatar" aria-hidden="true">${esc(initials(u.name))}</span><span class="who"><b>${esc(u.name)}</b><small>${esc(u.role)}</small></span></div>
    </aside>
    <div class="scrim" id="scrim"></div>
    <div class="main" id="main"><header class="top">
      <button class="btn icon ghost" id="burger" aria-label="Open or close menu">${icon("menu")}</button>
      <form class="gsearch" id="gsearch" role="search">${icon("search")}<label class="sr" for="gs">${ph}</label><input id="gs" placeholder="${ph}" autocomplete="off" spellcheck="false"></form>
      <span class="grow"></span>${themeBtn()}</header>
      <main class="content" id="view" tabindex="-1"></main></div></div>`;
  $("#nav").insertAdjacentHTML("beforeend", MENU[u.role].map(m => `<a href="#${m[0]}" data-r="${m[0]}">${icon(m[2])}<span class="lbl">${esc(m[1])}</span></a>`).join(""));
  const side = $("#side"), narrow = () => matchMedia("(max-width:900px)").matches;
  const toggle = () => narrow() ? (side.classList.toggle("open"), $("#scrim").classList.toggle("show")) : side.classList.toggle("collapsed");
  const closeMenu = () => { side.classList.remove("open"); $("#scrim").classList.remove("show"); };
  $("#burger").onclick = toggle; $("#collapse").onclick = toggle; $("#scrim").onclick = closeMenu; $("#out").onclick = logout;
  $("#nav").onclick = closeMenu;
  $("#gsearch").onsubmit = e => {
    e.preventDefault(); const v = $("#gs").value.trim(); if (!v) return;
    if (u.role === "client") { if (/^\d+$/.test(v)) location.hash = "order-" + v; else toast("Enter an order number, for example 12.", true); }
    else location.hash = "batch-" + v.toUpperCase();
    $("#gs").value = ""; $("#gs").blur();
  };
  route();
}

async function route() {
  if (!session) return;
  const seq = ++routeSeq, h = location.hash.slice(1) || "overview", u = session.user, view = $("#view"); if (!view) return;
  const m = /^(order|batch|trace)-(.+)$/.exec(h), name = m ? m[1] : h, arg = m ? decodeURIComponent(m[2]) : "";
  document.querySelectorAll("#nav a").forEach(a => { const on = a.dataset.r === h || (name === "order" && a.dataset.r === "orders") || (name === "batch" && ["batches", "queue", "stages"].includes(a.dataset.r) && a.dataset.r === (MENU[u.role].find(x => ["batches", "queue", "stages"].includes(x[0])) || [])[0]) || (name === "trace" && a.dataset.r === "track"); a.toggleAttribute("aria-current", false); if (on) a.setAttribute("aria-current", "page"); });
  const label = (MENU[u.role].find(x => x[0] === h) || [])[1] || TITLES[name] || "";
  document.title = (label ? label + " · " : "") + BRAND + " " + PRODUCT;
  if (!allowed(u.role, h)) {
    view.innerHTML = `<div class="view-in">${empty("lock", "Page not available", `Your role (${esc(u.role)}) can’t open this page. Use the menu to go somewhere else.`, `<a class="btn" href="#overview">Back to overview</a>`)}</div>`; return;
  }
  current = null; view.innerHTML = skeleton();
  try {
    const out = await PAGES[name](arg, h);
    if (seq !== routeSeq) return;                  // the person already went somewhere else
    view.innerHTML = `<div class="view-in">${typeof out === "string" ? out : out.html}</div>`;
    if (out && out.mount) out.mount(view);
    countUp(view); view.scrollIntoView({block:"start"}); $("#main").scrollTop = 0;
    if (!matchMedia("(pointer:coarse)").matches) view.focus({preventScroll:true});
  } catch (err) {
    if (seq !== routeSeq) return;
    if (err.status === 401 && !session) return showLogin("Your session ended. Please log in again.");
    view.innerHTML = `<div class="view-in">${errorBox(err.message)}</div>`;
  }
}
