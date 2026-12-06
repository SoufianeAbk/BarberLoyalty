// Runs on every page: starts the service worker, and hides the advice to install the app
// once the app is installed.
(() => {
    "use strict";

    // Only on https and on localhost; elsewhere the browser has no service workers.
    if ("serviceWorker" in navigator) {
        window.addEventListener("load", () => {
            navigator.serviceWorker
                .register("/sw.js", { updateViaCache: "none" })
                .catch((error) => console.error("The service worker could not start.", error));
        });
    }

    // "Standalone" is the installed app; iPhone reports it with navigator.standalone.
    const installed = window.matchMedia("(display-mode: standalone)").matches || navigator.standalone === true;
    if (installed) {
        for (const hint of document.querySelectorAll("[data-install-hint]")) {
            hint.hidden = true;
        }
    }
})();
