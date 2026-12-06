/* ===== 3. API LAYER: the only file that talks to the network. Pages only call `api.*`. =====
   Written from the TraceLinq OpenAPI spec (docs/openapi.json). The server checks the token and the role on every request. */

const EP = {
  login:"/api/auth/login", refresh:"/api/auth/refresh", logout:"/api/auth/logout",
  orders:"/api/orders?pageSize=100", orderBase:"/api/orders",
  batches:"/api/batches?pageSize=100", batchBase:"/api/batches",
  locations:"/api/locations",
  users:"/api/users?pageSize=100", userBase:"/api/users",
  order: id => `/api/orders/${encodeURIComponent(id)}`,
  cancelOrder: id => `/api/orders/${encodeURIComponent(id)}/cancel`,
  confirmDelivery: (id, batchId) => `/api/orders/${encodeURIComponent(id)}/batches/${encodeURIComponent(batchId)}/delivery`,
  step: (id, action) => `/api/batches/${encodeURIComponent(id)}/${action}`,
  userActive: (id, on) => `/api/users/${encodeURIComponent(id)}/${on ? "activate" : "deactivate"}`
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
    try { await refreshSession(); } catch (e) { session = null; throw new ApiError("Your session ended. Please log in again.", 401); }
    return http(method, path, body, {auth, retry:false});
  }
  const text = await res.text();
  let data = null; try { data = text ? JSON.parse(text) : null; } catch (e) { data = text; }
  if (!res.ok) throw new ApiError(errorText(data) || FALLBACK[res.status] || (res.status >= 500 ? "Something went wrong on the server. Try again later." : "Request failed."), res.status);
  return data;
}

/* ---- Server JSON -> the shapes the pages use ---- */
const asList = r => Array.isArray(r) ? r : (r && r.items) || [];
const dateOnly = v => String(v || "").slice(0, 10);
const toEvents = list => (list || []).map(h => ({stage:h.status, at:dateOnly(h.occurredAt)}));
const toOrder = o => ({id:String(o.orderId), variety:o.variety, quantity:o.quantity, unit:o.unit || "kg", requestedDate:dateOnly(o.requestedDate),
  status:o.status, batchCount:o.batchCount ?? (o.batches ? o.batches.length : 0), client:o.clientName || "", batches:(o.batches || []).map(toBatch)});
const toBatch = b => ({id:b.batchId, code:b.batchId, orderId:b.orderId === undefined ? "" : String(b.orderId), stage:b.status, weight:b.quantity, unit:b.unit || "kg",
  variety:b.variety || "", origin:b.originLocation || "", history:toEvents(b.timeline)});

const api = {
  /* --- sign in (no 2FA endpoint exists in the API) --- */
  async login(username, password) {
    const r = await http("POST", EP.login, {username:username.trim(), password}, {auth:"none"});
    setSession(r, {username:username.trim()}); return session.user;
  },
  async logout() { try { await http("POST", EP.logout, undefined, {auth:"optional"}); } finally { session = null; } },

  /* --- orders: the client places them directly --- */
  async orders() { return asList(await http("GET", EP.orders)).map(toOrder); },
  async order(id) { return toOrder(await http("GET", EP.order(id))); },
  async placeOrder({variety, quantity, unit, requestedDate}) {
    if (!VARIETIES.includes(variety)) throw new ApiError("Please choose a variety.", 400);
    if (!(quantity > 0)) throw new ApiError("Quantity must be more than 0.", 400);
    if (!requestedDate) throw new ApiError("Please choose the date you need it by.", 400);
    return http("POST", EP.orderBase, {variety, quantity, unit, requestedDate});
  },
  cancelOrder: id => http("POST", EP.cancelOrder(id)),
  confirmDelivery: (orderId, batchId) => http("POST", EP.confirmDelivery(orderId, batchId)),

  /* --- batches --- */
  async batches() { return asList(await http("GET", EP.batches)).map(toBatch); },
  async registerBatch(order, {quantity, originLocation, harvestDate}) {   // variety and unit come from the order
    if (!(quantity > 0)) throw new ApiError("Weight must be more than 0.", 400);
    if (!String(originLocation || "").trim()) throw new ApiError("Please enter where it was grown.", 400);
    return http("POST", EP.batchBase, {variety:order.variety, quantity, unit:order.unit, originLocation:originLocation.trim(), harvestDate, orderId:Number(order.id)});
  },
  // One call for every stage change. `step` is an entry of STEPS (rbac.js). Empty fields are left out.
  async advance(batchId, step, values) {
    const body = Object.fromEntries(Object.entries(values).filter(([, v]) => v !== "" && v !== undefined && !(typeof v === "number" && isNaN(v))));
    return http("POST", EP.step(batchId, step.action), Object.keys(body).length ? body : undefined);
  },
  async locations() { return asList(await http("GET", EP.locations)).map(l => ({id:l.locationId, name:l.locationName || ""})); },

  /* --- admin --- */
  async users() { return asList(await http("GET", EP.users)).map(u => ({id:u.userId, username:u.username, name:u.fullName || "", role:String(u.role || "").toLowerCase(), active:u.isActive !== false})); },
  async createUser({username, fullName, password, role}) {
    if (!/^[A-Za-z0-9._-]{3,30}$/.test(username || "")) throw new ApiError("Username must be 3 to 30 letters, numbers, dots, dashes or underscores, with no spaces.", 400);
    if (!password || password.length < 8 || !/[A-Za-z]/.test(password) || !/\d/.test(password)) throw new ApiError("Password must be at least 8 characters and contain letters and numbers.", 400);
    if (!ROLES.includes(role)) throw new ApiError("Please choose a role.", 400);
    return http("POST", EP.userBase, {username, fullName, password, role:role[0].toUpperCase() + role.slice(1)});
  },
  setUserActive: (id, on) => http("POST", EP.userActive(id, on))
};
