// The maths behind the movement layer (src/game/motion.js).
import assert from "node:assert/strict";
import * as THREE from "three";
import { fadeCurve, solveTwoBone } from "../src/game/motion.js";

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
console.log("motion tests passed");
