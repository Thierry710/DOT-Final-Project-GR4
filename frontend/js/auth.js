/* ===== 2. AUTH: the server signs tokens (RS256, 15 minutes). The browser only holds the access token in memory. =====
   The refresh token is an httpOnly cookie the browser sends by itself; JavaScript never sees it.
   Decoding the token below is only to show the name and role. The SERVER verifies the signature on every request. */
let session = null;       // {user, token}
let refreshing = null;    // one shared refresh request for all screens
const pick = (o, ...keys) => { for (const k of keys) if (o && o[k] !== undefined && o[k] !== null) return o[k]; };
const pickToken = r => pick(r, "accessToken", "token", "access_token");

function decodeJwt(token) {
  try {
    const part = token.split(".")[1].replace(/-/g, "+").replace(/_/g, "/");
    return JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(part), c => c.charCodeAt(0))));
  } catch (e) { return null; }
}
const ROLE_CLAIMS = ["role", "roles", "http://schemas.microsoft.com/ws/2008/06/identity/claims/role"];
function userFromToken(token, hint = {}) {
  const c = decodeJwt(token) || {};
  let role = ROLE_CLAIMS.map(k => c[k]).find(Boolean) || hint.role;
  if (Array.isArray(role)) role = role[0];
  const username = pick(c, "unique_name", "preferred_username", "name") || hint.username;
  return {id:pick(c, "sub", "nameid") || hint.id, username, name:hint.name || hint.fullName || username || "User", role:String(role || "").toLowerCase(),
    mustChangePassword: hint.mustChangePassword !== undefined ? hint.mustChangePassword : c.pwd_change === "1", twoFactorEnabled: !!hint.twoFactorEnabled};
}
const tokenExp = token => ((decodeJwt(token) || {}).exp || 0) * 1000;

function setSession(r, hint = {}) {
  const token = pickToken(r);
  if (!token) throw new ApiError("The server did not return a sign-in token.", 0);
  session = {user:userFromToken(token, {...(r.user || {}), ...hint}), token};
}

// Asks the server for a new access token using the httpOnly refresh cookie.
function refreshSession() {
  if (!refreshing) refreshing = (async () => {
    const r = await http("POST", EP.refresh, undefined, {auth:"none"});
    setSession(r, session ? session.user : {});
  })().finally(() => refreshing = null);
  return refreshing;   // every screen waits for the same single refresh
}
async function getToken() {
  if (!session) throw new ApiError("Not signed in.", 401);
  if (tokenExp(session.token) - Date.now() > 30000) return session.token;
  try { await refreshSession(); } catch (e) { session = null; throw new ApiError("Your session ended. Please log in again.", 401); }
  return session.token;
}
// On page load: if the cookie is still good, we get a token without asking for the password again.
async function restoreSession() { await refreshSession(); }
