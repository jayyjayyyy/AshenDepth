// Startup preloads heroes, while floor loads stay scoped to the selected floor.
import assert from "node:assert/strict";
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { Avatar, keysForFloor, keysForHero } from "../src/game/models.js";
import * as THREE from "three";

// Tinting one avatar must preserve relief and leave other avatars' materials alone.
const normal = new THREE.Texture(), original = new THREE.MeshStandardMaterial({ color: 0xabcdef, normalMap: normal });
const basic = new THREE.MeshBasicMaterial({ color: 0xffffff }), geo = new THREE.BoxGeometry();
const makeAvatar = () => {
  const root = new THREE.Group();
  root.add(new THREE.Mesh(geo, [original, basic]), new THREE.Mesh(geo, original));
  const avatar = { root, key: "player_test", tint: "ash" };
  Avatar.prototype.finishLook.call(avatar);
  return avatar;
};
const first = makeAvatar(), second = makeAvatar();
assert.equal(first.root.children[0].material[0], first.root.children[1].material);
assert.notEqual(first.root.children[1].material, second.root.children[1].material);
assert.equal(first.root.children[1].material.normalMap, normal);
assert.equal(original.color.getHex(), 0xabcdef);
assert.equal(first.materials.length, 1, "only emissive materials participate in flashes");

// A new procedural attack replaces old timing and lands on the requested beat.
const actor = { motion: { inertialize() {}, attack(args) { this.last = args; } }, lunge: {}, swingT: 1 };
const timing = Avatar.prototype.attack.call(actor, "attack", 0.85, "attack", "hero");
assert.equal(timing.strikeIn, 0.85);
assert.ok(Math.abs(actor.swingDelay + actor.swingDuration * 0.4 - timing.strikeIn) < 1e-8);
assert.equal(actor.motion.last.end, timing.dur);
assert.equal(actor.swingT, 0);
assert.equal(Avatar.prototype.attack.call(actor, "attack", NaN).strikeIn, 0.15);
import { ABILITIES } from "../src/data/abilities.js";
import { CLASSES } from "../src/data/classes.js";

const manifest = JSON.parse(readFileSync(new URL("../public/models/manifest.json", import.meta.url), "utf8"));
const all = Object.keys(manifest.models || {});
assert.ok(all.length >= 40, "manifest lists the full model set");

assert.deepEqual(keysForHero("samurai"), ["player_samurai"]);

const floor1 = keysForFloor(1, "samurai");
assert.ok(floor1.includes("player_samurai"));
assert.ok(floor1.includes("skeleton"));
assert.ok(floor1.includes("trader"));
assert.ok(floor1.includes("boss_warden"));
assert.ok(!floor1.includes("spider"), "spiders start on floor 3");
assert.ok(!floor1.includes("player_mage"), "other heroes stay unloaded");
assert.ok(!floor1.includes("boss_emberking"), "later bosses stay unloaded");
assert.ok(floor1.length < all.length, `floor 1 loads ${floor1.length} of ${all.length} models`);

assert.ok(!floor1.some((k) => k.startsWith("miniboss_") || k.startsWith("summon_") || k === "bonehound"), "minibosses and unused summons wait until they appear");
assert.ok(keysForFloor(1, "samurai", { weapon: { summon: "bonehound" }, armor: null }).includes("bonehound"), "summons on your gear are ready");

const floor4 = keysForFloor(4, "ranger");
assert.ok(floor4.includes("player_ranger"));
assert.ok(floor4.includes("wolf"));
assert.ok(floor4.includes("spider"));
assert.ok(floor4.includes("stalker"));

const main = readFileSync(new URL("../src/main.js", import.meta.url), "utf8");
const models = readFileSync(new URL("../src/game/models.js", import.meta.url), "utf8");
assert.match(models, /floor loads are scoped by the caller/);
assert.doesNotMatch(models, /for \(const \[key, file\] of Object\.entries\(manifest\.models/);
assert.match(main, /heroPreload\.start/);

// Every ability, weapon type and potion has its picture; every piece of scenery the code asks for exists.
const has = (f) => existsSync(new URL(`../public/${f}`, import.meta.url));
for (const n of [...Object.keys(ABILITIES), ...Object.keys(CLASSES).map((c) => `gear_${c}`), "gear_armor", "gear_accessory", "potion_hp", "potion_mp"]) assert.ok(has(`icons/${n}.webp`), `icon for ${n}`);
const src = readdirSync(new URL("../src/game/", import.meta.url)).map((f) => readFileSync(new URL(`../src/game/${f}`, import.meta.url), "utf8")).join("\n");
const props = [...src.matchAll(/dress\([\w.]+, "(\w+)"/g)].map((m) => m[1]);
assert.ok(props.length >= 14, "found the scenery the code uses");
for (const n of props) assert.ok(has(`models/props/${n}.glb`), `scenery ${n}`);
// Nobody borrows somebody else's weapon.
const owner = {};
for (const [who, list] of Object.entries(manifest.held)) for (const { weapon } of list) { assert.ok(!owner[weapon] || owner[weapon] === who, `${who} and ${owner[weapon]} share ${weapon}`); owner[weapon] = who; }

console.log("models tests passed");

// Stiff open fingers close round the handle: nothing is left sticking out past the grip.
{
  const { closeHands, KNUCKLE, CURL_R } = await import("../src/game/grip.js");
  for (const name of ["RightHand", "LeftHand"]) {
    const geo = new THREE.BoxGeometry(0.03, 0.2, 0.08, 1, 20, 1).translate(0, 0.1, 0), n = geo.attributes.position.count;
    geo.setAttribute("skinIndex", new THREE.Uint16BufferAttribute(new Uint16Array(n * 4), 4));
    geo.setAttribute("skinWeight", new THREE.Float32BufferAttribute(Float32Array.from({ length: n * 4 }, (_, i) => (i % 4 ? 0 : 1)), 4));
    const bone = new THREE.Bone(); bone.name = name;
    const mesh = new THREE.SkinnedMesh(geo, new THREE.MeshBasicMaterial()); mesh.add(bone); mesh.bind(new THREE.Skeleton([bone]));
    closeHands(new THREE.Group().add(mesh), [{ bone: name, weapon: "sword" }]);
    const box = new THREE.Box3().setFromBufferAttribute(geo.attributes.position), side = name === "RightHand" ? -1 : 1;
    assert.ok(box.max.y < KNUCKLE + CURL_R * 2 + 0.02, `${name}: fingertips still at ${box.max.y.toFixed(3)}`);
    assert.ok(side * (side < 0 ? box.min.x : box.max.x) > CURL_R * 1.5, `${name}: fingers wrap the palm side`);
  }
}
