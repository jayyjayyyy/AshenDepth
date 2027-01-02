// Animated loading splash: pins the wiring so it can never trap the
// player or silently lose its fallbacks. Static checks only (no DOM):
// the overlay markup/controller in index.html, dismissal from main.js,
// the build-time MP4 generation, and the offline precache entry.
import { readFileSync } from "node:fs";
import assert from "node:assert/strict";

const read = (p) => readFileSync(new URL(`../${p}`, import.meta.url), "utf8");
const index = read("index.html");
const main = read("src/main.js");
const css = read("src/style.css");
const gen = read("tools/generate-key-art.mjs");
const pkg = JSON.parse(read("package.json"));
const sw = read("public/sw.js");
const ignore = read(".gitignore");

// Committed MP4 (base64 text) decodes to a real ISO-BMFF file.
const mp4 = Buffer.from(
  read("assets/animated-splash.mp4.b64").replace(/\s+/g, ""),
  "base64",
);
assert.ok(mp4.length > 100_000, "animated splash MP4 should be >100KB");
assert.equal(mp4.toString("ascii", 4, 8), "ftyp", "MP4 ftyp box");

// Overlay: muted autoplay loop, inline, static poster/fallback art.
for (const needle of [
  'id="animated-splash"',
  'data-src="./animated-splash.mp4"',
  'poster="./icon-512.png"',
  'id="animated-splash-static"',
  "muted loop playsinline preload=\"none\"",
  "video.src = video.dataset.src",
  'id="animated-splash-skip"',
]) assert.ok(index.includes(needle), `index.html missing ${needle}`);

// Never traps the player: skip/tap/key dismiss, reduced-motion and
// video-error fall back to static art, 8s safety auto-dismiss.
for (const needle of [
  "__dismissAnimatedSplash",
  "prefers-reduced-motion: reduce",
  "static-only",
  "setTimeout(dismiss, 8000)",
]) assert.ok(index.includes(needle), `index.html missing ${needle}`);
assert.ok(css.includes("@media (prefers-reduced-motion: reduce)"));
assert.ok(css.includes("#animated-splash.done"));

// Game loads in parallel and dismisses the splash when models are ready.
assert.match(main, /loadModels\([\s\S]*?\)\.finally/);
assert.ok(main.includes("__dismissAnimatedSplash?.()"));

// Build generates public/animated-splash.mp4 from the base64 source
// (prebuild for dist/Capacitor, predev for local dev); binary gitignored.
assert.ok(gen.includes("animated-splash.mp4.b64"));
assert.ok(gen.includes("'public', 'animated-splash.mp4'"));
assert.ok(pkg.scripts.prebuild.includes("generate-key-art"));
assert.ok(pkg.scripts.predev.includes("generate-key-art"));
assert.ok(ignore.includes("public/animated-splash.mp4"));

// Web offline: splash precached so the installed PWA shows it offline.
assert.ok(sw.includes('"./animated-splash.mp4"'));

console.log("animated-splash.test.mjs: all assertions passed");
