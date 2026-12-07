// Tests for the public trace call, paging, audit filters, role change and the QR encoder. Run with: npm test
const test = require("node:test"), assert = require("node:assert"), vm = require("node:vm"), fs = require("node:fs"), {load, jwt} = require("./helpers");
const ok = (body, status = 200) => ({status, body});
const asAdmin = routes => load({"POST /api/auth/login":ok({accessToken:jwt({sub:"1", role:"Admin"}), user:{userId:1, username:"a", fullName:"A", role:"Admin"}}), ...routes});

test("the public trace call sends no token and turns a 404 into a readable error", async () => {
  const l = load({"GET /api/trace/BT-1":ok({batchId:"BT-1", variety:"Bourbon", status:"Stored", timeline:[{status:"Harvested", occurredAt:"2026-01-02T08:00:00"}], storageLocation:"Shed 4"}), "GET /api/trace/NOPE":{status:404, body:{detail:"Batch not found."}}});
  const t = await l.run("return api.trace('BT-1')");
  assert.strictEqual(t.id, "BT-1");
  assert.strictEqual("storageLocation" in t, false);                        // physical site never reaches the page
  assert.ok(!JSON.stringify(l.calls[0].opts.headers || {}).toLowerCase().includes("authorization"));
  await assert.rejects(l.run("return api.trace('NOPE')"), /no batch/i);
});
test("the audit log call passes paging and filters", async () => {
  const l = asAdmin({"GET /api/audit-logs?page=2&pageSize=25&batchId=BT-9":ok({items:[], total:0})});
  await l.run("await api.login('a','b'); return api.auditLogs({page:2, pageSize:25, batchId:'BT-9'})");
  assert.ok(l.calls.some(c => c.key === "GET /api/audit-logs?page=2&pageSize=25&batchId=BT-9"), l.calls.map(c => c.key).join(" | "));
});
test("changing a role uses PUT with the new role", async () => {
  const l = asAdmin({"PUT /api/users/7/role":ok({})});
  await l.run("await api.login('a','b'); return api.changeRole(7, 'warehouse')");
  const c = l.calls.find(x => x.key === "PUT /api/users/7/role");
  assert.ok(c); assert.deepStrictEqual(c.body, {role:"Warehouse"});
});

// ---- QR encoder (qr.js has no DOM use, so it loads in a plain sandbox)
const qr = (() => { const ctx = vm.createContext({TextEncoder}); vm.runInContext(fs.readFileSync(`${__dirname}/../js/qr.js`, "utf8") + ";this.QR=QR;", ctx); return ctx.QR; })();
test("QR matrix is square, odd-sized and has the three finder patterns", () => {
  const m = qr.matrix("http://localhost:5500/#trace-BT-20261206-012"), n = m.length;
  assert.ok(n >= 21 && n % 2 === 1); assert.ok(m.every(r => r.length === n));
  for (const [r, c] of [[0, 0], [0, n - 7], [n - 7, 0]]) {
    assert.ok(m[r][c] && m[r + 6][c + 6] && m[r + 3][c + 3]);                // corners and centre dark
    assert.ok(!m[r + 1][c + 1] && !m[r + 5][c + 5]);                        // inner ring light
  }
});
test("longer text gives a bigger code and absurdly long text is refused", () => {
  assert.ok(qr.matrix("x".repeat(120)).length > qr.matrix("x").length);
  assert.throws(() => qr.matrix("x".repeat(5000)));
});
test("QR svg is a labelled svg element", () => {
  const s = qr.svg("hello", {label:"Test code"});
  assert.ok(s.startsWith("<svg") && s.includes("Test code"));
});
