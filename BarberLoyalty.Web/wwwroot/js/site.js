// Runs on every page: starts the service worker, and in the installed app hides the advice to
// install it (what is marked data-install-hint) and shows what is only for the installed app
// (what is marked data-installed-only).
(() => {
    "use strict";

    // Only on https and on localhost; elsewhere the browser has no service workers.
    if ("serviceWorker" in navigator) {
        const start = () => {
            // The worker keeps the offline page in the language of the app, dark or light as
            // chosen. Another language or choice gives the script another address, so the browser
            // installs the worker again and with it fetches that page anew.
            const language = encodeURIComponent(document.documentElement.lang);
            const theme = encodeURIComponent(document.documentElement.dataset.bsTheme);
            navigator.serviceWorker
                .register(`/sw.js?lang=${language}&theme=${theme}`, { updateViaCache: "none" })
                .catch((error) => console.error("The service worker could not start.", error));
        };
        window.addEventListener("load", start);
        // From the button in the header (see theme.js).
        document.addEventListener("theme-chosen", start);
    }

    // On a phone the days to choose from are one long row: the chosen one starts in the middle.
    const chosenDay = document.querySelector(".day-strip [aria-current]");
    if (chosenDay) {
        const strip = chosenDay.parentElement;
        strip.scrollLeft = chosenDay.offsetLeft - (strip.clientWidth - chosenDay.clientWidth) / 2;
    }

    // "Standalone" is the installed app; iPhone reports it with navigator.standalone.
    const installed = window.matchMedia("(display-mode: standalone)").matches || navigator.standalone === true;
    if (installed) {
        for (const hint of document.querySelectorAll("[data-install-hint]")) {
            hint.hidden = true;
        }

        for (const note of document.querySelectorAll("[data-installed-only]")) {
            note.hidden = false;
        }
    }
})();
