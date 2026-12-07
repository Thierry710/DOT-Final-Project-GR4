/* ===== 0. CONFIG: the only place that knows where the API lives ===== */
// Local dev: run the API (`dotnet run --project TraceLinq.Api --launch-profile http`, Swagger is at /swagger, port 5295) and
// open this app from http://localhost:<port>. Use "localhost" for BOTH, not 127.0.0.1 for one of them: the refresh cookie is
// SameSite=Strict, so the app and the API must be on the same site. The API must also list this app's exact origin in
// Cors:AllowedOrigins (appsettings.Development.json has http://localhost:8080 and http://localhost:5500).
// Deployed: "" means the same address as the page; nginx sends /api/ on to the API (deploy/vps/nginx.conf). If the API ever
// lives on another host, put its https:// address here and add it to connect-src in deploy/security-headers.conf.
const API_BASE = typeof location !== "undefined" && ["localhost", "127.0.0.1"].includes(location.hostname) ? "http://localhost:5295" : "";
// The sample logins (README) exist in Development only, so the login screen offers them only when opened from localhost.
const SHOW_DEMO_LOGINS = typeof location !== "undefined" && ["localhost", "127.0.0.1"].includes(location.hostname);
