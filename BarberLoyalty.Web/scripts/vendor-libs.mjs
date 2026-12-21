// Copies the browser libraries from node_modules into wwwroot, so that the app serves every
// file itself instead of loading anything from a CDN: the QR scanner, the SignalR client and the
// letters of the titles.
// The copies are committed to Git, so `dotnet build` does not need Node.
//
// After changing a version in package.json: npm install && npm run vendor

import { copyFileSync, mkdirSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const projectRoot = join(dirname(fileURLToPath(import.meta.url)), "..");

const files = [
  ["node_modules/barcode-detector/dist/iife/ponyfill.js", "wwwroot/lib/barcode-detector/ponyfill.js"],
  ["node_modules/barcode-detector/LICENSE", "wwwroot/lib/barcode-detector/LICENSE"],
  ["node_modules/zxing-wasm/dist/reader/zxing_reader.wasm", "wwwroot/lib/zxing-wasm/zxing_reader.wasm"],
  ["node_modules/zxing-wasm/LICENSE", "wwwroot/lib/zxing-wasm/LICENSE"],
  ["node_modules/@microsoft/signalr/dist/browser/signalr.min.js", "wwwroot/lib/signalr/signalr.min.js"],
  ["node_modules/@microsoft/signalr/LICENSE.txt", "wwwroot/lib/signalr/LICENSE.txt"],
  // Only the bold weight. The second file has the letters of names such as Çağrı and Łukasz.
  [
    "node_modules/@fontsource/barlow-condensed/files/barlow-condensed-latin-700-normal.woff2",
    "wwwroot/lib/barlow-condensed/barlow-condensed-latin-700-normal.woff2",
  ],
  [
    "node_modules/@fontsource/barlow-condensed/files/barlow-condensed-latin-ext-700-normal.woff2",
    "wwwroot/lib/barlow-condensed/barlow-condensed-latin-ext-700-normal.woff2",
  ],
  ["node_modules/@fontsource/barlow-condensed/LICENSE", "wwwroot/lib/barlow-condensed/LICENSE"],
];

for (const [from, to] of files) {
  const target = join(projectRoot, to);
  mkdirSync(dirname(target), { recursive: true });
  copyFileSync(join(projectRoot, from), target);
  console.log(`${from} -> ${to}`);
}
