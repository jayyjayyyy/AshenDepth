import assert from "node:assert/strict";
import * as THREE from "three";
import { enemyFlightVisual, updateEnemyFlight, enemyImpactVisual, enemySlamVisual, enemySpellBurst } from "../src/game/enemy-vfx.js";
import { ELEMENTS } from "../src/game/magic.js";
import { disposeObject, SHARED } from "../src/game/dispose.js";

const core = new THREE.Mesh(new THREE.SphereGeometry(1), new THREE.MeshBasicMaterial());
core.scale.setScalar(0.3);
const first = enemyFlightVisual(core, 0xff8844, 0.3, 1, 0);
const second = enemyFlightVisual(new THREE.Object3D(), 0x66aaff, 0.5, 0, 1);
assert.equal(first.children[0], core);
assert.equal(first.enemyTrail.mesh.geometry, second.enemyTrail.mesh.geometry);
assert.ok(SHARED.has(first.enemyTrail.mesh.geometry));
assert.ok(Math.abs(first.enemyTrail.mesh.rotation.y - Math.PI / 2) < 1e-6);
for (const attribute of Object.values(first.enemyTrail.mesh.geometry.attributes)) {
  assert.ok([...attribute.array].every(Number.isFinite));
}
updateEnemyFlight(first, 0.05, 10);
assert.ok(first.enemyTrail.mesh.scale.z > 0.01);
updateEnemyFlight(first, 100, 10);
assert.equal(first.enemyTrail.mesh.scale.z, first.enemyTrail.length);
updateEnemyFlight(first, NaN, 10);
assert.ok(Number.isFinite(first.enemyTrail.mesh.scale.z));
updateEnemyFlight(null, 1, 1);

for (const el of Object.keys(ELEMENTS)) {
  const spell = enemyFlightVisual(new THREE.Object3D(), 0xff8844, 0.3, 0, 1, el);
  assert.ok(spell.spellVisual && spell.spellVisual.spellSpin.children.length >= 3, el);
  updateEnemyFlight(spell, 0.1, 10);
  assert.ok(spell.spellVisual.spellSpin.rotation.z > 0, el);
  spell.spellVisual.traverse(node => {
    if (node.geometry) {
      assert.ok(SHARED.has(node.geometry), el);
      assert.ok([...node.geometry.getAttribute("position").array].every(Number.isFinite), el);
    }
  });
  disposeObject(spell);
}

let effect;
const fx = { add(mesh, life, update) { effect = { mesh, life, update }; } };
const impact = enemyImpactVisual(fx, { x: 2, z: 3 }, 0xff8844, 0.3);
assert.equal(effect.mesh, impact);
assert.ok(effect.life > 0);
assert.deepEqual(impact.position.toArray(), [2, 0.09, 3]);
effect.update({}, 1);
const initialRadius = impact.scale.x;
effect.update({}, 0.25);
assert.ok(impact.scale.x > initialRadius && impact.material.opacity < 0.1);
const slam = enemySlamVisual(fx, { x: 4, z: 5 }, 4);
assert.equal(effect.mesh, slam);
assert.ok(SHARED.has(slam.geometry));
assert.ok([...slam.geometry.getAttribute("position").array].every(Number.isFinite));
effect.update({}, 0.5);
assert.ok(slam.scale.y > 0 && Number.isFinite(slam.scale.y));
for (const el of Object.keys(ELEMENTS)) {
  const burst = enemySpellBurst(fx, { x: 4, z: 5 }, 4, el);
  assert.ok(SHARED.has(burst.geometry), el);
  assert.ok([...burst.geometry.getAttribute("position").array].every(Number.isFinite), el);
  effect.update({}, 0.5);
  assert.ok(burst.scale.y > 0, el);
  disposeObject(burst);
}
assert.equal(enemySpellBurst(fx, { x: 0, z: 0 }, 1, "unknown"), null);
disposeObject(first);
disposeObject(second);
disposeObject(impact);
disposeObject(slam);
console.log("Enemy visual effects passed");
