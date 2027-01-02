import assert from "node:assert/strict";
import fs from "node:fs";
import * as THREE from "three";
import { bindCreatureMotion, applyCreatureMotion, creatureAttackPhase } from "../src/game/creature-motion.js";
import { Motion } from "../src/game/motion.js";

const files = { wolf:"wolf", bonehound:"bonehound", cerberus:"summon_cerberus", miretoad:"miretoad",
  spider:"spider", boss_spiderqueen:"boss_spiderqueen", kingcobra:"summon_kingcobra", imp:"imp",
  gravemoth:"gravemoth", dragon:"summon_dragon", boss_drake:"boss_drake", miniboss_matriarch:"miniboss_matriarch",
  emberwisp:"emberwisp", frostsprite:"frostsprite", ghoul:"ghoul", zombie:"zombie" };
for (const [key, file] of Object.entries(files)) {
  const bytes = fs.readFileSync(new URL(`../public/models/${file}.glb`, import.meta.url));
  const gltf = JSON.parse(bytes.subarray(20, 20 + bytes.readUInt32LE(12)).toString());
  const root = new THREE.Group();
  for (const i of gltf.skins[0].joints) {
    const bone = new THREE.Bone(); bone.name = gltf.nodes[i].name || ""; root.add(bone);
  }
  const rig = bindCreatureMotion(root, key);
  assert.ok(rig?.bones.length, `${key} has a matching pose`);
  const before = rig.bones.map(p => p.bone.quaternion.clone());
  applyCreatureMotion(rig, { t: 0.5, strikeIn: 0.5, end: 0.9, move: "breath", big: true });
  assert.ok(rig.bones.some((p,i) => p.bone.quaternion.angleTo(before[i]) > 0.01), key);
  for (const p of rig.bones) assert.ok(p.bone.quaternion.toArray().every(Number.isFinite), key);
}
assert.deepEqual(creatureAttackPhase(0, 0.5, 1), { wind: 0, hit: 0 });
assert.deepEqual(creatureAttackPhase(0.5, 0.5, 1), { wind: 0, hit: 1 });
assert.deepEqual(creatureAttackPhase(2, 0.5, 1), { wind: 0, hit: 0 });
assert.equal(bindCreatureMotion(new THREE.Group(), "player_knight"), null);

// The actual motion layer restores the underlying pose before the next frame.
const body = new THREE.Group();
for (const name of ["Abdomen", "L1", "R1"]) { const b = new THREE.Bone(); b.name = name; body.add(b); }
const motion = new Motion({ key:"spider", root:new THREE.Group(), height:2, detail:true });
motion.bind(body, {});
motion.attack({ strikeIn:0.5, end:0.9, big:false, ranged:false, aim:0, move:"web" });
motion.apply(0.25);
assert.ok(body.children[1].quaternion.angleTo(new THREE.Quaternion()) > 0.01);
motion.restore();
assert.ok(body.children[1].quaternion.angleTo(new THREE.Quaternion()) < 1e-6);
console.log("Creature attack motion passed");
