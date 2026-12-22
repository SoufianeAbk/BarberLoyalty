// Dark, or light for whoever chose that. The server already puts it on the page. This runs in the
// head, before anything is drawn, for a page that the browser kept from before the choice, and it
// makes the button work. The colours are in css/site.css.
(() => {
    "use strict";

    const page = document.documentElement;

    // What was chosen with the button, and dark until then, whatever the phone is set to. The same
    // rule as in Themes.cs.
    const current = () => /(?:^|; )theme=(light|dark)(?:;|$)/.exec(document.cookie)?.[1] ?? "dark";

    const show = () => {
        const theme = current();
        page.dataset.bsTheme = theme;

        // The bar with the time, at the top of a phone.
        const bar = document.querySelector("meta[name=theme-color]");
        bar.content = bar.dataset[theme];

        const button = document.querySelector("[data-theme-button]");
        button?.setAttribute("aria-pressed", String(theme === "dark"));
    };

    show();
    document.addEventListener("DOMContentLoaded", show);
    // Going back can bring up a page as it was before the button was pressed on another one.
    window.addEventListener("pageshow", show);

    document.addEventListener("submit", (event) => {
        const form = event.target;
        if (!form.matches("[data-theme-form]")) return;

        // Changed here and now, without loading the page again: that would stop the camera, or
        // lose what someone is typing.
        event.preventDefault();
        const theme = page.dataset.bsTheme === "dark" ? "light" : "dark";
        const secure = window.location.protocol === "https:" ? "; secure" : "";
        document.cookie = `theme=${theme}; path=/; max-age=31536000; samesite=lax${secure}`;
        show();
        document.dispatchEvent(new Event("theme-chosen"));

        // The server writes the same cookie, because an iPhone keeps one from a script for a week
        // only. "manual": the page it would send the browser to is already on screen.
        const answer = new FormData(form);
        answer.set("theme", theme);
        fetch(form.action, { method: "POST", body: answer, redirect: "manual", keepalive: true })
            .catch((error) => console.warn("The choice for light or dark could not be saved.", error));
    });
})();
