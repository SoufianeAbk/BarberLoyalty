// Light or dark. This runs in the head of every page, before anything is drawn, so that a dark
// page never flashes white first. The colours are in css/site.css.
(() => {
    "use strict";

    const page = document.documentElement;
    const device = window.matchMedia("(prefers-color-scheme: dark)");

    // What was chosen with the button, or nothing: then the website follows the device.
    const chosen = () => /(?:^|; )theme=(light|dark)(?:;|$)/.exec(document.cookie)?.[1];

    const show = () => {
        const theme = chosen() ?? (device.matches ? "dark" : "light");
        page.dataset.theme = theme;

        // The bar with the time, at the top of a phone.
        const bar = document.querySelector("meta[name=theme-color]");
        bar.content = bar.dataset[theme];

        const button = document.querySelector("[data-theme-button]");
        if (button) {
            button.hidden = false;
            button.setAttribute("aria-pressed", String(theme === "dark"));
        }
    };

    show();
    device.addEventListener("change", show);
    document.addEventListener("DOMContentLoaded", show);
    // Going back can bring up a page as it was before the button was pressed on another one.
    window.addEventListener("pageshow", show);

    document.addEventListener("click", (event) => {
        if (!event.target.closest("[data-theme-button]")) return;

        const theme = page.dataset.theme === "dark" ? "light" : "dark";
        const secure = window.location.protocol === "https:" ? "; secure" : "";
        document.cookie = `theme=${theme}; path=/; max-age=31536000; samesite=lax${secure}`;
        show();
    });
})();
