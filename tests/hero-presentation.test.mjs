import assert from "node:assert/strict";
import { CLASS_ORDER } from "../src/data/classes.js";
import { createHeroPreloader } from "../src/game/hero-preload.js";
import { loadManifest, modelReady } from "../src/game/models.js";
import { classGlyph, effectSeed, emitClassCast, flightGlyph, updateFlightGlyph } from "../src/game/class-vfx.js";
import { disposeObject } from "../src/game/dispose.js";

// Concurrent callers share a bounded load, and failed models can be retried.
let active = 0, peak = 0, fail = true;
const loaded = new Set(), progress = [];
const preload = createHeroPreloader(["a", "b", "c"], async id => {
  active++; peak = Math.max(peak, active);
  await new Promise(resolve => setTimeout(resolve, 1));
  active--;
  if (id !== "b" || !fail) loaded.add(id);
}, id => loaded.has(id));
const first = preload.start((done, total) => progress.push([done, total]));
assert.equal(first, preload.start());
assert.deepEqual((await first).missing, ["b"]);
assert.equal(preload.ready, false);
assert.equal(peak, 2);
assert.deepEqual(progress.at(-1), [3, 3]);
fail = false;
assert.deepEqual((await preload.start()).missing, []);
assert.equal(preload.ready, true);

// A failed manifest can be retried and must not report models as loaded.
globalThis.fetch = async () => { throw new Error("offline"); };
await loadManifest();
assert.equal(modelReady("player_samurai"), false);
globalThis.fetch = async () => ({ ok: true, json: async () => ({ models: {} }) });
await loadManifest();
assert.equal(modelReady("player_samurai"), true, "unlisted models use the built-in fallback");

// Every class has a finite, distinct visual signature and reuses its geometry.
const signatures = new Set();
for (const id of CLASS_ORDER) {
  const geo = classGlyph(id, 0), vertices = geo.getAttribute("position").array;
  assert.ok(vertices.length > 0 && [...vertices].every(Number.isFinite), id);
  assert.equal(classGlyph(id, 0), geo);
  signatures.add([...vertices].slice(0, 24).join(","));
}
assert.equal(signatures.size, CLASS_ORDER.length);
assert.equal(effectSeed("example"), effectSeed("example"));
let item;
const fx = { magic: { scale: 1 }, add(mesh, life, update) { item = { mesh, life, update }; } };
const origin = { x: 1, z: 2 };
emitClassCast(fx, { classId: CLASS_ORDER[0], abilityId: "example", origin, direction: { x: 1, z: 0 } });
origin.x = 4; item.update(item, 0.5);
assert.equal(item.mesh.position.x, 4);
disposeObject(item.mesh);
const flight = flightGlyph(CLASS_ORDER[0], "example", undefined, 0.3);
updateFlightGlyph(flight, 0.1, 1, 0);
assert.ok(Number.isFinite(flight.children[0].rotation.y));
disposeObject(flight);
console.log("hero presentation tests passed");
