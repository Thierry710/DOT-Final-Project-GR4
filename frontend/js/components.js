/* ===== 5c. PAGE PIECES used by several screens: badges, progress line, timeline, tables, empty states ===== */
function badge(stage) {
  if (stage === FAILED) return `<span class="badge bad">${icon("x")} Failed</span>`;
  if (stage === "Delivered") return `<span class="badge ok">${icon("checkc")} Delivered</span>`;
  if (stage === "Passed") return `<span class="badge ok">${icon("check")} Passed</span>`;
  if (stage === "Sorting") return `<span class="badge warn">${icon("clock")} Sorting</span>`;
  return `<span class="badge plain"><span class="dot"></span>${esc(stageName(stage))}</span>`;
}
const orderBadge = o => o.status === "Completed" ? `<span class="badge ok">${icon("checkc")} Completed</span>`
  : o.status === "Cancelled" ? `<span class="badge bad">${icon("x")} Cancelled</span>`
  : o.status === "Fulfilling" ? `<span class="badge warn">${icon("clock")} Fulfilling</span>` : `<span class="badge plain"><span class="dot"></span>Open</span>`;

// One horizontal line of all 10 stages. Done steps fill in; a failed batch stops at Sorting and shows Failed.
function pipeline(stage) {
  const failed = stage === FAILED, cur = failed ? STAGES.indexOf("Sorting") : STAGES.indexOf(stage);
  const pct = Math.round(cur / (STAGES.length - 1) * 100);
  return `<div class="pipe${failed ? " failed" : ""}" role="img" aria-label="Stage ${cur + 1} of ${STAGES.length}: ${esc(failed ? "Failed at sorting" : stageName(stage))}">
    <div class="pipe-track"><div class="pipe-fill" style="--w:${pct}%"></div></div>
    <ol>${STAGES.map((s, i) => `<li class="${i < cur || (i === cur && !failed && stage === "Delivered") ? "done" : i === cur ? (failed ? "fail" : "now") : ""}" title="${esc(stageName(s))}"><span class="pdot">${i < cur || stage === "Delivered" ? icon("check") : failed && i === cur ? icon("x") : i + 1}</span><span class="plbl">${esc(stageName(s))}</span></li>`).join("")}</ol></div>`;
}
// Vertical history. `events` are {stage, at, time, who?, notes?}. Staff see who did each step; clients and the public do not.
function timeline(events, current) {
  const failed = current === FAILED, cur = failed ? STAGES.indexOf("Sorting") : STAGES.indexOf(current);
  const seen = {}; events.forEach(e => { seen[e.stage] = e; });
  const rows = STAGES.map((s, i) => ({s, e:seen[s], cls:i < cur || (i === cur && failed) ? "done" : i === cur ? (current === "Delivered" ? "done" : "now") : "later"}));
  if (failed) rows.push({s:FAILED, e:seen[FAILED], cls:"fail"});
  return `<ol class="tl" aria-label="History">${rows.map((x, i) => `<li class="${x.cls}" style="--i:${i}"><strong>${esc(stageName(x.s))}</strong>
    <span class="hint">${x.e ? esc(fmtWhen(x.e.at, x.e.time)) + (x.e.who ? ` · ${esc(x.e.who)}` : "") : x.cls === "later" ? "Not reached yet" : ""}</span>${x.e && x.e.notes ? `<span class="hint">${esc(x.e.notes)}</span>` : ""}</li>`).join("")}</ol>`;
}
const tile = (n, label, ic = "bean", hint = "") => `<div class="card tile"><span class="tile-ic">${icon(ic)}</span><b data-count="${esc(n)}">${esc(n)}</b><span class="tile-l">${esc(label)}</span>${hint ? `<span class="tile-h">${esc(hint)}</span>` : ""}</div>`;
const empty = (ic, title, text, action = "") => `<div class="empty">${icon(ic)}<h3>${esc(title)}</h3><p>${text}</p>${action}</div>`;
const pageHead = (title, sub = "", right = "") => `<div class="page-head"><div><h1>${esc(title)}</h1>${sub ? `<p class="sub">${sub}</p>` : ""}</div>${right ? `<div class="head-actions">${right}</div>` : ""}</div>`;
const skeleton = (rows = 4) => `<div class="skel-wrap" aria-hidden="true"><div class="skel skel-title"></div><div class="skel-tiles"><div class="skel"></div><div class="skel"></div><div class="skel"></div><div class="skel"></div></div>${Array.from({length:rows}, () => `<div class="skel skel-row"></div>`).join("")}</div>`;
const errorBox = (msg, retry = true) => `<div class="empty err-box" role="alert">${icon("alert")}<h3>Could not load this page</h3><p>${esc(msg)}</p>${retry ? `<button type="button" class="btn" data-retry>${icon("refresh")} Try again</button>` : ""}</div>`;

// Search box + filter pills used on list pages. `chips` is [[value, label], ...]; the first chip is "All".
const toolbar = ({search = "Search…", chips = [], extra = ""} = {}) => `<div class="toolbar">
  <label class="search">${icon("search")}<span class="sr">Search</span><input type="search" data-filter="q" placeholder="${esc(search)}" autocomplete="off"></label>
  ${chips.length ? `<div class="chips" role="group" aria-label="Filter">${chips.map((c, i) => `<button type="button" class="chip${i === 0 ? " on" : ""}" data-chip="${esc(c[0])}" aria-pressed="${i === 0}">${esc(c[1])}${c[2] !== undefined ? `<small>${esc(c[2])}</small>` : ""}</button>`).join("")}</div>` : ""}${extra}</div>`;

// A small bar chart made of plain HTML: how many batches are in each stage.
function stageBars(batches) {
  const count = s => batches.filter(b => b.stage === s).length, rows = [...STAGES, FAILED].map(s => [s, count(s)]), max = Math.max(1, ...rows.map(r => r[1]));
  return `<div class="bars" role="list">${rows.map(([s, n], i) => `<div class="bar-row${s === FAILED ? " bad" : ""}" role="listitem" style="--i:${i}"><span class="bar-l">${esc(stageName(s))}</span><span class="bar-t"><span class="bar-f" style="--w:${n / max * 100}%"></span></span><span class="bar-n">${n}</span></div>`).join("")}</div>`;
}
// Paging controls: `info` is {page, pageSize, total}.
const pager = ({page, pageSize, total}) => { const pages = Math.max(1, Math.ceil(total / pageSize));
  return `<nav class="pager" aria-label="Pages"><span class="hint">${total ? `${(page - 1) * pageSize + 1}–${Math.min(page * pageSize, total)} of ${total}` : "No entries"}</span>
  <span><button type="button" class="btn ghost sm" data-page="${page - 1}" ${page <= 1 ? "disabled" : ""}>${icon("left")} Previous</button> <span class="pg">Page ${page} of ${pages}</span> <button type="button" class="btn ghost sm" data-page="${page + 1}" ${page >= pages ? "disabled" : ""}>Next ${icon("right")}</button></span></nav>`; };
