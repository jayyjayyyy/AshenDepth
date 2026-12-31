// The spell tables (src/game/magic.js) line up with the abilities and the sounds.
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { ELEMENTS, SPELLS, Magic } from "../src/game/magic.js";
import { ABILITIES } from "../src/data/abilities.js";

const sfx = readFileSync(new URL("../src/game/sfx.js", import.meta.url), "utf8");
for (const [k, e] of Object.entries(ELEMENTS)) assert.ok(new RegExp(`^  ${e.boom}: `, "m").test(sfx), `${k}: sound ${e.boom} exists`);
for (const [id, el] of Object.entries(SPELLS)) {
  assert.ok(ABILITIES[id], `${id} is an ability`);
  assert.ok(ELEMENTS[el], `${id}: element ${el} exists`);
  assert.ok(ABILITIES[id].effects.some((e) => ["proj", "aoe", "chain"].includes(e.type)), `${id} has something to cast`);
}

// A misspelled sound name is silent, so check every one the game asks for by name.
for (const dir of ["game", "ui"]) for (const f of readdirSync(new URL(`../src/${dir}`, import.meta.url)).filter((f) => f !== "sfx.js")) {
  const src = readFileSync(new URL(`../src/${dir}/${f}`, import.meta.url), "utf8");
  for (const [call] of src.matchAll(/sfx\.play\([^;]*/g)) for (const [, name] of call.matchAll(/[?:(] ?"([a-z_]+)"/g)) assert.ok(new RegExp(`^  ${name}: `, "m").test(sfx), `${f}: sound ${name} exists`);
}

// Particles stay inside their buffers however much is going on, and all of it dies out.
const m = new Magic({ add() {} });
for (let i = 0; i < 200; i++) { m.burst(0, 1, 0, 1, 0, "fire", true); m.blast({ x: 0, z: 0 }, 6, "frost"); m.charge(() => ({ x: 0, y: 1, z: 0 }), "arcane", 0.5); }
for (let i = 0; i < 20; i++) { m.update(1 / 30); assert.ok(m.geo.instanceCount <= 1200 && m.live.length <= 700); }
for (let i = 0; i < 90; i++) m.update(1 / 30);
assert.equal(m.live.length + m.charges.length + m.geo.instanceCount, 0);
console.log("magic tests passed");
