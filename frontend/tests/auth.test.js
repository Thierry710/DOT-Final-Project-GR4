// Tests for login, refresh, 2FA and error handling against a fake fetch. Run with: npm test
const test = require("node:test"), assert = require("node:assert"), {load, jwt} = require("./helpers");
const ok = (body, status = 200) => ({status, body});

test("login stores the token in memory and reads the role from it", async () => {
  const t = jwt({sub:"7", role:"Producer"});
  const {run, calls} = load({"POST /api/auth/login":ok({accessToken:t, user:{userId:7, username:"producer1", fullName:"Pat Producer", role:"Producer"}})});
  const r = JSON.parse(await run(`return JSON.stringify(await api.login(" producer1 ", "Pass@123"))`));
  assert.strictEqual(r.requiresTwoFactor, false);                        // no second step for this account
  const u = r.user;
  assert.deepStrictEqual([u.role, u.username, u.name], ["producer", "producer1", "Pat Producer"]);
  assert.strictEqual(calls[0].body.username, "producer1");
  assert.strictEqual(calls[0].opts.credentials, "include");
  assert.strictEqual(calls[0].opts.headers.Authorization, undefined);   // no token on the login call
});
test("a wrong password shows the server's message; too many tries is explained", async () => {
  const {run} = load({"POST /api/auth/login":ok({title:"Invalid credentials"}, 401)});
  assert.strictEqual(await run(`try { await api.login("a","b") } catch (e) { return e.message }`), "Invalid credentials");
  const l = load({"POST /api/auth/login":ok(null, 429)});
  assert.match(await l.run(`try { await api.login("a","b") } catch (e) { return e.message }`), /15 minutes/);
});
test("on page load, refresh (with the cookie) gives a token", async () => {
  const {run, calls} = load({"POST /api/auth/refresh":ok({accessToken:jwt({sub:"3", role:"client"})})});
  await run(`await restoreSession()`);
  assert.strictEqual(await run(`return session.user.role`), "client");
  assert.strictEqual(calls[0].opts.credentials, "include");
  const bad = load({"POST /api/auth/refresh":ok(null, 401)});
  assert.ok(await bad.run(`try { await restoreSession(); return false } catch (e) { return true }`));
});
test("requests send the bearer token; a 401 triggers one refresh and one retry", async () => {
  let n = 0;
  const fresh = jwt({sub:"3", role:"client"});
  const {run, calls} = load({
    "POST /api/auth/login":ok({accessToken:jwt({sub:"3", role:"client"}), user:{role:"Client"}}),
    "GET /api/orders?pageSize=100":() => ++n === 1 ? ok(null, 401) : ok({items:[{orderId:5, variety:"Bourbon", quantity:10, unit:"kg"}]}),
    "POST /api/auth/refresh":ok({accessToken:fresh})});
  await run(`await api.login("client1", "Pass@123")`);
  const orders = JSON.parse(await run(`return JSON.stringify(await api.orders())`));
  assert.strictEqual(orders[0].id, "5");
  assert.deepStrictEqual(calls.map(c => c.key), ["POST /api/auth/login", "GET /api/orders?pageSize=100", "POST /api/auth/refresh", "GET /api/orders?pageSize=100"]);
  assert.strictEqual(calls[3].opts.headers.Authorization, "Bearer " + fresh);
});
test("a token that is nearly expired is refreshed first, once, even for parallel calls", async () => {
  const {run, calls} = load({
    "POST /api/auth/login":ok({accessToken:jwt({sub:"3", role:"client"}, 0.2)}),   // 12 seconds left
    "POST /api/auth/refresh":ok({accessToken:jwt({sub:"3", role:"client"})}),
    "GET /api/orders?pageSize=100":ok([]), "GET /api/batches?pageSize=100":ok([])});
  await run(`await api.login("client1", "Pass@123"); await Promise.all([api.orders(), api.batches()])`);
  assert.strictEqual(calls.filter(c => c.key === "POST /api/auth/refresh").length, 1);
});
test("logout calls the server and clears the token", async () => {
  const {run, calls} = load({"POST /api/auth/login":ok({accessToken:jwt({sub:"3", role:"client"}), user:{role:"Client"}}), "POST /api/auth/logout":ok(null, 204)});
  await run(`await api.login("client1", "Pass@123"); await api.logout()`);
  assert.strictEqual(await run(`return session`), null);
  assert.strictEqual(calls[1].key, "POST /api/auth/logout");
  assert.strictEqual(calls[1].opts.credentials, "include");
});
test("server being down gives a plain message", async () => {
  const {ctx, run} = load({});
  ctx.fetch = async () => { throw new TypeError("Failed to fetch"); };
  assert.match(await run(`try { await api.login("a","b") } catch (e) { return e.message }`), /Can’t reach the server/);
});
