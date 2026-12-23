/* Online-first PWA foundation. No app, API, authentication, customer or signed-document
 * response goes into Cache Storage. A lost connection gets an inert, generic page only.
 * Offline jobs and their mutations need a separate, identity-scoped design (§15).
 */
const scope = new URL(self.registration.scope);
const appRoutes = /^(?:$|(?:statistics|clients|quotes|repairs|installations|fgas|account|settings)(?:\/[^./]+)*\/?$)/;

self.addEventListener('install', (event) => {
  event.waitUntil(self.skipWaiting());
});
self.addEventListener('activate', (event) => {
  event.waitUntil(self.clients.claim());
});

self.addEventListener('fetch', (event) => {
  const request = event.request;
  if (request.method !== 'GET' || request.mode !== 'navigate') return;
  const url = new URL(request.url);
  if (url.origin !== scope.origin || !url.pathname.startsWith(scope.pathname)) return;
  if (!appRoutes.test(url.pathname.slice(scope.pathname.length))) return;
  // No fallback on a server error (including authorization errors); only on network loss.
  event.respondWith(fetch(request).catch(() => new Response(
    '<!doctype html><html lang="en"><meta charset="utf-8">' +
    '<meta name="viewport" content="width=device-width, initial-scale=1">' +
    '<title>HVAC ERP — Offline</title>' +
    '<style>body{font:1rem/1.5 system-ui,sans-serif;max-width:34rem;margin:10vh auto;padding:24px;color:#213247}a{color:#2b6cb0}</style>' +
    '<main><h1>You are offline</h1><p>Connect to the internet to use HVAC ERP. No customer data is available offline.</p>' +
    '<h2 lang="it">Sei offline</h2><p lang="it">Connettiti a Internet per usare HVAC ERP. I dati dei clienti non sono disponibili offline.</p>' +
    '<p><a href="">Retry / Riprova</a></p></main></html>',
    { status: 503, headers: { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' } },
  )));
});
