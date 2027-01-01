import assert from "node:assert/strict";
import * as THREE from "three";
import { secretDoorFace } from "../src/game/secret-door.js";
import { codexEntries } from "../src/data/codex.js";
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
