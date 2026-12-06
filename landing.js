/* ===== 5b. INTRODUCTION PAGE: shown before the login ===== */
function showLanding() {
  location.hash = "";
  const feat = [["◎","Follow every batch","See each batch of coffee move from harvest to delivery, with the date of every step."],
    ["✓","Quality you can trust","An inspector grades each batch at the sorting stage. It either passes or fails, and everyone can see the result."],
    ["🔒","Safe, role-based access","Everyone sees only what their job needs. Accounts are created by an administrator, and the server checks every request."]];
  const roles = [["Client","Places orders and follows where the coffee is."],["Producer","Registers batches for an order, records processing and sends them in transit."],
    ["Inspector","Starts sorting and grades batches: pass or fail."],["Warehouse","Receives, packs, stores, exports and delivers batches."],["Admin","Sees all orders and creates and manages accounts."]];
  $("#app").innerHTML = `
  <header class="lnav"><div class="wrap"><span class="brand">☕ ${BRAND}</span>
    <a class="nl" href="#about">What it does</a><a class="nl" href="#how">How it works</a><a class="nl" href="#contact">Contact</a>
    ${themeBtn()}<button class="btn" data-login>Log in</button></div></header>
  <main>
  <section class="hero"><div class="wrap">
    <div><h1>Know where every bag of coffee has been.</h1>
      <p>${BRAND} follows coffee from the farm to the customer. Producers, inspectors, warehouses and clients all work from one clear record.</p>
      <div class="cta"><button class="btn" data-login>Log in</button><a class="btn ghost" href="#about">Learn more</a></div></div>
    <div class="demo" aria-label="Example of a batch timeline"><strong>Example batch</strong>
      <ol class="tl"><li class="done" style="--i:0"><strong>Harvested</strong></li><li class="done" style="--i:1"><strong>Processed</strong></li>
      <li class="done" style="--i:2"><strong>In transit</strong></li><li class="done" style="--i:3"><strong>Received</strong></li>
      <li class="now" style="--i:4"><strong>Sorting</strong><br><span class="hint">Waiting for the inspector</span></li></ol></div>
  </div></section>
  <section class="sec" id="about"><div class="wrap"><h2>What it does</h2>
    <p class="lead">One place to record, check and follow each batch, so nobody has to guess where the coffee is.</p>
    <div class="grid3">${feat.map(f => `<div class="card feat"><div class="ico" aria-hidden="true">${f[0]}</div><h3>${f[1]}</h3><p>${f[2]}</p></div>`).join("")}</div></div></section>
  <section class="sec alt"><div class="wrap"><h2>Who uses it</h2>
    <div class="grid3">${roles.map(r => `<div class="card"><h3>${r[0]}</h3><p>${r[1]}</p></div>`).join("")}</div></div></section>
  <section class="sec" id="how"><div class="wrap"><h2>How a batch travels</h2>
    <p class="lead">Every batch goes through the same steps, in order. A batch that fails grading at the sorting stage stops there.</p>
    <ol class="path">${STAGES.map((s, i) => `<li><span>Step ${i + 1}</span>${stageName(s)}</li>`).join("")}</ol></div></section>
  <section class="sec contact" id="contact"><div class="wrap"><h2>Contact us</h2>
    <p class="lead">Questions about the platform or your account? Get in touch.</p>
    <div class="grid3"><div><strong>Email</strong><br><a href="mailto:${CONTACT.email}">${CONTACT.email}</a></div>
      <div><strong>Phone</strong><br>${CONTACT.phone}</div><div><strong>Location</strong><br>${CONTACT.place}</div></div>
    <p><button class="btn" data-login>Ready? Sign in</button></p></div></section>
  </main>
  <footer class="lfoot"><div class="wrap">© ${new Date().getFullYear()} ${BRAND}. Your data is used only to run your orders. See the data protection notes in the project docs.</div></footer>`;
  document.querySelectorAll("[data-login]").forEach(b => b.onclick = () => showLogin());
  window.scrollTo(0, 0);
}
