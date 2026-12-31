// A held weapon is turned clear of the body, stays put once it is, and goes back to its grip after.
import assert from "node:assert/strict";
import * as THREE from "three";
import { WeaponGuard, nearSeg } from "../src/game/weaponguard.js";

const model = new THREE.Group(), by = {};
const joint = (name, x, y, z, parent = model) => { const b = new THREE.Bone(); b.name = name; b.position.set(x, y, z); parent.add(b); return (by[name] = b); };
joint("Hips", 0, 1, 0); joint("neck", 0, 1.5, 0);
const hand = joint("RightHand", -0.35, 1.2, 0);
const blade = new THREE.Mesh(new THREE.BoxGeometry(0.03, 0.9, 0.03).translate(0, 0.35, 0));
blade.rotation.z = -Math.PI / 2; // points at +X, straight through the chest
hand.add(blade);
const R = 0.18, body = { size: 0.5, caps: [{ a: "Hips", b: "neck", r: R }] };
const guard = new WeaponGuard(model, body, [{ node: blade, bone: "RightHand", weapon: "test_blade" }], false);

const a = new THREE.Vector3(0, 1, 0), b = new THREE.Vector3(0, 1.5, 0), p = new THREE.Vector3(), q = new THREE.Vector3();
const depth = () => { let d = 0; for (let y = 0.12; y <= 0.8; y += 0.02) d = Math.max(d, R - nearSeg(blade.localToWorld(p.set(0, y, 0)), a, b, q)); return d; };
model.updateMatrixWorld(true);
assert.ok(depth() > 0.15, "the blade starts inside the body");
const step = () => { hand.quaternion.identity(); guard.update(1 / 60); }; // the clip resets the wrist every frame
for (let i = 0; i < 60; i++) step();
assert.ok(depth() < 0.02, `still ${depth().toFixed(3)} m inside`);
let last = blade.getWorldQuaternion(new THREE.Quaternion()), worst = 0;
for (let i = 0; i < 60; i++) { step(); const now = blade.getWorldQuaternion(new THREE.Quaternion()); worst = Math.max(worst, now.angleTo(last)); last = now; }
assert.ok(worst < 0.06, `the blade twitches by ${worst.toFixed(3)} rad a frame`);
hand.position.x = -2;
for (let i = 0; i < 180; i++) step();
assert.ok(p.set(0, 1, 0).transformDirection(blade.matrixWorld).x > 0.999, "clear of the body, it points the way it was held");
console.log("weapon guard tests passed");
