/* ===== 5. SMALL HELPERS: text safety, icons, dates, toast, dialogs, light/dark mode ===== */
const $ = s => document.querySelector(s);
const $$ = s => [...document.querySelectorAll(s)];
// Every piece of text that came from a person or the server goes through esc() before it is put in the page.
const esc = t => String(t ?? "").replace(/[&<>"'`]/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;","`":"&#96;"}[c]));

/* ---- icons: simple outlined drawings, all 24 x 24, coloured by the text colour around them ---- */
const ICONS = {
  home:'<path d="M3 11l9-8 9 8"/><path d="M5 10v10h5v-6h4v6h5V10"/>',
  orders:'<rect x="5" y="4" width="14" height="17" rx="2"/><path d="M9 4h6v3H9z"/><path d="M9 12h6M9 16h4"/>',
  plus:'<path d="M12 5v14M5 12h14"/>',
  qr:'<rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><path d="M14 14h3v3h-3zM20 14v3M17 20h4"/>',
  bean:'<ellipse cx="12" cy="12" rx="6.5" ry="9.5" transform="rotate(28 12 12)"/><path d="M8.5 5.2c4 2.6-1.8 5.2 1.6 8s-.4 4.6 2.4 7"/>',
  check:'<path d="M5 12.5l4.5 4.5L19 7.5"/>',
  checkc:'<circle cx="12" cy="12" r="9"/><path d="M8 12.5l3 3 5-6"/>',
  truck:'<path d="M3 6h11v10H3zM14 9h4l3 3v4h-7"/><circle cx="7" cy="18" r="1.8"/><circle cx="17" cy="18" r="1.8"/>',
  users:'<circle cx="9" cy="8" r="3.2"/><path d="M3 20c0-3.5 2.7-6 6-6s6 2.5 6 6"/><path d="M16 5.2a3 3 0 010 5.6M18 14.6c2 .8 3 2.6 3 5.4"/>',
  user:'<circle cx="12" cy="8" r="3.6"/><path d="M5 20c0-3.8 3.1-6.5 7-6.5s7 2.7 7 6.5"/>',
  shield:'<path d="M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z"/><path d="M9 12l2 2 4-4"/>',
  search:'<circle cx="11" cy="11" r="6.5"/><path d="M16 16l5 5"/>',
  sun:'<circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1.4 1.4M17.6 17.6L19 19M5 19l1.4-1.4M17.6 6.4L19 5"/>',
  moon:'<path d="M20 14.5A8.5 8.5 0 119.5 4a7 7 0 0010.5 10.5z"/>',
  menu:'<path d="M4 7h16M4 12h16M4 17h16"/>',
  x:'<path d="M6 6l12 12M18 6L6 18"/>',
  left:'<path d="M15 5l-7 7 7 7"/>', right:'<path d="M9 5l7 7-7 7"/>', down:'<path d="M5 9l7 7 7-7"/>',
  arrow:'<path d="M5 12h14M13 6l6 6-6 6"/>',
  logout:'<path d="M10 4H5v16h5M15 8l4 4-4 4M19 12H9"/>',
  print:'<path d="M7 9V3h10v6"/><rect x="4" y="9" width="16" height="8" rx="2"/><path d="M7 14h10v7H7z"/>',
  download:'<path d="M12 4v11M7 11l5 5 5-5M5 20h14"/>',
  copy:'<rect x="8" y="8" width="12" height="12" rx="2"/><path d="M16 8V5a1 1 0 00-1-1H5a1 1 0 00-1 1v10a1 1 0 001 1h3"/>',
  alert:'<path d="M12 3l10 18H2z"/><path d="M12 10v5M12 18v.01"/>',
  info:'<circle cx="12" cy="12" r="9"/><path d="M12 11v6M12 7.5v.01"/>',
  clock:'<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
  leaf:'<path d="M5 19c0-8 5-14 15-15 0 10-5 15-13 15"/><path d="M5 19c3-5 6-8 10-10"/>',
  cup:'<path d="M5 8h12v6a5 5 0 01-5 5h-2a5 5 0 01-5-5z"/><path d="M17 9h1.5a2.5 2.5 0 010 5H17M8 3v2M12 3v2"/>',
  lock:'<rect x="5" y="11" width="14" height="9" rx="2"/><path d="M8 11V8a4 4 0 018 0v3"/>',
  eye:'<path d="M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12z"/><circle cx="12" cy="12" r="3"/>',
  eyeoff:'<path d="M3 3l18 18M10 6.2A9 9 0 0112 5c6 0 10 7 10 7a17 17 0 01-3.2 3.9M6.1 7.5C3.6 9.3 2 12 2 12s4 7 10 7a9 9 0 004-1"/>',
  refresh:'<path d="M20 7v5h-5"/><path d="M20 12a8 8 0 10-2.3 5.7"/>',
  filter:'<path d="M3 5h18l-7 8v6l-4-2v-4z"/>',
  box:'<path d="M3 8l9-5 9 5v8l-9 5-9-5z"/><path d="M3 8l9 5 9-5M12 13v8"/>',
  flask:'<path d="M9 3h6M10 3v6L4.5 19a1.5 1.5 0 001.3 2h12.4a1.5 1.5 0 001.3-2L14 9V3"/><path d="M7.5 15h9"/>',
  scale:'<path d="M12 4v16M6 20h12M5 7h14"/><path d="M5 7l-3 7a3 3 0 006 0zM19 7l-3 7a3 3 0 006 0z"/>',
  pin:'<path d="M12 21s7-6 7-11a7 7 0 10-14 0c0 5 7 11 7 11z"/><circle cx="12" cy="10" r="2.5"/>',
  calendar:'<rect x="4" y="5" width="16" height="15" rx="2"/><path d="M4 10h16M9 3v4M15 3v4"/>',
  mail:'<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 7l9 6 9-6"/>',
  phone:'<path d="M5 4h4l2 5-2.5 1.5a11 11 0 005 5L15 13l5 2v4a2 2 0 01-2 2A16 16 0 013 6a2 2 0 012-2z"/>',
  warehouse:'<path d="M3 21V9l9-5 9 5v12M7 21v-7h10v7"/>',
  link:'<path d="M10 14a4 4 0 005.7 0l3-3a4 4 0 00-5.7-5.7l-1 1"/><path d="M14 10a4 4 0 00-5.7 0l-3 3A4 4 0 0011 18.7l1-1"/>',
  list:'<path d="M8 6h12M8 12h12M8 18h12M4 6h.01M4 12h.01M4 18h.01"/>',
  spark:'<path d="M12 3l2 6 6 2-6 2-2 6-2-6-6-2 6-2z"/>'
};
const icon = (name, cls = "") => `<svg class="ic ${cls}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">${ICONS[name] || ""}</svg>`;

/* ---- the TraceLinq mark: a coffee bean (left half espresso, right half caramel), as in the brand sheet ---- */
const beanMark = (cls = "") => `<svg class="bean ${cls}" viewBox="0 0 40 56" aria-hidden="true" focusable="false"><ellipse cx="20" cy="28" rx="16" ry="24" fill="#8a5330"/><path d="M21.5 4.3C8 16 31 24 19.5 34.5S27 46 19.5 51.7A16 24 0 0 1 21.5 4.3z" fill="#2b1f1a"/><path d="M21.5 4.3C8 16 31 24 19.5 34.5S27 46 19.5 51.7" fill="none" stroke="#efe5d8" stroke-width="1.2" stroke-linecap="round" opacity=".75"/></svg>`;
const logo = (cls = "") => `<span class="logo ${cls}">${beanMark()}<span class="logo-word"><b>TRACE</b><i>LINQ</i></span></span>`;

/* ---- dates: the server sends yyyy-mm-dd (and a time); show them the way people read them ---- */
const MONTHS = ["Jan","Feb","Mar","Apr","May","Jun","Jul","Aug","Sep","Oct","Nov","Dec"];
function fmtDate(v) { const m = /^(\d{4})-(\d\d)-(\d\d)/.exec(String(v || "")); return m ? `${+m[3]} ${MONTHS[+m[2] - 1]} ${m[1]}` : ""; }
const fmtWhen = (d, t) => d ? fmtDate(d) + (t ? `, ${t}` : "") : "";
const fmtNum = n => Number(n).toLocaleString("en", {maximumFractionDigits:2});
const fmtQty = o => `${esc(fmtNum(o.quantity ?? o.weight))} ${esc(o.unit)}`;
// "3 days to go" / "2 days overdue" for an order's needed-by date.
function dueText(dateStr) {
  const m = /^(\d{4})-(\d\d)-(\d\d)/.exec(dateStr || ""); if (!m) return "";
  const days = Math.round((new Date(+m[1], +m[2] - 1, +m[3]) - new Date(new Date().setHours(0, 0, 0, 0))) / 864e5);
  return days === 0 ? "due today" : days > 0 ? `${days} day${days === 1 ? "" : "s"} to go` : `${-days} day${days === -1 ? "" : "s"} overdue`;
}
const initials = name => String(name || "?").trim().split(/\s+/).slice(0, 2).map(w => w[0]).join("").toUpperCase();
const greeting = () => { const h = new Date().getHours(); return h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening"; };

/* ---- toast: errors stay longer than good news, because they can be long (for example the moisture message) ---- */
function toast(msg, bad = false) {
  let box = $("#toasts"); if (!box) { box = document.createElement("div"); box.id = "toasts"; box.setAttribute("aria-live", "polite"); document.body.append(box); }
  const t = document.createElement("div"); t.className = "toast" + (bad ? " bad" : ""); t.setAttribute("role", bad ? "alert" : "status");
  t.innerHTML = `${icon(bad ? "alert" : "checkc")}<span>${esc(msg)}</span><button type="button" class="toast-x" aria-label="Dismiss">${icon("x")}</button>`;
  const close = () => { t.classList.add("out"); setTimeout(() => t.remove(), 220); };
  t.querySelector(".toast-x").onclick = close; box.append(t); setTimeout(close, bad ? 8000 : 3200);
}

/* ---- dialogs: built on the browser's own <dialog>, so focus is trapped and Esc closes them ---- */
function dialog({title, body, actions = "", wide = false, onMount}) {
  return new Promise(resolve => {
    const d = document.createElement("dialog"); d.className = "modal" + (wide ? " wide" : "");
    d.setAttribute("aria-labelledby", "dlg-title");
    d.innerHTML = `<div class="modal-head"><h2 id="dlg-title">${esc(title)}</h2><button type="button" class="btn icon ghost" data-close aria-label="Close">${icon("x")}</button></div><div class="modal-body">${body}</div>${actions ? `<div class="modal-foot">${actions}</div>` : ""}`;
    document.body.append(d);
    let result = null;
    d.close_ = v => { result = v; d.close(); };
    d.addEventListener("close", () => { d.remove(); resolve(result); });
    d.addEventListener("click", e => { if (e.target === d || e.target.closest("[data-close]")) d.close_(null); });   // click on the dim area or the X
    d.showModal();
    if (onMount) onMount(d);
    const first = d.querySelector("[autofocus], input, select, textarea"); if (first) first.focus();
  });
}
// "Are you sure?" with a real question and a clear button label. Resolves true or false.
async function confirmBox({title, text, ok = "Confirm", danger = false}) {
  return await dialog({title, body:`<p class="modal-text">${text}</p>`, actions:`<button type="button" class="btn ghost" data-close>Cancel</button><button type="button" class="btn ${danger ? "danger" : ""}" data-ok autofocus>${esc(ok)}</button>`,
    onMount: d => d.querySelector("[data-ok]").onclick = () => d.close_(true)}) === true;
}

/* ---- light / dark mode: the choice is remembered on this device (the only thing saved in the browser) ---- */
const isDark = () => document.documentElement.dataset.theme ? document.documentElement.dataset.theme === "dark" : matchMedia("(prefers-color-scheme:dark)").matches;
const themeBtn = () => `<button type="button" class="btn icon ghost theme-btn" aria-label="${isDark() ? "Switch to light mode" : "Switch to dark mode"}" title="${isDark() ? "Light mode" : "Dark mode"}">${icon(isDark() ? "sun" : "moon")}</button>`;
function setTheme(t) {
  document.documentElement.dataset.theme = t;
  try { localStorage.setItem("theme", t); } catch (e) { /* private mode: just skip saving */ }
  document.querySelectorAll(".theme-btn").forEach(b => { b.outerHTML = themeBtn(); });
}
try { const t = localStorage.getItem("theme"); if (t === "dark" || t === "light") document.documentElement.dataset.theme = t; } catch (e) { /* nothing saved */ }

/* ---- count-up numbers and reveal-on-scroll ---- */
const reduceMotion = () => matchMedia("(prefers-reduced-motion:reduce)").matches;
function countUp(root = document) {
  root.querySelectorAll("[data-count]").forEach(el => {
    const to = Number(el.dataset.count); if (!isFinite(to) || reduceMotion() || to < 2) { el.textContent = fmtNum(to); return; }
    const t0 = performance.now(), dur = 700;
    const tick = now => { const k = Math.min(1, (now - t0) / dur); el.textContent = fmtNum(Math.round(to * (1 - Math.pow(1 - k, 3)))); if (k < 1) requestAnimationFrame(tick); };
    requestAnimationFrame(tick);
  });
}
function revealOnScroll(root = document) {
  const els = root.querySelectorAll(".reveal");
  if (!("IntersectionObserver" in window) || reduceMotion()) { els.forEach(e => e.classList.add("in")); return; }
  const io = new IntersectionObserver(es => es.forEach(e => { if (e.isIntersecting) { e.target.classList.add("in"); io.unobserve(e.target); } }), {threshold:.15});
  els.forEach(e => io.observe(e));
}
