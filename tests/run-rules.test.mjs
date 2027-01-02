// Moments between two screens: taking the stairs, picking a relic, dodging, and who gets the blame.
import assert from "node:assert/strict";
import * as THREE from "three";
import "../src/game/models.js";

globalThis.window = { addEventListener() {} };
globalThis.document = { addEventListener() {} };
const { Game } = await import("../src/game/game.js");
const { Level } = await import("../src/game/world.js");
const { generateFloor, vaultFloors } = await import("../src/world/dungeon.js");
const make = (o) => Object.assign(Object.create(Game.prototype), o);

// Dying or quitting while the screen fades must not put you on the next floor.
for (const [name, during, floors] of [["alive", () => {}, [4]], ["dead", (g) => { g.player.dead = true; }, []], ["quit", (g) => { g.char = null; }, []]]) {
  const went = [];
  const g = make({ floor: 3, map: {}, char: {}, player: { dead: false }, enterFloor: (n) => went.push(n) });
  g.ui = { fade: (mid) => { during(g); mid(); } };
  g.descend();
  assert.deepEqual(went, floors, name);
  assert.equal(g.descending, false, name);
}

// Tapping Descend before the boss's relic shows offers it first, once.
{
  let offers = 0, left = 0;
  const g = make({ relicDue: true, floor: 3, map: {}, char: { relics: [] }, player: { dead: false }, ui: { openRelicPick: () => offers++, fade: () => left++ } });
  g.descend();
  assert.deepEqual([offers, left], [1, 0]);
  g.offerRelic(); // its own timer comes round
  assert.equal(offers, 1);
  g.descend();
  assert.equal(left, 1);
}

// A hook or frost that you dodge does not drag or slow you.
for (const hit of [true, false]) {
  const player = { pos: new THREE.Vector3(4, 0, 0), r: 0.5, hurtT: 9, slowT: 0 };
  const g = make({ char: {}, player, allies: [], time: 0, fx: { ring() {}, beam() {}, sparks() {}, telegraph() {}, magic: { blast() {} } }, ui: { toast() {} },
    level: { move(p, dx, dz) { p.x += dx; p.z += dz; } }, hurtPlayer() { if (hit) player.hurtT = 0; } });
  const foe = (state) => ({ kind: "boss", def: { height: 2 }, aggro: true, enraged: true, r: 1, atk: 1, state, t: 0, cdir: { x: 1, z: 0 }, lines: [0], frost: true, pos: new THREE.Vector3(), avatar: { attack() {} } });
  for (const state of ["nova_wind", "lines_wind"]) { player.slowT = 0; g.bossAI(foe(state), 0.01, 4, 1); assert.equal(player.slowT > 0, hit, state); }
  const e = foe("hook_wind");
  g.bossAI(e, 0.01, 4, 1);
  assert.equal(player.pos.x < 3, hit);
  assert.equal(e.state, hit ? "slam_wind" : "chase");
}

// Closed vaults and sanctums stay off the map; opening them shows them.
{
  let seed = 1, f, map;
  for (; !map?.secret; seed++) { f = [...vaultFloors(seed)][0]; map = f && generateFloor(f, seed, { secret: true }); }
  const lv = Object.assign(Object.create(Level.prototype), { map, crackOpen: true });
  assert.ok(map.secret.tiles.every((i) => lv.isHidden(i)));
  assert.equal(lv.isHidden(map.start.cy * map.w + map.start.cx), false);
  map.secret.open = true;
  assert.ok(map.secret.tiles.every((i) => !lv.isHidden(i)));
  for (map = null, seed = 1; !map?.sanctum; seed++) map = generateFloor(7, seed, { sanctum: true });
  lv.map = map; map.sanctum.outer.open = true;
  assert.ok(map.sanctum.outer.tiles.every((i) => !lv.isHidden(i)) && map.sanctum.inner.tiles.every((i) => lv.isHidden(i)));
}
console.log("run rules tests passed");

// Killing frost: freezes you only if you are still in the ring, and the boots ignore it. Water slows.
{
  const { Hazards } = await import("../src/game/hazards.js");
  for (const [stay, relic, frozen] of [[true, null, true], [false, null, false], [true, "pilgrims_boots", false]]) {
    const player = { pos: new THREE.Vector3(), r: 0.5, avatar: { flash() {} } };
    const game = { player, enemies: [], hasRelic: (id) => id === relic, fx: { telegraph() {}, ring() {}, sparks() {} }, ui: { floater() {} } };
    const hz = Object.assign(Object.create(Hazards.prototype), { game }), tr = { t: 0 };
    hz.update_frost(tr, 0.01, player);
    if (!stay) player.pos.x = 5;
    hz.update_frost(tr, 2, player);
    assert.equal(player.frozenT > 0, frozen, `stay ${stay}, relic ${relic}`);
    player.pos.set(0, 0, 0);
    hz.update_pool({ pos: new THREE.Vector3(), r: 2 }, 0.01, player);
    assert.equal(player.slowT > 0, !relic);
  }
}

// Boss Rush starts you on open floor in the boss's doorway, whatever the layout.
for (let seed = 1; seed <= 300; seed++) for (const n of [1, 7, 16]) {
  const m = generateFloor(n, seed), g = m.gates[m.gates.length >> 1], b = m.bossRoom;
  assert.equal(m.tiles[g.y * m.w + g.x], 1);
  const beside = (g.x >= b.x && g.x < b.x + b.w) || (g.y >= b.y && g.y < b.y + b.h);
  assert.ok(beside, `floor ${n} seed ${seed}: in a corner, not the doorway`);
}
console.log("themed floors and Boss Rush: passed");
