// Tests for the role menu, the batch statuses, and each step's API call (checked against the OpenAPI spec). Run with: npm test
process.env.TZ = "Africa/Kigali";   // timestamps arrive in UTC and are shown in local time; pin the zone so this runs the same everywhere
const test = require("node:test"), assert = require("node:assert"), vm = require("node:vm"), {load, jwt} = require("./helpers");
const ok = (body, status = 200) => ({status, body});
const l = load({}), ev = code => JSON.parse(vm.runInContext(`JSON.stringify(${code})`, l.ctx));
const asRole = (role, routes) => load({"POST /api/auth/login":ok({accessToken:jwt({sub:"1", role}), user:{userId:1, username:"u", fullName:"U", role}}), ...routes});

test("the statuses are the backend's list (Failed is separate and final)", () => {
  assert.deepStrictEqual(ev("[...STAGES, FAILED]").sort(), ["Harvested","Processed","InTransit","Received","Sorting","Passed","Failed","Packed","Stored","Exported","Delivered"].sort());
});
test("each role sees only its own menu links; the Requests page is gone", () => {
  assert.deepStrictEqual(ev("MENU.client.map(m=>m[0])"), ["overview", "orders", "place", "track", "security"]);
  assert.deepStrictEqual(ev("MENU.producer.map(m=>m[0])"), ["overview", "orders", "batches", "track", "security"]);
  assert.deepStrictEqual(ev("MENU.admin.map(m=>m[0])"), ["overview", "orders", "batches", "users", "audit", "track", "security"]);
  assert.strictEqual(ev("Object.values(MENU).flat().some(m=>m[0]==='requests')"), false);
});
test("forbidden pages are blocked", () => {
  assert.strictEqual(ev("allowed('client','place')"), true);
  assert.strictEqual(ev("allowed('producer','place')"), false);
  assert.strictEqual(ev("allowed('client','users')"), false);
  assert.strictEqual(ev("allowed('warehouse','queue')"), false);
  assert.strictEqual(ev("allowed('nobody','overview')"), false);
  assert.strictEqual(ev("allowed('client','order-5')"), true);
  assert.strictEqual(ev("allowed('producer','order-5')"), false);
  assert.strictEqual(ev("allowed('client','batch-BT-1')"), false);          // clients never see staff batch pages
  assert.strictEqual(ev("allowed('inspector','batch-BT-1')"), true);
  assert.strictEqual(ev("allowed('client','audit') || allowed('producer','audit') || allowed('warehouse','audit')"), false);
  assert.strictEqual(ev("allowed('admin','audit')"), true);
  assert.strictEqual(ev("allowed('client','trace-BT-1') && allowed('admin','trace-BT-1')"), true);   // public lookup
  assert.strictEqual(ev("allowed('client','queue') || allowed('client','stages') || allowed('client','batches')"), false);
});
test("who does what, as the spec says", () => {
  assert.strictEqual(ev("canMove('producer','Harvested') && canMove('producer','Processed')"), true);
  assert.strictEqual(ev("canMove('warehouse','InTransit')"), true);
  assert.strictEqual(ev("canMove('inspector','Received') && canMove('inspector','Sorting')"), true);   // inspector starts sorting AND grades
  assert.strictEqual(ev("canMove('warehouse','Received') || canMove('warehouse','Sorting')"), false);
  assert.strictEqual(ev("['Passed','Packed','Stored','Exported'].every(s => canMove('warehouse', s))"), true);
  assert.strictEqual(ev("['Harvested','Processed','InTransit','Passed','Packed','Stored','Exported'].some(s => canMove('inspector', s))"), false);
  assert.strictEqual(ev("STAGES.concat(['Failed']).some(s => canMove('client', s))"), false);
  assert.strictEqual(ev("canMove('warehouse','Delivered') || canMove('warehouse','Failed')"), false);
});
test("the API's two-role endpoints are offered to both roles (transit, export, deliver)", () => {
  assert.strictEqual(ev("canMove('producer','Processed') && canMove('warehouse','Processed')"), true);
  assert.strictEqual(ev("canMove('admin','Stored') && canMove('admin','Exported')"), true);
  assert.strictEqual(ev("canMove('admin','Harvested') || canMove('admin','Received') || canMove('admin','Sorting') || canMove('admin','Packed')"), false);
  assert.strictEqual(ev("canMove('inspector','Processed') || canMove('inspector','Stored') || canMove('inspector','Exported')"), false);
});
test("every non-final status has exactly one step", () => {
  assert.deepStrictEqual(ev("Object.keys(STEPS)"), ev("STAGES.slice(0, -1)"));
});
test("the form fields match the API's request bodies", () => {
  assert.deepStrictEqual(ev("STEPS.Harvested.fields.map(f=>f.name)"), ["method","startDate","endDate","outputWeight","moisturePercent","facility"]);
  assert.deepStrictEqual(ev("STEPS.Harvested.fields[0].options.map(o=>o[0])"), ["Wet", "Dry"]);
  assert.deepStrictEqual(ev("STEPS.Sorting.fields.map(f=>f.name)"), ["result","grade","remarks"]);
  assert.deepStrictEqual(ev("STEPS.Sorting.fields[0].options.map(o=>o[0])"), ["Passed", "Failed"]);
  assert.deepStrictEqual(ev("STEPS.Packed.fields.map(f=>f.name)"), ["locationName"]);
  assert.deepStrictEqual(ev("VARIETIES"), ["Bourbon","Caturra","Catuai","Typica","Arabica","Robusta","Other"]);
});
test("processing posts to /processing and leaves the empty end date out", async () => {
  const {run, calls} = asRole("producer", {"POST /api/batches/BT-1/processing":ok({}, 200)});
  await run(`await api.login("p", "x"); await api.advance("BT-1", STEPS.Harvested, {method:"Wet", startDate:"2026-12-01", endDate:"", outputWeight:80, moisturePercent:11})`);
  assert.strictEqual(calls[1].key, "POST /api/batches/BT-1/processing");
  assert.deepStrictEqual(calls[1].body, {method:"Wet", startDate:"2026-12-01", outputWeight:80, moisturePercent:11});
});
test("grading sends result Passed or Failed", async () => {
  const {run, calls} = asRole("inspector", {"POST /api/batches/BT-1/inspection":ok({})});
  await run(`await api.login("i", "x"); await api.advance("BT-1", STEPS.Sorting, {result:"Failed", grade:"", remarks:"Mould"})`);
  assert.deepStrictEqual(calls[1].body, {result:"Failed", remarks:"Mould"});
});
test("start sorting is a body-less POST to /sorting", async () => {
  const {run, calls} = asRole("inspector", {"POST /api/batches/BT-1/sorting":ok({})});
  await run(`await api.login("i", "x"); await api.advance("BT-1", STEPS.Received, {})`);
  assert.strictEqual(calls[1].key, "POST /api/batches/BT-1/sorting");
  assert.strictEqual(calls[1].body, undefined);
});
test("storing sends the location name", async () => {
  const {run, calls} = asRole("warehouse", {"POST /api/batches/BT-2/store":ok({})});
  await run(`await api.login("w", "x"); await api.advance("BT-2", STEPS.Packed, {locationName:"Cold Room A"})`);
  assert.deepStrictEqual(calls[1].body, {locationName:"Cold Room A"});
});
test("the moisture message from the server reaches the user as is", async () => {
  const msg = "Moisture 13.1% is outside 9.0%–12.5%. Re-dry the batch before transit.";
  const {run} = asRole("producer", {"POST /api/batches/BT-9/transit":ok({detail:msg}, 409)});
  assert.strictEqual(await run(`await api.login("p", "x"); try { await api.advance("BT-9", STEPS.Processed, {}) } catch (e) { return e.message }`), msg);
});
test("placing an order sends variety, quantity, unit and date; bad input never leaves the browser", async () => {
  const {run, calls} = asRole("client", {"POST /api/orders":ok({orderId:1}, 201)});
  await run(`await api.login("c", "x")`);
  assert.strictEqual(await run(`try { await api.placeOrder({variety:"Bourbon", quantity:0, unit:"kg", requestedDate:"2027-01-01"}) } catch (e) { return e.message }`), "Quantity must be more than 0.");
  assert.match(await run(`try { await api.placeOrder({variety:"Mocha", quantity:5, unit:"kg", requestedDate:"2027-01-01"}) } catch (e) { return e.message }`), /variety/);
  await run(`await api.placeOrder({variety:"Bourbon", quantity:5, unit:"kg", requestedDate:"2027-01-01"})`);
  assert.deepStrictEqual(calls.at(-1).body, {variety:"Bourbon", quantity:5, unit:"kg", requestedDate:"2027-01-01"});
  assert.strictEqual(calls.length, 2);
});
test("registering a batch copies variety and unit from the order and sends orderId as a number", async () => {
  const {run, calls} = asRole("producer", {"POST /api/batches":ok({}, 201)});
  await run(`await api.login("p", "x"); await api.registerBatch({id:"12", variety:"Typica", unit:"kg"}, {quantity:100, originLocation:" Huye ", harvestDate:"2026-11-30"})`);
  assert.deepStrictEqual(calls[1].body, {variety:"Typica", quantity:100, unit:"kg", originLocation:"Huye", harvestDate:"2026-11-30", orderId:12});
});
test("order detail is turned into batches with timelines; list reads the paged {items}", async () => {
  const {run} = asRole("client", {
    "GET /api/orders/12":ok({orderId:12, variety:"Typica", quantity:100, unit:"kg", requestedDate:"2026-12-30T00:00:00", status:"Fulfilling", batches:[{batchId:"BT-1", variety:"Typica", quantity:100, unit:"kg", status:"Sorting", timeline:[{status:"Harvested", occurredAt:"2026-11-30T08:00:00Z"}]}]}),
    "GET /api/orders?pageSize=100":ok({items:[{orderId:12, variety:"Typica", quantity:100, unit:"kg", status:"Open", batchCount:0}], page:1, pageSize:100, totalCount:1})});
  await run(`await api.login("c", "x")`);
  const o = JSON.parse(await run(`return JSON.stringify(await api.order(12))`));
  assert.deepStrictEqual([o.id, o.requestedDate, o.batches[0].code, o.batches[0].history[0]], ["12", "2026-12-30", "BT-1", {stage:"Harvested", at:"2026-11-30", time:"10:00"}]);
  assert.strictEqual(await run(`return (await api.orders())[0].batchCount`), 0);
});
test("client can cancel an order and confirm delivery through the order endpoints", async () => {
  const {run, calls} = asRole("client", {"POST /api/orders/5/cancel":ok({}), "POST /api/orders/5/batches/BT-3/delivery":ok({})});
  await run(`await api.login("c", "x"); await api.cancelOrder("5"); await api.confirmDelivery("5", "BT-3")`);
  assert.deepStrictEqual(calls.slice(1).map(c => c.key), ["POST /api/orders/5/cancel", "POST /api/orders/5/batches/BT-3/delivery"]);
});
test("users: list, create (role capitalised, weak passwords refused locally), deactivate", async () => {
  const {run, calls} = asRole("admin", {"GET /api/users?pageSize=100":ok({items:[{userId:4, username:"client1", fullName:"Cleo", role:"Client", isActive:true}]}),
    "POST /api/users":ok({userId:9}, 201), "POST /api/users/4/deactivate":ok({})});
  await run(`await api.login("a", "x")`);
  assert.deepStrictEqual(JSON.parse(await run(`return JSON.stringify((await api.users())[0])`)), {id:4, username:"client1", name:"Cleo", role:"client", active:true, locked:false, createdAt:""});
  assert.match(await run(`try { await api.createUser({username:"new1", fullName:"N", password:"12345678", role:"client"}) } catch (e) { return e.message }`), /letters and numbers/);
  await run(`await api.createUser({username:"new1", fullName:"N", password:"Secret123", role:"client"}); await api.setUserActive(4, false)`);
  assert.strictEqual(calls.find(c => c.key === "POST /api/users").body.role, "Client");
  assert.ok(calls.some(c => c.key === "POST /api/users/4/deactivate"));
});
test("locations use locationName", async () => {
  const {run} = asRole("warehouse", {"GET /api/locations":ok([{locationId:1, locationName:"Cold Room A"}])});
  assert.strictEqual(await run(`await api.login("w", "x"); return (await api.locations())[0].name`), "Cold Room A");
});
