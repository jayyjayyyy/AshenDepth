import assert from "node:assert/strict";
import * as THREE from "three";
import { GRAPHICS, renderPixelRatio, ResolutionGovernor, groupStoneBox, nearestXZ } from "../src/game/graphics.js";
import { setTextureSharpness } from "../src/game/textures.js";

// Changing quality before entering a floor must not require a canvas.
assert.doesNotThrow(() => setTextureSharpness(8));

for (const quality of Object.keys(GRAPHICS)) {
  for (const [w, h, dpr] of [[390, 844, 3], [1920, 1080, 2], [3840, 2160, 2]]) {
    const pr = renderPixelRatio(w, h, dpr, quality);
    assert.ok(pr <= dpr && pr <= GRAPHICS[quality].dpr);
    assert.ok(w * h * pr * pr <= GRAPHICS[quality].pixels + 0.01);
    assert.equal(renderPixelRatio(w, h, dpr, quality, 0.7), pr * 0.7);
  }
}
const governor = new ResolutionGovernor();
const changes = [];
for (let i = 0; i < 1000; i++) {
  const change = governor.sample(0.05);
  if (change) changes.push(change);
  if (change?.lowerQuality) break;
}
assert.deepEqual(changes, [{ scale: 0.85 }, { scale: 0.7 }, { lowerQuality: true }]);
assert.equal(governor.sample(2), null);
assert.equal(governor.scale, 0.7, "background gaps preserve the current scale");
const recovery = [];
for (let i = 0; i < 2500; i++) {
  const change = governor.sample(1 / 60);
  if (change) recovery.push(change);
}
assert.deepEqual(recovery, [{ scale: 0.85 }, { scale: 1 }]);
governor.reset();
assert.equal(governor.scale, 1);

const lights = Array.from({ length: 100 }, (_, i) => ({ x: Math.sin(i) * i, z: Math.cos(i) * i }));
const point = { x: 8, z: -4 };
const distance = p => (p.x - point.x) ** 2 + (p.z - point.z) ** 2;
assert.deepEqual(nearestXZ(lights, point, 8), [...lights].sort((a, b) => distance(a) - distance(b)).slice(0, 8));
assert.deepEqual(nearestXZ(lights, point, 0), []);

const box = new THREE.BoxGeometry(2, 3.2, 2);
const original = box.index.array.slice();
groupStoneBox(box);
assert.deepEqual(box.groups.map(({ start, count, materialIndex }) => [start, count, materialIndex]), [[0, 24, 0], [24, 12, 1]]);
assert.deepEqual([...box.index.array], [0, 1, 4, 5, 2, 3].flatMap((face) => [...original.slice(face * 6, face * 6 + 6)]));
box.dispose();

// Automatic changes must not overwrite the graphics preference saved in the menu.
globalThis.window = globalThis.document = { addEventListener() {} };
const { Game } = await import("../src/game/game.js");
const saved = [];
globalThis.localStorage = { setItem: (...args) => saved.push(args) };
const game = {
  quality: "ultra", governor: new ResolutionGovernor(), paused: false, level: {}, time: 10,
  ui: { toast() {} }, applyQuality() {}, resize() {}, setQuality: Game.prototype.setQuality,
};
for (let i = 0; i < 500; i++) Game.prototype.watchFrameRate.call(game, 0.05);
assert.equal(game.quality, "high");
for (let i = 0; i < 500; i++) Game.prototype.watchFrameRate.call(game, 0.05);
assert.equal(game.quality, "low");
assert.deepEqual(saved, []);
game.setQuality("ultra");
assert.deepEqual(saved, [["ashen-depths-gfx", "ultra"]]);
game.setQuality("invalid");
assert.equal(game.quality, "ultra");

// A setting the player picks is left alone; only the resolution drops.
for (let i = 0; i < 4000; i++) Game.prototype.watchFrameRate.call(game, 0.05);
assert.equal(game.quality, "ultra");
assert.equal(game.governor.scale, 0.7);

// A device held at 30 fps (power saving) gets its full picture back, and keeps it.
const run = (g, fps, seconds, jitter = 0) => {
  const out = [];
  for (let i = 0; i < fps * seconds; i++) { const c = g.sample((1 + (i % 2 ? jitter : -jitter)) / fps); if (c) out.push(c); }
  return out;
};
const capped = new ResolutionGovernor();
assert.deepEqual(run(capped, 30, 180), [{ scale: 0.85 }, { scale: 0.7 }, { scale: 1 }]);
// Really struggling after that still lowers it, and normal speed lifts the limit.
assert.deepEqual(run(capped, 20, 7), [{ scale: 0.85 }]);
run(capped, 60, 60);
assert.equal(capped.cap, 0);
assert.equal(capped.scale, 1);
// An uneven 30 fps, or 30 fps only reached by lowering the picture, is a slow device and not a limit.
assert.ok(run(new ResolutionGovernor(), 30, 30, 0.4).some((c) => c.lowerQuality));
const slow = new ResolutionGovernor();
run(slow, 20, 7);
assert.ok(run(slow, 30, 30).some((c) => c.lowerQuality));
console.log("framerate tests passed");
