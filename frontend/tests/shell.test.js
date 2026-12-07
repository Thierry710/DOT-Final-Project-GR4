// The introduction page's first screen exists twice: as plain HTML in index.html (painted before any script runs) and in
// js/landing.js (which takes over). They must stay identical, or the page would jump when the script loads.
const test = require("node:test"), assert = require("node:assert"), fs = require("node:fs"), path = require("node:path");
const {render, inIndex, norm} = require("../tools/gen-shell.js");

test("the first screen in index.html matches what landing.js draws", () => {
  assert.strictEqual(norm(inIndex().current), norm(render()),
    "index.html is out of date with js/landing.js. Run: node tools/gen-shell.js --write");
});

test("the built-in first screen has no entrance animation, so the script's copy does not flash over it", () => {
  assert.ok(!/reveal-a/.test(inIndex().current));
});

test("boot.js hides the built-in first screen for a signed-in visitor and for a public trace link", () => {
  const src = fs.readFileSync(path.join(__dirname, "..", "js", "boot.js"), "utf8");
  const run = (hash, stored) => {
    const root = {className: ""};
    new Function("location", "localStorage", "document", src)({hash}, {getItem: () => stored}, {documentElement: root});
    return root.className.includes("no-shell");
  };
  assert.strictEqual(run("", null), false);
  assert.strictEqual(run("#about", null), false);
  assert.strictEqual(run("", "1"), true);
  assert.strictEqual(run("#trace-BT-1", null), true);
});
