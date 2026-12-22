// The service worker of the installed app. It does one thing: when a page cannot be opened
// because there is no connection, it shows the offline page instead of the browser's error.
//
// It stores exactly one file, the offline page, which holds nothing personal and is in the
// language of the app at the time, dark or light like the app (see js/site.js). It never stores
// anything else: sign-in pages, the card, the admin pages and every scan request always come from
// the server, so nothing personal or outdated can be shown from the phone's memory.
"use strict";

// The number goes up when the offline page changes, so that phones that have it fetch it anew.
const CACHE = "offline-v6";
const OFFLINE_URL = "/Home/Offline";

self.addEventListener("install", (event) => {
    event.waitUntil(
        caches
            .open(CACHE)
            // "reload": the copy that is stored is the one on the server now, not an older one.
            .then((cache) => cache.add(new Request(OFFLINE_URL, { cache: "reload" })))
            .then(() => self.skipWaiting()));
});

self.addEventListener("activate", (event) => {
    event.waitUntil(
        caches
            .keys()
            .then((names) => Promise.all(names.filter((name) => name !== CACHE).map((name) => caches.delete(name))))
            .then(() => self.clients.claim()));
});

self.addEventListener("fetch", (event) => {
    // Only opening a page. Scans, sign-in codes, forms and every file the pages load are not
    // touched: they go to the network, like in a browser without a service worker.
    if (event.request.mode !== "navigate" || event.request.method !== "GET") return;

    event.respondWith(fetch(event.request).catch(() => caches.match(OFFLINE_URL)));
});
