// Runs before the page is drawn. index.html carries the introduction page's first screen as plain HTML so it shows at once.
// Someone who is signed in, or who opened a public tracking link, is about to see something else, so hide it for them.
(function () {
  var trace = location.hash.indexOf("#trace-") === 0, signedIn = false;
  try { signedIn = localStorage.getItem("tl_signed_in") === "1"; } catch (e) { signedIn = true; }   // same default as hasHint() in auth.js
  if (trace || signedIn) document.documentElement.className += " no-shell";
})();
