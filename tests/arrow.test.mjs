import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import * as THREE from "three";
import { ABILITIES } from "../src/data/abilities.js";
import { ARROW_STYLES, arrowShape, arrowStyle, arrowVisual, arrowRain } from "../src/game/arrow.js";
import { updateEnemyFlight } from "../src/game/enemy-vfx.js";
import { disposeObject, SHARED } from "../src/game/dispose.js";

for (const style of ARROW_STYLES) {
  const g = arrowShape(style);
  assert.equal(g, arrowShape(style), `${style} is built once`);
  assert.ok(SHARED.has(g));
  for (const a of Object.values(g.attributes)) assert.ok([...a.array].every(Number.isFinite), style);
  g.computeBoundingBox();
  const s = g.boundingBox.getSize(new THREE.Vector3());
  assert.ok(s.z > 3 * Math.max(s.x, s.y), `${style} is long and thin`);
}

// The point leads, whichever way it is fired.
for (const [dx, dz] of [[1, 0], [-1, 0], [0, 1], [0, -1], [0.6, 0.8]]) {
  const v = arrowVisual("arrow", 0xffffff, 0.22, dx, dz);
  v.updateMatrixWorld(true);
  const tip = new THREE.Vector3(0, 0, 1).transformDirection(v.arrow.matrixWorld);
  assert.ok(Math.abs(tip.x - dx) < 1e-6 && Math.abs(tip.z - dz) < 1e-6);
  updateEnemyFlight(v, 1, 20);
  assert.equal(v.enemyTrail.mesh.scale.z, v.enemyTrail.length);
  let freed = false;
  v.arrow.geometry.addEventListener("dispose", () => { freed = true; });
  disposeObject(v);
  assert.equal(freed, false, "shared model survives one arrow landing");
}

// Every bow ability uses an arrow, and spells and thrown blades don't.
for (const id of ["arrow_shot", "multishot", "piercing_shot", "explosive_arrow", "frost_arrow", "grapple_arrow", "starfall_barrage", "hunters_volley"]) {
  assert.ok(ABILITIES[id].effects.some((e) => e.type === "proj"), id);
  assert.ok(ARROW_STYLES.includes(arrowStyle(id)), id);
}
for (const id of ["arcane_bolt", "death_coil", undefined]) assert.equal(arrowStyle(id), null);

// Rain lands point down inside its circle.
let item;
const rain = arrowRain({ add: (mesh, life, update) => { item = { mesh, life, update }; } }, { x: 3, z: 4 }, 3.6);
const high = rain.children[0].position.y;
item.update({}, 0.5);
assert.ok(rain.children[0].position.y < high);
rain.updateMatrixWorld(true);
for (const m of rain.children) {
  assert.ok(Math.hypot(m.position.x, m.position.z) <= 3.6);
  assert.ok(new THREE.Vector3(0, 0, 1).transformDirection(m.matrixWorld).y < -0.9);
}
disposeObject(rain);

// Enemy bows and wall traps ask for arrows too.
const game = readFileSync(new URL("../src/game/game.js", import.meta.url), "utf8");
assert.equal(game.match(/"husk"/g)?.length, 2);
assert.match(readFileSync(new URL("../src/game/hazards.js", import.meta.url), "utf8"), /arrow: "husk"/);
console.log("Arrow visuals passed");
