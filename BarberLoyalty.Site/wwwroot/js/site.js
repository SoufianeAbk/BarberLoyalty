// The loyalty card on the home page that visitors can fill themselves. It follows the rules of the
// app: every visit is one point, and the visit after a full card is free and starts a new card.
(() => {
    "use strict";

    const card = document.querySelector("[data-demo]");
    if (!card) return;

    const needed = Number(card.dataset.needed);
    const stamps = [...card.querySelectorAll(".stamps li")];
    const total = card.querySelector("[data-demo-total]");
    const text = card.querySelector("[data-demo-text]");
    const button = card.querySelector("[data-demo-button]");
    let points = Number(card.dataset.points);

    const show = (free) => {
        stamps.forEach((stamp, place) => stamp.classList.toggle("on", free ? place === needed : place < points));
        card.classList.toggle("full", points === needed);
        card.classList.toggle("reward", free);
        total.textContent = points;

        const left = needed - points;
        text.textContent = free ? card.dataset.reward
            : left === 0 ? card.dataset.full
            : left === 1 ? card.dataset.one
            : card.dataset.more.replace("{0}", left);
    };

    button.hidden = false;
    button.addEventListener("click", () => {
        const free = points === needed;
        points = free ? 0 : points + 1;
        show(free);
    });
})();
