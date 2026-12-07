/* ===== 3. API LAYER: the only file that talks to the network. Pages only call `api.*`. =====
   Written from the TraceLinq OpenAPI spec (docs/openapi.json). The server checks the token and the role on every request. */

const EP = {
  login:"/api/auth/login", loginTwoFactor:"/api/auth/login/2fa", refresh:"/api/auth/refresh", logout:"/api/auth/logout",
  changePassword:"/api/auth/change-password",
  setupTwoFactor:"/api/auth/2fa/setup", enableTwoFactor:"/api/auth/2fa/enable", disableTwoFactor:"/api/auth/2fa/disable",
  orders:"/api/orders?pageSize=100", orderBase:"/api/orders",
  batches:"/api/batches?pageSize=100", batchBase:"/api/batches",
  locations:"/api/locations",
  users:"/api/users?pageSize=100", userBase:"/api/users",
  audit:"/api/audit-logs",
  order: id => `/api/orders/${encodeURIComponent(id)}`,
  cancelOrder: id => `/api/orders/${encodeURIComponent(id)}/cancel`,
  confirmDelivery: (id, batchId) => `/api/orders/${encodeURIComponent(id)}/batches/${encodeURIComponent(batchId)}/delivery`,
  batch: id => `/api/batches/${encodeURIComponent(id)}`,
  step: (id, action) => `/api/batches/${encodeURIComponent(id)}/${action}`,
  trace: id => `/api/trace/${encodeURIComponent(id)}`,
  userActive: (id, on) => `/api/users/${encodeURIComponent(id)}/${on ? "activate" : "deactivate"}`,
  userRole: id => `/api/users/${encodeURIComponent(id)}/role`,
  userResetPassword: id => `/api/users/${encodeURIComponent(id)}/reset-password`,
  userUnlock: id => `/api/users/${encodeURIComponent(id)}/unlock`
};

class ApiError extends Error { constructor(message, status) { super(message); this.status = status; } }

// Pulls a readable message out of the server's error body (ProblemDetails, validation errors...).
function errorText(body) {
  if (!body) return null;
  if (typeof body === "string") return body.slice(0, 300);
  if (body.errors && typeof body.errors === "object") { const m = Object.values(body.errors).flat().join(" "); if (m) return m; }
  return pick(body, "detail", "message", "error", "title") || null;
}
const FALLBACK = {400:"The server did not accept this. Check what you typed and try again.", 401:"Wrong username or password, the account is inactive, or your session ended.",
  403:"You don’t have permission to do this.", 404:"That was not found.", 409:"That conflicts with the current state. Reload and try again.",
  429:"Too many tries. Wait a little (a locked account stays locked for 15 minutes), then try again."};

// auth: "required" sends the access token (refreshing it first if nearly expired), "optional" only if we have one, "none" never.
async function http(method, path, body, {auth = "required", retry = true} = {}) {
  const headers = {Accept:"application/json"};
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (auth === "required") headers.Authorization = "Bearer " + await getToken();
  else if (auth === "optional" && session) headers.Authorization = "Bearer " + session.token;
  let res;
  try { res = await fetch(API_BASE + path, {method, headers, credentials:"include", body:body === undefined ? undefined : JSON.stringify(body)}); }
  catch (e) { throw new ApiError("Can’t reach the server. Check that the API is running, that API_BASE in js/config.js is right, and that this page’s address is allowed by the API (CORS).", 0); }
  if (res.status === 401 && auth === "required" && retry) {   // token rejected: refresh once and try again
    try { await refreshSession(); } catch (e) { endSession(); throw new ApiError("Your session ended. Please log in again.", 401); }
    return http(method, path, body, {auth, retry:false});
  }
  const text = await res.text();
  let data = null; try { data = text ? JSON.parse(text) : null; } catch (e) { data = text; }
  if (!res.ok) throw new ApiError(errorText(data) || FALLBACK[res.status] || (res.status >= 500 ? "Something went wrong on the server. Try again later." : "Request failed."), res.status);
  return data;
}

/* ---- Server JSON -> the shapes the pages use ---- */
const asList = r => Array.isArray(r) ? r : (r && r.items) || [];
// Timestamps (createdAt, occurredAt, storedAt ...) arrive in UTC with a Z, e.g. "2026-12-06T17:19:25.3Z". They are shown in the
// viewer’s own time zone. Plain dates ("2026-12-06", harvestDate, requestedDate) have no time and are never shifted.
const isStamp = v => /T\d\d:\d\d.*(Z|[+-]\d\d:\d\d)$/.test(v);
const pad2 = n => String(n).padStart(2, "0");
const dateOnly = v => {
  const s = String(v || "");
  if (isStamp(s)) { const d = new Date(s); if (!isNaN(d)) return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}`; }
  return s.slice(0, 10);
};
// "2026-12-06T17:19:25.3Z" -> "19:19" in a UTC+2 browser. Empty for a plain date.
const timeOf = v => {
  const s = String(v || "");
  if (!isStamp(s)) return "";
  const d = new Date(s);
  return isNaN(d) ? "" : `${pad2(d.getHours())}:${pad2(d.getMinutes())}`;
};
const toEvents = list => (list || []).map(h => ({stage:h.status, at:dateOnly(h.occurredAt), time:timeOf(h.occurredAt)}));
const toOrder = o => ({id:String(o.orderId), variety:o.variety, quantity:o.quantity, unit:o.unit || "kg", requestedDate:dateOnly(o.requestedDate),
  status:o.status, batchCount:o.batchCount ?? (o.batches ? o.batches.length : 0), client:o.clientName || "", clientId:o.clientId,
  createdAt:dateOnly(o.createdAt), batches:(o.batches || []).map(toBatch)});
const toBatch = b => ({id:b.batchId, code:b.batchId, orderId:b.orderId === undefined ? "" : String(b.orderId), stage:b.status, weight:b.quantity, unit:b.unit || "kg",
  variety:b.variety || "", origin:b.originLocation || "", harvestDate:dateOnly(b.harvestDate), producer:b.producerName || "", createdAt:b.createdAt || "", history:toEvents(b.timeline)});
// Full batch for the staff detail page: processing, inspection, storage, and who did each step.
const toBatchDetail = b => ({...toBatch(b),
  processing:b.processing ? {method:b.processing.method, start:dateOnly(b.processing.startDate), end:dateOnly(b.processing.endDate), weight:b.processing.outputWeight, moisture:b.processing.moisturePercent, facility:b.processing.facility} : null,
  quality:b.qualityCheck ? {result:b.qualityCheck.result, grade:b.qualityCheck.grade || "", remarks:b.qualityCheck.remarks || "", inspector:b.qualityCheck.inspectorName || "", at:dateOnly(b.qualityCheck.checkedAt), time:timeOf(b.qualityCheck.checkedAt)} : null,
  storage:b.storage ? {location:b.storage.storageLocation, storedAt:dateOnly(b.storage.storedAt), dispatchedAt:dateOnly(b.storage.dispatchedAt), operator:b.storage.operatorName || ""} : null,
  events:(b.timeline || []).map(e => ({stage:e.status, at:dateOnly(e.occurredAt), time:timeOf(e.occurredAt), who:e.userName || "", notes:e.notes || ""}))});
// The public QR lookup. The server also sends the storage location; it is deliberately NOT carried into the page.
const toTrace = t => ({id:t.batchId, variety:t.variety, weight:t.quantity, unit:t.unit || "kg", origin:t.originLocation || "", harvestDate:dateOnly(t.harvestDate),
  stage:t.status, quality:t.qualityResult || "", checkedAt:dateOnly(t.checkedAt), history:toEvents(t.timeline)});
const toUser = u => ({id:u.userId, username:u.username, name:u.fullName || "", role:String(u.role || "").toLowerCase(), active:u.isActive !== false, locked:!!u.isLocked, createdAt:dateOnly(u.createdAt)});

// orders/batches/users are pulled in full (via listAll below) on every page that shows them, which
// otherwise means re-fetching the whole role-visible list on every navigation back to a list page.
// A short-lived cache turns "visit overview, then orders, then back to overview" into one fetch
// instead of three. Any call that changes that resource clears its entry so the next read is fresh.
const CACHE_TTL_MS = 15000;
const cache = {};
async function cached(key, fetcher) {
  const hit = cache[key];
  if (hit && Date.now() - hit.at < CACHE_TTL_MS) return hit.data;
  const data = await fetcher();
  cache[key] = {data, at: Date.now()};
  return data;
}
const invalidate = (...keys) => keys.forEach(k => delete cache[k]);
// Signing in as someone else in the same tab must never show the previous account's cached lists.
function clearCache() { for (const k in cache) delete cache[k]; }

// The API pages its lists (at most 100 per page). Read every page so nothing is silently cut off.
async function listAll(path) {
  const first = await http("GET", path);
  if (Array.isArray(first)) return first;
  let items = asList(first); const total = (first && first.totalCount) || 0, sep = path.includes("?") ? "&" : "?";
  for (let page = 2; total > items.length && page <= 30; page++) {
    const got = asList(await http("GET", `${path}${sep}page=${page}`));
    if (!got.length) break;
    items = items.concat(got);
  }
  return items;
}

const api = {
  /* --- sign in, with an optional second factor --- */
  async login(username, password) {
    const r = await http("POST", EP.login, {username:username.trim(), password}, {auth:"none"});
    if (r.requiresTwoFactor) return {requiresTwoFactor:true, mfaToken:r.mfaToken};
    clearCache(); setSession(r, {username:username.trim()}); return {requiresTwoFactor:false, user:session.user};
  },
  async loginTwoFactor(mfaToken, code) {
    const r = await http("POST", EP.loginTwoFactor, {mfaToken, code}, {auth:"none"});
    clearCache(); setSession(r); return session.user;
  },
  async logout() { try { await http("POST", EP.logout, undefined, {auth:"optional"}); } finally { endSession(); } },
  async changePassword(currentPassword, newPassword) {
    if (!newPassword || newPassword.length < 8 || !/[A-Za-z]/.test(newPassword) || !/\d/.test(newPassword)) throw new ApiError("New password must be at least 8 characters and contain letters and numbers.", 400);
    const r = await http("POST", EP.changePassword, {currentPassword, newPassword});
    // The old access token still carries the old pwd_change claim even though the server
    // already cleared the flag - adopt the fresh one the server just issued instead of
    // keeping the stale one around until it expires.
    setSession(r);
  },
  setupTwoFactor: () => http("POST", EP.setupTwoFactor),
  async enableTwoFactor(code) {
    await http("POST", EP.enableTwoFactor, {code});
    if (session) session.user.twoFactorEnabled = true;
  },
  async disableTwoFactor(password) {
    await http("POST", EP.disableTwoFactor, {password});
    if (session) session.user.twoFactorEnabled = false;
  },

  /* --- orders: the client places them directly --- */
  async orders() { return cached("orders", async () => (await listAll(EP.orders)).map(toOrder)); },
  async order(id) { return toOrder(await http("GET", EP.order(id))); },
  async placeOrder({variety, quantity, unit, requestedDate}) {
    if (!VARIETIES.includes(variety)) throw new ApiError("Please choose a variety.", 400);
    if (!(quantity > 0)) throw new ApiError("Quantity must be more than 0.", 400);
    if (!UNITS.includes(unit)) throw new ApiError("Please choose a unit.", 400);
    if (!requestedDate) throw new ApiError("Please choose the date you need it by.", 400);
    const r = await http("POST", EP.orderBase, {variety, quantity, unit, requestedDate});
    invalidate("orders"); return r;
  },
  async cancelOrder(id) { const r = await http("POST", EP.cancelOrder(id)); invalidate("orders"); return r; },
  async confirmDelivery(orderId, batchId) { const r = await http("POST", EP.confirmDelivery(orderId, batchId)); invalidate("orders", "batches"); return r; },

  /* --- batches --- */
  async batches() { return cached("batches", async () => (await listAll(EP.batches)).map(toBatch)); },
  async batch(id) { return toBatchDetail(await http("GET", EP.batch(id))); },
  async registerBatch(order, {quantity, originLocation, harvestDate}) {   // variety and unit come from the order
    if (!(quantity > 0)) throw new ApiError("Weight must be more than 0.", 400);
    if (!String(originLocation || "").trim()) throw new ApiError("Please enter where it was grown.", 400);
    const r = await http("POST", EP.batchBase, {variety:order.variety, quantity, unit:order.unit, originLocation:originLocation.trim(), harvestDate, orderId:Number(order.id)});
    invalidate("orders", "batches"); return r;
  },
  // One call for every stage change. `step` is an entry of STEPS (rbac.js). Empty fields are left out.
  async advance(batchId, step, values) {
    const body = Object.fromEntries(Object.entries(values).filter(([, v]) => v !== "" && v !== undefined && !(typeof v === "number" && isNaN(v))));
    const r = await http("POST", EP.step(batchId, step.action), Object.keys(body).length ? body : undefined);
    invalidate("orders", "batches"); return r;
  },
  async locations() { return asList(await http("GET", EP.locations)).map(l => ({id:l.locationId, name:l.locationName || ""})); },
  // Public QR lookup: no sign-in, no staff names.
  async trace(id) {
    const clean = String(id || "").trim();
    if (!clean) throw new ApiError("Enter a batch ID, for example BT-20261206-001.", 400);
    try { return toTrace(await http("GET", EP.trace(clean), undefined, {auth:"none"})); }
    catch (e) { if (e.status === 404) throw new ApiError("No batch with that ID. Check the label and try again.", 404); throw e; }
  },

  /* --- admin --- */
  async users() { return cached("users", async () => (await listAll(EP.users)).map(toUser)); },
  async createUser({username, fullName, password, role}) {
    if (!/^[A-Za-z0-9._-]{3,50}$/.test(username || "")) throw new ApiError("Username must be 3 to 50 letters, numbers, dots, dashes or underscores, with no spaces.", 400);
    if (!String(fullName || "").trim()) throw new ApiError("Please enter the person’s full name.", 400);
    if (!password || password.length < 8 || !/[A-Za-z]/.test(password) || !/\d/.test(password)) throw new ApiError("Password must be at least 8 characters and contain letters and numbers.", 400);
    if (!ROLES.includes(role)) throw new ApiError("Please choose a role.", 400);
    const r = await http("POST", EP.userBase, {username, fullName, password, role:roleName(role)});
    invalidate("users"); return r;
  },
  async setUserActive(id, on) { const r = await http("POST", EP.userActive(id, on)); invalidate("users"); return r; },
  async resetPassword(id) { const r = await http("POST", EP.userResetPassword(id)); invalidate("users"); return r; },
  async unlockUser(id) { const r = await http("POST", EP.userUnlock(id)); invalidate("users"); return r; },
  async changeRole(id, role) {
    if (!ROLES.includes(role)) throw new ApiError("Please choose a role.", 400);
    const r = await http("PUT", EP.userRole(id), {role:roleName(role)});
    invalidate("users"); return r;
  },
  // One page of the audit trail (newest first). Admin only.
  async auditLogs({page = 1, pageSize = 20, userId, batchId} = {}) {
    const q = new URLSearchParams({page, pageSize});
    if (userId) q.set("userId", userId);
    if (batchId && batchId.trim()) q.set("batchId", batchId.trim());
    const r = await http("GET", `${EP.audit}?${q}`);
    return {items:asList(r).map(a => ({id:a.logId, userId:a.userId, user:a.userName || "", action:a.action, batchId:a.batchId || "", at:dateOnly(a.createdAt), time:timeOf(a.createdAt)})),
      page:(r && r.page) || page, pageSize:(r && r.pageSize) || pageSize, total:(r && r.totalCount) || 0};
  }
};
