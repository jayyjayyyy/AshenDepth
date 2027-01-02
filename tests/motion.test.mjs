// The maths behind the movement layer (src/game/motion.js).
import assert from "node:assert/strict";
import * as THREE from "three";
import { fadeCurve, solveTwoBone, fallbackTiming, slamPose, Ragdoll } from "../src/game/motion.js";
import { advancePhysics, PHYSICS_STEP, slideXZ } from "../src/game/physics.js";
import { ClothSim } from "../src/game/cloth.js";
import { disposeObject, share } from "../src/game/dispose.js";

// Inertialization: starts on the old pose, ends on the new one, never overshoots.
for (const [x0, v0, T] of [[1, 0, 0.2], [0.6, -4, 0.2], [2, -12, 0.14]]) {
  assert.ok(Math.abs(fadeCurve(x0, v0, T, 0) - x0) < 1e-9);
  assert.ok(Math.abs(fadeCurve(x0, v0, T, T * 0.9999)) < 1e-3);
  assert.equal(fadeCurve(x0, v0, T, T), 0);
}

// Leg IK: the ankle reaches a target in range, and stays finite for one that is too far.
const leg = () => {
  const root = new THREE.Object3D(), up = new THREE.Bone(), low = new THREE.Bone(), foot = new THREE.Bone();
  root.scale.setScalar(0.01); up.position.y = 100; low.position.y = -50; foot.position.y = -50;
  root.add(up); up.add(low); low.add(foot); root.updateMatrixWorld(true);
  return { root, up, low, foot };
};
const pole = new THREE.Vector3(0, 0, 1), at = new THREE.Vector3();
for (const t of [[0, 0.2, 0.3], [0.1, 0.1, -0.35], [0, 0.5, 0]]) {
  const L = leg(), target = new THREE.Vector3(...t);
  solveTwoBone(L.up, L.low, L.foot, target, pole);
  L.root.updateMatrixWorld(true);
  assert.ok(L.foot.getWorldPosition(at).distanceTo(target) < 2e-3, `ankle reaches ${t}`);
  assert.ok(L.low.getWorldPosition(at).z > -1e-6 || t[2] < 0, "knee bends forward");
}
const far = leg();
solveTwoBone(far.up, far.low, far.foot, new THREE.Vector3(0, -3, 4), pole);
assert.ok(Number.isFinite(far.foot.getWorldPosition(at).x));

// Equal elapsed time produces equal simulation steps across display refresh rates.
for (const fps of [30, 60, 90, 144, 240]) {
  let rest = 0, steps = 0;
  for (let i = 0; i < fps; i++) rest = advancePhysics(rest, 1 / fps, h => { assert.equal(h, PHYSICS_STEP); steps++; });
  assert.equal(steps, 60);
  assert.ok(rest < 1e-8);
}
let steps = 0;
advancePhysics(0, 10, () => steps++);
assert.equal(steps, 6, "catch-up is bounded after a stall");
assert.equal(advancePhysics(0.01, Infinity, () => assert.fail()), 0.01);
const falling = { t: 0, acc: 0, fallCalls: 0, fall() { this.fallCalls++; } };
for (let i = 0; i < 120; i++) Ragdoll.prototype.step.call(falling, 1 / 120);
assert.equal(falling.fallCalls, 60);

const pos = {};
assert.equal(slideXZ(pos, 0, 0, 2, 2, x => x >= 0.9 && x <= 1.1), 1);
assert.ok(pos.x < 0.9 && Math.abs(pos.z - 2) < 1e-8, "slides along a wall without crossing it");
assert.equal(slideXZ(pos, 0, 0, 2, 2, (x, z) => x >= 0.9 || z >= 0.9), 3);
assert.equal(slideXZ(pos, 0, 0, 1, 2, null), 0);
assert.deepEqual(pos, { x: 1, z: 2 });
assert.equal(slideXZ(pos, 0, 0, NaN, 1, null), 3);

// Procedural attacks keep the same strike phase for short and long wind-ups.
for (const hit of [0.05, 0.09, 0.12, 0.3, 0.85, 2]) {
  const T = fallbackTiming(hit);
  assert.ok(Math.abs((hit - T.delay) / T.duration - 0.4) < 1e-8);
  assert.ok(T.end > hit);
  assert.ok(Object.values(slamPose(0, hit)).every(Number.isFinite));
}
assert.equal(fallbackTiming(NaN).hit, 0.15);
assert.ok(Object.values(slamPose(0, NaN)).every(Number.isFinite));

// A cloth point on a capsule's axis must be pushed out as well.
const clothPoint = { p: { rows: 2, gap: [[0, 1]] }, x: new Float32Array([0, 0, 0, 0, 1, 0]), n: 2, bone: [{}, {}] };
ClothSim.prototype.collide.call({ caps: [{ pa: new THREE.Vector3(), pb: new THREE.Vector3(0, 2, 0) }], size: () => 1 }, clothPoint);
assert.ok(Math.abs(Math.hypot(clothPoint.x[3], clothPoint.x[5]) - 1) < 1e-6);

// Shared resources survive disposal and repeated references are freed once.
const g = new THREE.BoxGeometry(), m = new THREE.MeshStandardMaterial(), kept = share(new THREE.MeshBasicMaterial());
let gd = 0, md = 0, kd = 0;
g.addEventListener("dispose", () => gd++); m.addEventListener("dispose", () => md++); kept.addEventListener("dispose", () => kd++);
const group = new THREE.Group();
group.add(new THREE.Mesh(g, [m, kept]), new THREE.Mesh(g, m));
disposeObject(group);
assert.deepEqual([gd, md, kd], [1, 1, 0]);
console.log("motion tests passed");
