// Slow phones step down Ultra -> High -> Low, but a setting the player picks again is left alone.
import assert from "node:assert/strict";

// The game starts its sound as it loads, which needs these to exist.
globalThis.window = globalThis.document = { addEventListener() {} };
const { Game } = await import("../src/game/game.js");

const g = { quality: "ultra", paused: false, level: {}, time: 10, ui: { toast() {} }, setQuality(q) { this.quality = q; } };
const slow = (n) => { for (let i = 0; i < n; i++) Game.prototype.watchFrameRate.call(g, 0.05); };
slow(240); assert.equal(g.quality, "high");
slow(240); assert.equal(g.quality, "low");
g.quality = "ultra"; slow(1000); assert.equal(g.quality, "ultra");
console.log("framerate tests passed");
