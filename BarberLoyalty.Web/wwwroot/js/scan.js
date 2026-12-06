// The scanner of a customer: opens the rear camera, reads the QR code of a visit and sends its
// text to the server, which decides what it is worth. A typed backup code goes the same way.
// All UI texts come from data attributes on #scanner, so they can be translated.
(() => {
    "use strict";

    const root = document.getElementById("scanner");
    const texts = root.dataset;
    const scanButton = document.getElementById("scan-button");
    const stopButton = document.getElementById("stop-button");
    const statusText = document.getElementById("scan-status");
    const signInLink = document.getElementById("sign-in-link");
    const camera = document.getElementById("camera");
    const video = document.getElementById("video");
    const result = document.getElementById("result");
    const resultTitle = document.getElementById("result-title");
    const resultProgress = document.getElementById("result-progress");
    const backupForm = document.getElementById("backup-form");
    const backupInput = document.getElementById("backup-code");
    const backupSubmit = document.getElementById("backup-submit");
    const antiforgery = backupForm.elements["__RequestVerificationToken"].value;

    const format = (template, ...values) =>
        template.replace(/\{(\d)\}/g, (match, index) => values[index] ?? match);

    let stream = null;
    // Goes up on every start and stop, so that work from an earlier scan can see it is outdated.
    let attempt = 0;
    // True while a code is with the server, so that one scan is never sent twice.
    let sending = false;

    function stop() {
        attempt++;
        stream?.getTracks().forEach((track) => track.stop());
        stream = null;
        video.srcObject = null;
        camera.hidden = true;
        stopButton.hidden = true;
        scanButton.hidden = false;
    }

    function cancel() {
        stop();
        statusText.textContent = "";
    }

    function fail(message, error) {
        console.error(error);
        stop();
        // The backup code is right below: it works without the camera.
        statusText.textContent = `${message} ${texts.msgUseBackup}`;
    }

    function setBusy(busy) {
        scanButton.disabled = busy;
        backupSubmit.disabled = busy;
    }

    function hideAnswer() {
        result.hidden = true;
        signInLink.hidden = true;
        statusText.textContent = "";
    }

    // Sends a code to the server and shows what it says.
    async function send(url, code) {
        if (sending) return;
        sending = true;
        setBusy(true);
        hideAnswer();
        statusText.textContent = texts.msgSending;

        try {
            const body = new FormData();
            body.append("code", code);
            body.append("__RequestVerificationToken", antiforgery);

            let response;
            try {
                response = await fetch(url, {
                    method: "POST",
                    body,
                    cache: "no-store",
                    credentials: "same-origin",
                });
            } catch (error) {
                console.error(error);
                statusText.textContent = texts.msgNetwork;
                return;
            }

            // The cookie is gone or the account no longer exists.
            if (response.status === 401) {
                statusText.textContent = texts.msgSignedOut;
                signInLink.hidden = false;
                return;
            }

            let answer;
            try {
                answer = await response.json();
            } catch (error) {
                console.error(error);
                statusText.textContent = texts.msgFailed;
                return;
            }

            showAnswer(answer);
        } finally {
            sending = false;
            setBusy(false);
        }
    }

    function showAnswer(answer) {
        const accepted = answer.status === "Accepted";

        statusText.textContent = "";
        // textContent, never innerHTML.
        resultTitle.textContent = answer.message;
        resultProgress.hidden = !accepted;
        resultProgress.textContent = answer.isFreeVisit
            ? texts.msgFree
            : format(texts.msgPoints, answer.points, answer.maxPoints);
        resultProgress.classList.toggle("is-free", answer.isFreeVisit);
        result.classList.toggle("is-ok", accepted);
        result.classList.toggle("is-refused", !accepted);
        result.hidden = false;

        // A visit counts once: after it there is nothing left to scan.
        scanButton.hidden = accepted;
        backupForm.hidden = accepted;
        if (accepted) backupInput.value = "";
    }

    backupForm.addEventListener("submit", (event) => {
        event.preventDefault();
        const code = backupInput.value.trim();
        if (code.length === 0) {
            backupInput.focus();
            return;
        }

        stop();
        send(texts.backupUrl, code);
    });

    if (!window.BarcodeDetectionAPI) {
        // The backup code still works.
        scanButton.disabled = true;
        statusText.textContent = `${texts.msgScannerError} ${texts.msgUseBackup}`;
        return;
    }

    const { BarcodeDetector, prepareZXingModule } = window.BarcodeDetectionAPI;

    // The library loads its WebAssembly file from a CDN by default. Point it to this app instead.
    // This must happen before the detector is created, because creating it already loads the file.
    prepareZXingModule({
        overrides: {
            locateFile: (path, prefix) => (path.endsWith(".wasm") ? texts.wasmUrl : prefix + path),
        },
    });

    const detector = new BarcodeDetector({ formats: ["qr_code"] });

    async function start() {
        stop();
        const current = attempt;
        hideAnswer();

        // Browsers only offer the camera over HTTPS (or on localhost).
        if (!navigator.mediaDevices?.getUserMedia) {
            statusText.textContent = `${texts.msgUnsupported} ${texts.msgUseBackup}`;
            return;
        }

        scanButton.hidden = true;
        stopButton.hidden = false;
        statusText.textContent = texts.msgStarting;

        try {
            const media = await navigator.mediaDevices.getUserMedia({
                audio: false,
                video: { facingMode: { ideal: "environment" } },
            });

            // Stopped while the permission question was still open.
            if (current !== attempt) {
                media.getTracks().forEach((track) => track.stop());
                return;
            }

            stream = media;
            media.getVideoTracks()[0].addEventListener("ended", () => {
                if (current === attempt) fail(texts.msgCameraError, "The camera track ended.");
            });
            video.srcObject = media;
            camera.hidden = false;
            await video.play();
        } catch (error) {
            if (current === attempt) fail(cameraMessage(error), error);
            return;
        }

        statusText.textContent = texts.msgSearching;
        await search(current);
    }

    async function search(current) {
        while (current === attempt) {
            // Wait until the video has a picture to look at.
            if (video.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA) {
                let codes;
                try {
                    codes = await detector.detect(video);
                } catch (error) {
                    if (current === attempt) fail(texts.msgScannerError, error);
                    return;
                }

                if (current !== attempt) return;

                if (codes.length > 0) {
                    stop();
                    await send(texts.redeemUrl, codes[0].rawValue);
                    return;
                }
            }

            await new Promise((resolve) => setTimeout(resolve, 150));
        }
    }

    function cameraMessage(error) {
        switch (error.name) {
            case "NotAllowedError":
            case "SecurityError":
                return texts.msgDenied;
            case "NotFoundError":
            case "OverconstrainedError":
                return texts.msgNotFound;
            case "NotReadableError":
            case "AbortError":
                return texts.msgInUse;
            default:
                return texts.msgCameraError;
        }
    }

    scanButton.addEventListener("click", start);
    stopButton.addEventListener("click", cancel);

    // Release the camera when the app goes to the background, so it does not come back frozen.
    // Only once the camera runs: the iPhone permission question must not cancel the start.
    document.addEventListener("visibilitychange", () => {
        if (document.hidden && stream) cancel();
    });
    window.addEventListener("pagehide", cancel);
})();
