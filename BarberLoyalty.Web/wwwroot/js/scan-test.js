// Phase 1 scan test: opens the rear camera and shows the text of the first QR code it sees.
// All UI texts come from data attributes on #scanner, so they can be translated.
(() => {
    "use strict";

    const root = document.getElementById("scanner");
    const texts = root.dataset;
    const scanButton = document.getElementById("scan-button");
    const stopButton = document.getElementById("stop-button");
    const statusText = document.getElementById("scan-status");
    const camera = document.getElementById("camera");
    const video = document.getElementById("video");
    const result = document.getElementById("result");
    const resultText = document.getElementById("result-text");

    if (!window.BarcodeDetectionAPI) {
        scanButton.disabled = true;
        statusText.textContent = texts.msgScannerError;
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

    let stream = null;
    // Goes up on every start and stop, so that work from an earlier scan can see it is outdated.
    let attempt = 0;

    function stop() {
        attempt++;
        stream?.getTracks().forEach((track) => track.stop());
        stream = null;
        video.srcObject = null;
        camera.hidden = true;
        stopButton.hidden = true;
        scanButton.hidden = false;
    }

    function fail(message, error) {
        console.error(error);
        stop();
        statusText.textContent = message;
    }

    async function start() {
        stop();
        const current = attempt;
        result.hidden = true;
        resultText.textContent = "";

        // Browsers only offer the camera over HTTPS (or on localhost).
        if (!navigator.mediaDevices?.getUserMedia) {
            statusText.textContent = texts.msgUnsupported;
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
                    statusText.textContent = texts.msgDone;
                    // textContent, never innerHTML: a QR code can contain anything.
                    resultText.textContent = codes[0].rawValue;
                    result.hidden = false;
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

    function cancel() {
        stop();
        statusText.textContent = "";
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
