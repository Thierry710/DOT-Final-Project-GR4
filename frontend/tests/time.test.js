// The API sends timestamps in UTC with a Z. The pages must show them in the viewer's own time zone,
// and must never shift plain dates. Kigali is UTC+2 all year. Run with: npm test
process.env.TZ = "Africa/Kigali";
const test = require("node:test"), assert = require("node:assert"), {load} = require("./helpers");

test("a UTC timestamp is shown in local time (UTC+2)", async () => {
  const l = load({});
  assert.strictEqual(await l.run("return timeOf('2026-12-07T09:16:00Z')"), "11:16");
  assert.strictEqual(await l.run("return timeOf('2026-12-07T09:16:00.1234567Z')"), "11:16");
  assert.strictEqual(await l.run("return dateOnly('2026-12-07T09:16:00Z')"), "2026-12-07");
});

test("a late-evening UTC time moves to the next local day", async () => {
  const l = load({});
  assert.strictEqual(await l.run("return dateOnly('2026-12-07T23:30:00Z')"), "2026-12-08");
  assert.strictEqual(await l.run("return timeOf('2026-12-07T23:30:00Z')"), "01:30");
});

test("plain dates are never shifted and have no time", async () => {
  const l = load({});
  assert.strictEqual(await l.run("return dateOnly('2026-12-07')"), "2026-12-07");
  assert.strictEqual(await l.run("return timeOf('2026-12-07')"), "");
  assert.strictEqual(await l.run("return dateOnly(null)"), "");
  assert.strictEqual(await l.run("return timeOf(undefined)"), "");
});

test("a timeline event carries local date and time", async () => {
  const l = load({});
  const ev = await l.run("return toEvents([{status:'Harvested', occurredAt:'2026-12-07T09:16:00Z'}])");
  assert.deepStrictEqual(JSON.parse(JSON.stringify(ev)), [{stage: "Harvested", at: "2026-12-07", time: "11:16"}]);
});
