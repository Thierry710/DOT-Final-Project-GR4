/* ===== 5b. INTRODUCTION PAGE: shown before the login ===== */
const brandRing = (cls = "") => `<svg class="ring-mark ${cls}" viewBox="0 0 140 140" role="img" aria-label="Know every step. Trace every batch."><defs><path id="ringpath" d="M70 70m-52 0a52 52 0 1 1 104 0a52 52 0 1 1-104 0"/></defs>
  <circle cx="70" cy="70" r="66" fill="none" stroke="currentColor" stroke-width="1.2"/><circle cx="70" cy="70" r="40" fill="none" stroke="currentColor" stroke-width=".6" opacity=".5"/>
  <text font-size="10.5" letter-spacing="3.2" font-weight="500" fill="currentColor"><textPath href="#ringpath" startOffset="2">KNOW EVERY STEP · TRACE EVERY BATCH · </textPath></text>
  <g transform="translate(58 50) scale(.6)">${beanMark().replace(/<\/?svg[^>]*>/g, "")}</g></svg>`;

// The picture on the right of the first screen: a kraft bag, a cup, loose beans and a branch, drawn as SVG (no image files to load).
const heroScene = () => `<svg class="scene" viewBox="0 0 640 560" role="img" aria-label="A bag of TraceLinq coffee next to a paper cup">
  <defs>
    <linearGradient id="kraft" x1="0" x2="1"><stop offset="0" stop-color="#d8b88a"/><stop offset=".55" stop-color="#cfa974"/><stop offset="1" stop-color="#bf935d"/></linearGradient>
    <linearGradient id="kraftSide" x1="0" x2="1"><stop offset="0" stop-color="#9c7142"/><stop offset="1" stop-color="#7d5630"/></linearGradient>
    <linearGradient id="cup" x1="0" x2="1"><stop offset="0" stop-color="#e9e3da"/><stop offset=".4" stop-color="#fffdf9"/><stop offset="1" stop-color="#e3dccf"/></linearGradient>
    <linearGradient id="stone" x1="0" x2="0" y1="0" y2="1"><stop offset="0" stop-color="#d7d0c6"/><stop offset="1" stop-color="#b9b0a3"/></linearGradient>
  </defs>
  <ellipse cx="330" cy="300" rx="270" ry="240" fill="#efe6d9" opacity=".7"/>
  <g class="float c" opacity=".92"><path d="M590 40C560 120 540 200 520 300" fill="none" stroke="#2b1f1a" stroke-width="3" stroke-linecap="round"/>
    ${[[585,70,-40],[568,115,35],[575,150,-35],[552,185,38],[559,225,-32],[536,255,34],[600,100,10],[582,190,12]].map(([x, y, r]) => `<path d="M${x} ${y}c-20 -34 4 -62 34 -66c6 32 -8 62 -34 66z" fill="#2b1f1a" transform="rotate(${r} ${x} ${y})"/>`).join("")}</g>
  <g class="tilt" id="heroTilt">
    <rect x="70" y="462" width="500" height="52" rx="10" fill="url(#stone)"/><rect x="70" y="462" width="500" height="9" rx="4" fill="#e6e0d6"/>
    <ellipse cx="300" cy="476" rx="200" ry="10" fill="#000" opacity=".1"/>
    <!-- bag -->
    <path d="M168 120h180v346H168z" fill="url(#kraft)"/><path d="M348 120l58 24v296l-58 26z" fill="url(#kraftSide)"/>
    <path d="M168 120h180l58 24H226z" fill="#e4c89d"/><path d="M168 120h180v26H168z" fill="#c79f6a"/>
    ${[0, 1, 2, 3, 4].map(i => `<path d="M168 ${128 + i * 5}h180" stroke="#a9804c" stroke-width="1" opacity=".55"/>`).join("")}
    <g opacity=".55" fill="#6a4426">${[[372, 230, 24, 44, 12], [376, 320, 26, 48, -16], [370, 400, 22, 40, 10]].map(([x, y, rx, ry, r]) => `<ellipse cx="${x}" cy="${y}" rx="${rx / 2.2}" ry="${ry / 1.5}" transform="rotate(${r} ${x} ${y})"/>`).join("")}</g>
    <g transform="translate(236 178)"><g transform="translate(14 0)">${beanMark().replace(/<svg[^>]*>/, '<svg width="36" height="50" viewBox="0 0 40 56">')}</g>
      <text x="32" y="86" text-anchor="middle" font-size="18" font-weight="600" letter-spacing="4" fill="#2b1f1a">TRACE</text>
      <text x="32" y="104" text-anchor="middle" font-size="8" letter-spacing="5" fill="#2b1f1a">LINQ</text></g>
    <rect x="190" y="328" width="136" height="92" rx="7" fill="#fbf7f0"/>
    <text x="202" y="352" font-size="11.5" font-weight="700" fill="#2b1f1a">MEDIUM ROAST</text><path d="M202 359h112" stroke="#d9cfc0"/>
    <text x="202" y="374" font-size="7.5" font-weight="500" fill="#2b1f1a">SMOOTH &amp; BALANCED</text><text x="202" y="386" font-size="6.5" fill="#7a6a5e">Milk Chocolate | Caramel | Nuts</text>
    <text x="202" y="406" font-size="6.5" fill="#7a6a5e">WHOLE BEAN</text><text x="286" y="406" font-size="7" font-weight="600" fill="#2b1f1a">250g</text>
    <!-- cup -->
    <path d="M424 300h120l-14 164h-92z" fill="url(#cup)"/><path d="M428 336h112l-2 22H430z" fill="#2b1f1a" opacity=".05"/>
    <rect x="416" y="276" width="136" height="30" rx="7" fill="#2b1f1a"/><rect x="426" y="262" width="116" height="18" rx="6" fill="#3a2a22"/><rect x="432" y="258" width="104" height="6" rx="3" fill="#1d1511"/>
    <g transform="translate(458 328)">${beanMark().replace(/<svg[^>]*>/, '<svg width="26" height="36" viewBox="0 0 40 56">')}
      <text x="26" y="62" text-anchor="middle" font-size="11" font-weight="600" letter-spacing="2" fill="#2b1f1a">TRACE</text><text x="26" y="75" text-anchor="middle" font-size="6" letter-spacing="3.5" fill="#2b1f1a">LINQ</text>
      <text x="26" y="100" text-anchor="middle" font-size="5.6" letter-spacing="1" fill="#6c5b50">KNOW EVERY STEP.</text><text x="26" y="108" text-anchor="middle" font-size="5.6" letter-spacing="1" fill="#6c5b50">TRACE EVERY BATCH.</text></g>
  </g>
  ${[[446, 492, 24], [470, 500, -30], [494, 490, 50], [520, 500, 10], [160, 500, 15], [190, 494, -40], [140, 488, 60]].map(([x, y, r], i) => `<g class="float ${i % 2 ? "b" : ""}" style="transform-origin:${x}px ${y}px"><ellipse cx="${x}" cy="${y}" rx="9" ry="6.2" fill="#3b2a21" transform="rotate(${r} ${x} ${y})"/><path d="M${x - 8} ${y}q8 -4 16 0" stroke="#8a6a52" stroke-width="1.2" fill="none" transform="rotate(${r} ${x} ${y})"/></g>`).join("")}
</svg>`;

const JOURNEY_WHO = {Harvested:"Producer", Processed:"Producer", InTransit:"Producer or warehouse", Received:"Warehouse", Sorting:"Inspector", Passed:"Inspector", Packed:"Warehouse", Stored:"Warehouse", Exported:"Warehouse or admin", Delivered:"Warehouse, admin or the client"};
const ROLE_PANELS = {
  Client:["Places an order and follows it.", ["Order a variety, a quantity and a date", "See every batch of the order on one progress line", "Confirm delivery when the coffee arrives", "Cancel an order while it is still open"]],
  Producer:["Brings the coffee into the system.", ["Register a batch against an open order", "Record processing: method, weight and moisture", "Send the batch in transit (moisture 9.0 to 12.5 %)", "Print the QR label for the bags"]],
  Inspector:["Decides if a batch is good enough.", ["Start sorting on arrival", "Grade a batch: pass or fail", "A failed batch needs a written reason", "See the full history of every batch"]],
  Warehouse:["Moves coffee through the building.", ["Receive batches from transit", "Pack, store (pick a shelf), export and deliver", "One queue shows what is waiting for you", "Search any batch by its ID"]],
  Admin:["Keeps the system safe and tidy.", ["Create accounts and change roles", "Switch an account off, with immediate effect", "Read the audit trail of every important action", "See all orders and batches"]]
};

function showLanding(focus) {
  history.replaceState(null, "", location.pathname + location.search);
  const feats = [["bean", "Follow every batch", "See each batch move from harvest to delivery, with the date and time of every step."],
    ["shield", "Quality you can trust", "An inspector grades each batch at the sorting stage. It either passes or fails, and everyone can see the result."],
    ["lock", "Safe, role-based access", "Everyone sees only what their job needs. Accounts are created by an administrator, and the server checks every request."],
    ["qr", "A QR code on every bag", "Anyone can scan a label and see where the coffee has been: stages and dates only, never staff names or notes."]];
  // index.html already drew this first screen as plain HTML (js/boot.js, tools/gen-shell.js), so there is nothing to fade in.
  const fromShell = $("#app").hasAttribute("data-shell");
  $("#app").innerHTML = `
  <a class="skip" href="#main">Skip to main content</a>
  <header class="lnav" id="lnav"><div class="wrap">${logo()}
    <a class="nl" href="#about" data-scroll>What it does</a><a class="nl" href="#how" data-scroll>How it works</a><a class="nl" href="#roles" data-scroll>Who uses it</a><a class="nl" href="#contact" data-scroll>Contact</a>
    ${themeBtn()}<button class="btn" data-login>Log in</button></div></header>
  <main id="main">
  <section class="hero"><div class="wrap">
    <div>
      <div class="eyebrow rule reveal-a">${esc(PRODUCT)}</div>
      <h1 class="reveal-a">Know Every Step.<br>Trace Every Batch.</h1>
      <p class="lead reveal-a">Follow every bag of coffee from the farm to the customer. Producers, inspectors, warehouses and clients all work from one clear, honest record.</p>
      <div class="points reveal-a">
        <div class="point"><span class="pi">${icon("bean")}</span><b>Every step logged</b>Ten stages, each with a date and time.</div>
        <div class="point"><span class="pi">${icon("leaf")}</span><b>Traceable to the farm</b>Origin and harvest date on every batch.</div>
        <div class="point"><span class="pi">${icon("cup")}</span><b>Checked before it ships</b>Moisture and quality rules built in.</div>
      </div>
      <div class="cta reveal-a"><button class="btn caps" data-login>Discover more <span class="arr">${icon("arrow")}</span></button><a class="btn ghost" href="#about" data-scroll>What it does</a></div>
      <form class="track-box reveal-a" id="trackform" style="margin-top:1.8rem" aria-label="Track a batch"><label class="sr" for="trackid">Batch ID</label>
        <input id="trackid" placeholder="Track a batch: BT-20261206-001" autocomplete="off" spellcheck="false"><button class="btn">${icon("search")} Track</button></form>
    </div>
    <div class="hero-art" id="heroArt">${heroScene()}</div>
  </div></section>

  <section class="sec" id="about"><div class="wrap"><div class="eyebrow rule">What it does</div><h2>One place to record, check and follow each batch</h2>
    <p class="lead">So nobody has to guess where the coffee is.</p>
    <div class="grid3">${feats.map((f, i) => `<div class="card feat reveal" style="--d:${i}"><div class="ico">${icon(f[0])}</div><h3>${f[1]}</h3><p>${f[2]}</p></div>`).join("")}</div></div></section>

  <section class="sec alt" id="how"><div class="wrap"><div class="eyebrow rule">How it works</div><h2>How a batch travels</h2>
    <p class="lead">Every batch goes through the same steps, in order. A batch that fails grading at the sorting stage stops there. Pick a step to see what happens.</p>
    <div class="journey"><div class="steps-btns reveal" role="tablist" aria-label="Stages">${STAGES.map((s, i) => `<button type="button" class="stepbtn" role="tab" data-stage="${s}" aria-selected="${i === 0}"><span class="n">${i + 1}</span>${esc(stageName(s))}</button>`).join("")}</div>
      <div class="card journey-card reveal" id="journey" aria-live="polite"></div></div></div></section>

  <section class="sec" id="roles"><div class="wrap"><div class="eyebrow rule">Who uses it</div><h2>Five roles, five clear jobs</h2>
    <div class="tabs reveal" role="tablist" aria-label="Roles">${Object.keys(ROLE_PANELS).map((r, i) => `<button type="button" class="tabbtn" role="tab" data-role="${r}" aria-selected="${i === 0}">${r}</button>`).join("")}</div>
    <div class="card reveal" id="rolepanel" aria-live="polite"></div></div></section>

  <section class="sec alt"><div class="wrap"><div class="stats reveal">
    <div><b data-count="10">10</b><span>stages from farm to delivery</span></div><div><b data-count="5">5</b><span>roles, each with only what it needs</span></div>
    <div><b>9.0–12.5%</b><span>moisture window checked by the server</span></div><div><b data-count="1">1</b><span>QR code per batch, public and private-safe</span></div></div></div></section>

  <section class="sec contact" id="contact"><div class="wrap"><div class="eyebrow">Contact us</div><h2>Questions about the platform or your account?</h2>
    <p class="lead">Get in touch, or ask your administrator to create your account.</p>
    <div class="grid3"><div class="ci">${icon("mail")}<div><strong>Email</strong><br><a href="mailto:${esc(CONTACT.email)}">${esc(CONTACT.email)}</a></div></div>
      <div class="ci">${icon("phone")}<div><strong>Phone</strong><br>${esc(CONTACT.phone)}</div></div><div class="ci">${icon("pin")}<div><strong>Location</strong><br>${esc(CONTACT.place)}</div></div></div>
    <p style="margin-top:1.8rem"><button class="btn" data-login>Ready? Sign in <span class="arr">${icon("arrow")}</span></button></p></div></section>
  </main>
  <footer class="lfoot"><div class="wrap">
    <div>${logo()}</div>
    <p style="text-align:center;margin:0">© ${new Date().getFullYear()} ${esc(BRAND)}. Your data is used only to run your orders. See the data protection notes in the project docs.</p></div></footer>`;
  if (fromShell) { $("#app").removeAttribute("data-shell"); document.querySelectorAll(".reveal-a").forEach(e => e.classList.remove("reveal-a")); }

  document.querySelectorAll("[data-login]").forEach(b => b.onclick = () => showLogin());
  $("#trackform").onsubmit = e => { e.preventDefault(); const v = $("#trackid").value.trim(); if (v) location.hash = "trace-" + v; else $("#trackid").focus(); };
  document.querySelectorAll("[data-scroll]").forEach(a => a.onclick = e => { e.preventDefault(); $(a.getAttribute("href")).scrollIntoView({behavior:reduceMotion() ? "auto" : "smooth"}); });
  // sticky bar gets a background once the page scrolls
  const bar = $("#lnav"), onScroll = () => bar.classList.toggle("stuck", scrollY > 12); onScroll(); addEventListener("scroll", onScroll, {passive:true});
  // stage explorer
  const journey = $("#journey"), showStage = (s, first) => {
    const i = STAGES.indexOf(s); document.querySelectorAll(".stepbtn").forEach(b => b.setAttribute("aria-selected", b.dataset.stage === s));
    // Restart the fade-in on a click. Not on the first draw: reading offsetWidth then forces the whole page to be laid out
    // during load (about 100 ms), and nothing needs restarting yet.
    journey.classList.remove("swap"); if (!first) void journey.offsetWidth; journey.classList.add("swap");
    journey.innerHTML = `<div class="big">${String(i + 1).padStart(2, "0")}</div><h3>${esc(stageName(s))}</h3><p>${esc(STAGE_TEXT[s])}</p><p><span class="badge plain"><span class="dot"></span>Done by: ${esc(JOURNEY_WHO[s])}</span></p>${pipeline(s)}`;
  };
  document.querySelectorAll(".stepbtn").forEach(b => b.onclick = () => showStage(b.dataset.stage)); showStage("Harvested", true);
  // role explorer
  const panel = $("#rolepanel"), showRole = r => {
    document.querySelectorAll(".tabbtn").forEach(b => b.setAttribute("aria-selected", b.dataset.role === r));
    panel.innerHTML = `<div class="role-panel"><div><h3>${r}</h3><p class="hint" style="font-size:1rem">${esc(ROLE_PANELS[r][0])}</p></div><ul>${ROLE_PANELS[r][1].map(t => `<li>${esc(t)}</li>`).join("")}</ul></div>`;
  };
  document.querySelectorAll(".tabbtn").forEach(b => b.onclick = () => showRole(b.dataset.role)); showRole("Client");
  // the picture follows the pointer a little
  const art = $("#heroArt"), tilt = $("#heroTilt");
  if (!reduceMotion()) art.addEventListener("pointermove", e => { const r = art.getBoundingClientRect(), x = (e.clientX - r.left) / r.width - .5, y = (e.clientY - r.top) / r.height - .5; tilt.style.transform = `translate(${x * 14}px,${y * 8}px) rotate(${x * 1.6}deg)`; });
  art.addEventListener("pointerleave", () => { tilt.style.transform = ""; });
  revealOnScroll(); countUp($("#app"));
  if (focus === "track") $("#trackid").focus(); else scrollTo(0, 0);
}
