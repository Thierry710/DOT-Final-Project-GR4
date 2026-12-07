// Loads the browser scripts into a sandbox with a fake fetch, so the real api.js / auth.js can be tested without a server.
const vm = require("node:vm"), fs = require("node:fs");
const b64 = o => Buffer.from(JSON.stringify(o)).toString("base64url");
const jwt = (claims, mins = 15) => `${b64({alg:"RS256", typ:"JWT"})}.${b64({exp:Math.floor(Date.now() / 1000) + mins * 60, ...claims})}.sig`;
function load(routes, extras = {}) {
  const calls = [];
  const fetch = async (url, opts = {}) => {
    const path = url.replace(/^https?:\/\/[^/]+/, ""), key = `${opts.method || "GET"} ${path}`;
    calls.push({key, opts, body:opts.body ? JSON.parse(opts.body) : undefined});
    const r = routes[key]; const out = typeof r === "function" ? r(calls[calls.length - 1]) : r;
    if (!out) return {ok:false, status:404, text:async () => ""};
    return {ok:out.status < 400, status:out.status, text:async () => out.body === undefined ? "" : JSON.stringify(out.body)};
  };
  const ctx = vm.createContext({fetch, TextDecoder, TextEncoder, atob, btoa, setTimeout, clearTimeout, Date, Promise, Uint8Array, URLSearchParams, ...extras});
  for (const f of ["config", "data", "auth", "api", "rbac"]) vm.runInContext(fs.readFileSync(`${__dirname}/../js/${f}.js`, "utf8"), ctx);
  const run = code => vm.runInContext(`(async()=>{${code}})()`, ctx);
  return {run, calls, ctx};
}
module.exports = {load, jwt};
