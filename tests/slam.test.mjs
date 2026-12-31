// Boss slams land when the damage does, and the stock idle no longer turns its back on the player.
import assert from "node:assert/strict";
import * as THREE from "three";
import { slamPose, SLAM_HOLD, SLAM_RISE } from "../src/game/motion.js";
globalThis.window = globalThis.document = { addEventListener() {} };
const { calmIdle } = await import("../src/game/models.js");

for (const hit of [0.55, 0.85, 1.05, 1.15]) {
  const before = { ...slamPose(hit - 0.06, hit) }, at = { ...slamPose(hit, hit) }, top = { ...slamPose(hit * 0.7, hit) };
  assert.ok(top.arms < -0.2 && top.fold < 0, "arms are overhead, body leaning back, during the warning");
  assert.ok(before.down < 0.3 && at.down > 0.999, "the weapon reaches the floor on the hit, not before");
  assert.ok(at.w === 1 && slamPose(hit + SLAM_HOLD * 0.9, hit).w === 1, "holds the impact");
  assert.equal(slamPose(hit + SLAM_HOLD + SLAM_RISE, hit).w, 0, "ends back in the idle");
  let last = slamPose(hit, hit).w;
  for (let t = hit; t < hit + SLAM_HOLD + SLAM_RISE; t += 1 / 60) { const w = slamPose(t, hit).w; assert.ok(last - w < 0.06, "gets up without a snap"); last = w; }
}

const up = new THREE.Vector3(0, 1, 0), times = [], q = [];
for (let i = 0; i <= 40; i++) { times.push(i / 10); new THREE.Quaternion().setFromAxisAngle(up, -1.2 + Math.sin(i / 6) * 0.8).toArray(q, i * 4); }
const clip = calmIdle(new THREE.AnimationClip("Idle", 4, [new THREE.QuaternionKeyframeTrack("Hips.quaternion", times, q)]), "Hips", up, new THREE.Quaternion());
const read = clip.tracks[0].createInterpolant(), r = new THREE.Quaternion();
for (let t = 0; t <= clip.duration; t += 0.05) { r.fromArray(read.evaluate(t)); assert.ok(Math.abs(2 * Math.atan2(r.y, r.w)) < 0.2, "faces forward all the way through"); }
console.log("slam tests passed");
