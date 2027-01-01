import assert from "node:assert/strict";
import * as THREE from "three";
import { secretDoorFace } from "../src/game/secret-door.js";
import { codexEntries } from "../src/data/codex.js";
import { CLASSES } from "../src/data/classes.js";
import { MERCHANT_DEMON, merchantDemonLevel, merchantDemonRewards } from "../src/data/merchant-demon.js";
// Load model definitions without a browser canvas.
import "../src/game/models.js";

for (const kind of ["vault", "sanctum", "crack"]) {
  const face = secretDoorFace({ width: 6, kind });
  assert.ok(face.children.length <= 3);
  for (const mesh of face.children) {
    const p = mesh.geometry.getAttribute("position");
    assert.ok(p.count > 0 && [...p.array].every(Number.isFinite), kind);
    mesh.geometry.computeBoundingBox();
    assert.ok(mesh.geometry.boundingBox.max.z < 0.3, kind);
    mesh.geometry.dispose(); mesh.material.dispose();
  }
}
assert.equal(merchantDemonLevel(5), 10);
assert.equal(merchantDemonLevel(1), 6);
assert.equal(merchantDemonLevel(27.9), 32);
assert.equal(merchantDemonLevel(NaN), 6);
assert.ok(MERCHANT_DEMON.patterns.every(p => ["melee", "volley", "nova"].includes(p)));
const rewards = merchantDemonRewards(() => 0.5, 5);
assert.equal(rewards.length, 2);
assert.ok(rewards.every(x => x.rarity === "mythic" && x.slot === "weapon" && x.floor === 5));
assert.notEqual(rewards[0].id, rewards[1].id);

globalThis.window = { addEventListener() {} };
globalThis.document = { addEventListener() {} };
const { Game } = await import("../src/game/game.js");
const game = Object.create(Game.prototype);
let disposed = 0, spawned = null, drops = [], warnings = 0;
const merchant = { kind: "trader", r: 0.75, pos: new THREE.Vector3(2, 0, 2), avatar: { dispose() { disposed++; } } };
Object.assign(game, {
  floor: 5, char: { level: 4 }, trader: merchant, enemies: [],
  level: { fits: () => true, isWall: () => false },
  fx: { ring() {}, sparks() {} },
  ui: { setBoss() {}, banner() {}, toast() { warnings++; } },
  time: 0, attackNo: 0,
  spawnBossLike(kind, id, pos, opts) { spawned = { kind, id, pos, opts }; return { name: opts.def.name, pos }; },
});
assert.deepEqual([...game.playerTargets()], [merchant]);
const attack = (hits = 1) => { game.attackNo++; for (let i = 0; i < hits; i++) game.hitEnemy(merchant, 1); };
// One attack is one hit, even with five arrows, and he warns you first.
attack(5);
assert.equal(merchant.pokes, 1);
attack();
assert.equal(warnings, 2);
assert.equal(disposed, 0);
// Leave him alone for a while and he forgets.
game.time = 7;
attack();
assert.equal(merchant.pokes, 1);
attack();
assert.equal(disposed, 0);
attack();
assert.equal(warnings, 4);
assert.equal(disposed, 1);
assert.equal(spawned.opts.scaleFloor, 9);
assert.equal(spawned.opts.def, MERCHANT_DEMON);
assert.equal(game.boss.merchantDemon, true);
assert.equal(game.bossLocked, true);
game.hitEnemy(merchant, 1);
assert.equal(disposed, 1);
// A lingering attack stays one hit, whatever else the player does while it lands.
{
  const t = { kind: "trader" }, g = Object.assign(Object.create(Game.prototype), { floor: 5, trader: t, time: 0, attackNo: 1, timers: [], provoked: 0, provokeTrader() { this.provoked++; } });
  let landed = 0;
  g.applyEffects = () => { g.later(1, () => { landed++; g.hitEnemy(t, 1); }); g.later(1, () => { landed++; g.hitEnemy(t, 1); }); };
  g.runEffects([]);
  const first = g.timers.splice(0);
  first[0].fn();
  g.attackNo = 2;
  first[1].fn();
  assert.equal(landed, 2);
  g.hitEnemy(t, 1, { cast: 1 });
  assert.equal(g.provoked, 1);
  g.hitEnemy(t, 1, { cast: 2 });
  assert.equal(g.provoked, 2);
  assert.equal(g.castNo, undefined);
}
// He warns longer than other bosses before his claws: pose, danger circle and hit all share the same time.
for (const merchantDemon of [true, false]) {
  const times = [], e = { kind: "boss", merchantDemon, def: MERCHANT_DEMON, aggro: true, enraged: true, r: 1.2, atk: 1, speed: 1, pos: new THREE.Vector3(), state: "melee_chase", t: 1 };
  e.avatar = { materials: [], attack: (kind, t) => times.push(t) };
  const g = Object.assign(Object.create(Game.prototype), { char: {}, player: { pos: new THREE.Vector3(2, 0, 0), r: 0.5 }, fx: { telegraph: (pos, r, t) => times.push(t) }, chase: () => false });
  g.bossAI(e, 0.01, 2, 4);
  assert.equal(e.state, "melee_wind");
  assert.deepEqual([...times, e.t], Array(3).fill(merchantDemon ? MERCHANT_DEMON.windup.claws : 0.5));
}
assert.ok(MERCHANT_DEMON.windup.claws > 0.5);
// His orbs hit a little softer than other bosses' orbs.
for (const [def, share] of [[MERCHANT_DEMON, MERCHANT_DEMON.orbDamage], [{}, 0.8]]) {
  const shots = [], e = { kind: "boss", def, atk: 10, pos: new THREE.Vector3(), avatar: { attack() {} } };
  const g = Object.assign(Object.create(Game.prototype), { player: { pos: new THREE.Vector3(5, 0, 0) }, fx: { lineTelegraph() {} }, chargeFoe() {}, later: (t, fn) => fn(), spawnProjectile: (o) => shots.push(o.dmg) });
  g.startPattern(e, "volley", 5);
  assert.deepEqual(shots, Array(8).fill(10 * share));
}
assert.ok(MERCHANT_DEMON.orbDamage < 0.8);
// His nova warns long enough for the slowest hero to run clear from claw range, with half a second to react.
for (const [def, wind] of [[MERCHANT_DEMON, MERCHANT_DEMON.windup.nova], [{}, 1.3]]) {
  const times = [], e = { kind: "boss", def, atk: 10, pos: new THREE.Vector3(), avatar: { attack: (kind, t) => times.push(t) } };
  const g = Object.assign(Object.create(Game.prototype), { player: { pos: new THREE.Vector3(5, 0, 0) }, fx: { telegraph: (pos, r, t) => times.push(t) } });
  g.startPattern(e, "nova", 5);
  assert.equal(e.state, "nova_wind");
  assert.deepEqual([...times, e.t], Array(3).fill(wind));
}
const slowest = Math.min(...Object.values(CLASSES).map((c) => c.base.speed));
assert.ok(MERCHANT_DEMON.windup.nova - (7.5 - 2.3) / slowest >= 0.5);
// After his claws he stands still for a moment, then goes back to the chase.
{
  const e = { kind: "boss", merchantDemon: true, def: MERCHANT_DEMON, aggro: true, enraged: true, r: 1.2, atk: 1, pos: new THREE.Vector3(), state: "melee_wind", t: 0 };
  const skin = { m: new THREE.MeshStandardMaterial({ color: 0xffffff }), ei: 1 };
  e.avatar = { materials: [skin], flash() {} };
  const g = Object.assign(Object.create(Game.prototype), { char: {}, player: { pos: new THREE.Vector3(20, 0, 0), r: 0.5 }, fx: { slash() {}, sparks() {} }, hurtAlliesNear() {} });
  assert.equal(g.bossAI(e, 0.1, 20, 4), false);
  assert.equal(e.state, "tired");
  assert.ok(skin.ei < 0.5 && skin.m.color.r < 0.5, "his fire goes dark");
  let still = 0;
  while (e.state === "tired" && still < 10) { assert.equal(g.bossAI(e, 0.1, 20, 4), false); still += 0.1; }
  assert.equal(e.state, "chase");
  assert.ok(skin.ei === 1 && skin.m.color.r === 1, "his fire comes back");
  g.tireDemon(e, 1); g.tireDemon(e, 1); g.relightDemon(e);
  assert.ok(skin.ei === 1 && skin.m.color.r === 1, "resting twice never leaves him dark");
  assert.ok(Math.abs(still - MERCHANT_DEMON.rest.claws) < 0.15, "claw opening lasts as long as it should");
}
game.track = () => {};
game.dropItem = (pos, rarity, item) => drops.push({ pos, item });
game.merchantDemonDefeated(game.boss);
assert.equal(game.bossLocked, false);
assert.equal(game.boss, null);
assert.equal(game.char.run.demonSlain, true, "he stays dead for the run");
assert.ok(codexEntries().boss.some(b => b.id === spawned.id && b.lore && b.tip), "he has a Codex entry");
assert.equal(drops.length, 2);
assert.ok(drops.every(d => d.item.rarity === "mythic"));
assert.notDeepEqual(drops[0].pos, drops[1].pos);
game.floor = 10; game.trader = merchant;
assert.deepEqual([...game.playerTargets()], []);
console.log("Merchant demon and secret doors passed");
