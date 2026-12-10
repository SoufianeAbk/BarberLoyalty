// The screen of one visit code: counts down, and shows the result as soon as a scan is accepted.
// The result comes live over SignalR; the screen also asks the server itself, in case a message
// was missed. All UI texts come from data attributes on #visit, so they can be translated.
(() => {
    "use strict";

    const root = document.getElementById("visit");
    const texts = root.dataset;
    const tokenId = Number(texts.tokenId);

    const views = {
        code: document.getElementById("visit-code"),
        result: document.getElementById("visit-result"),
        expired: document.getElementById("visit-expired"),
    };
    const countdown = document.getElementById("countdown");
    const liveStatus = document.getElementById("live-status");
    const newButton = document.getElementById("new-visit-button");

    // "code" while it can be scanned, then "result" or "expired".
    let state = texts.state;
    let deadline = performance.now() + Number(texts.secondsLeft) * 1000;

    const format = (template, ...values) =>
        template.replace(/\{(\d)\}/g, (match, index) => values[index] ?? match);

    function show(next) {
        state = next;
        for (const [name, view] of Object.entries(views)) {
            view.hidden = name !== next;
        }
        newButton.classList.toggle("btn-primary", next !== "code");
        newButton.classList.toggle("btn-outline-primary", next === "code");
    }

    function showResult(visit) {
        // Only the visit made with the code on this screen.
        if (visit.tokenId !== tokenId) return;

        // textContent, never innerHTML: a name can contain anything.
        document.getElementById("result-name").textContent = visit.customerName;
        const progress = document.getElementById("result-progress");
        progress.textContent = visit.isFreeVisit
            ? texts.msgFree
            : format(texts.msgPoints, visit.points, visit.pointsNeeded);
        progress.classList.toggle("is-free", visit.isFreeVisit);
        show("result");
    }

    async function refresh() {
        if (state === "result") return;

        let status;
        try {
            const response = await fetch(texts.statusUrl, { cache: "no-store" });
            if (!response.ok) return;
            status = await response.json();
        } catch (error) {
            console.error(error);
            return;
        }

        if (status.visit) {
            showResult(status.visit);
        } else if (state !== "result") {
            deadline = performance.now() + status.secondsLeft * 1000;
            show(status.secondsLeft > 0 ? "code" : "expired");
        }
    }

    function tick() {
        if (state !== "code") return;

        const seconds = Math.max(0, Math.ceil((deadline - performance.now()) / 1000));
        countdown.textContent = format(texts.msgTimeLeft, seconds);
        if (seconds === 0) {
            show("expired");
            // A scan may have been accepted at the last moment.
            refresh();
        }
    }

    // The server closes the connection of someone who no longer runs the shop. Then this page
    // has to go too: loading it again shows that they have no access.
    async function leaveWhenShutOut() {
        try {
            const response = await fetch(texts.statusUrl, { cache: "no-store" });
            // Without access the server sends the browser elsewhere, or says no.
            if (response.redirected || response.status === 401 || response.status === 403) {
                location.reload();
            }
        } catch (error) {
            // No network: that says nothing about access.
            console.error(error);
        }
    }

    function connectionLost() {
        liveStatus.textContent = texts.msgOffline;
        leaveWhenShutOut();
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl(texts.hubUrl)
        .withAutomaticReconnect()
        .build();

    connection.on("visitRecorded", showResult);
    connection.onreconnecting(connectionLost);
    connection.onclose(connectionLost);
    connection.onreconnected(() => {
        liveStatus.textContent = "";
        refresh();
    });

    connection
        .start()
        // A scan may have been accepted before the connection was ready.
        .then(refresh)
        .catch((error) => {
            console.error(error);
            liveStatus.textContent = texts.msgOffline;
        });

    setInterval(tick, 250);

    // Without a live connection, ask every few seconds while the code can be scanned.
    setInterval(() => {
        if (state === "code" && connection.state !== signalR.HubConnectionState.Connected) refresh();
    }, 3000);

    // A tablet that slept may have missed both the message and the time.
    document.addEventListener("visibilitychange", () => {
        if (!document.hidden) refresh();
    });
})();
