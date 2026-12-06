/* ===== 0. CONFIG: the only place that knows where the API lives ===== */
// Local dev: run the API (Swagger is at /swagger) and open this app from http://localhost:<port>.
// Use "localhost" for BOTH, not 127.0.0.1 for one of them: the refresh cookie is SameSite=Strict,
// so the app and the API must be on the same site.
// Deployed: set this to the API's https:// address (same site as the front end) and put the same host in
// deploy/security-headers.conf (connect-src). TODO(Dev 2): confirm the real port / address.
const API_BASE = "http://localhost:5000";
