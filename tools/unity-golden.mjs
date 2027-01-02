// What the web version's rules give for fixed seeds. unity/Tests checks that the Unity version gives the same:
//   node tools/unity-golden.mjs > unity/Tests/golden.txt
import { generateFloor, vaultFloors, sanctumFloors } from "../src/world/dungeon.js";
import { planHazards } from "../src/world/hazards-plan.js";
import { CLASS_ORDER, skillTree } from "../src/data/classes.js";
import { makeItem, rarityOdds, upgradeItem, upgradeCost, mobDropChance } from "../src/data/items.js";
import { newCharacter, computeStats, learn, abilityPower, xpToNext } from "../src/game/progression.js";
import { rollCurse, rollTheme, dailySeed } from "../src/game/runmods.js";
import { makeRng } from "../src/game/rng.js";
import { RELIC_IDS } from "../src/data/relics.js";

const n = (v) => +(+v).toFixed(6);
const hash = (s) => { let h = 2166136261; for (const c of s) h = Math.imul(h ^ c.charCodeAt(0), 16777619); return (h >>> 0).toString(); };
for (const floor of [1, 2, 3, 4, 7, 8, 13, 16, 22]) for (let seed = 1; seed <= 40; seed++) {
  const m = generateFloor(floor, seed * 7919 + floor);
  const t = (p) => `${p.x},${p.y}`, rooms = m.rooms.map((r) => `${r.kind}:${r.x},${r.y},${r.w},${r.h}`).join("|");
  const tiles = [...m.tiles].join(""), gates = m.gates.map(t).join(" ");
  const theme = [null, "flooded", "forge"][seed % 3], plan = planHazards(m, floor, seed * 31 + floor, theme);
  const hz = plan.hazards.map((h) => `${h.type.replace("cspikes", "spikes")}:${h.type === "saw" ? `${t(h.from)}>${t(h.to)}:${n(h.speed)}:${n(h.phase)}` : h.type === "arrows" ? `${t(h)}:${h.side}` : h.type === "pool" ? `${t(h)}:${n(h.r)}` : `${(h.tiles || h.vents).map((v) => `${t(v)}@${n(v.phase)}`).join(" ")}:${n(h.period)}`}`).join("|");
  const pz = plan.puzzles.map((p) => `${p.type}:${p.room}:${t(p.chest)}`).join("|");
  console.log(`floor ${floor} ${seed} ${hash(tiles)} ${hash(rooms)} ${hash(gates)} ${m.shrineRoom?.index ?? -1} ${m.crack ? 1 : 0} ${hash(hz)} ${hash(pz)}`);
}
for (const floor of [6, 8, 13, 17, 22]) for (let seed = 1; seed <= 40; seed++) for (const what of ["secret", "sanctum"]) {
  const m = generateFloor(floor, seed * 7919 + floor, { [what]: true }), s = m[what], t = (p) => `${p.x},${p.y}`, ts = (l) => l.map(t).join(" ");
  const way = (a) => `${a.room.x},${a.room.y},${a.room.w},${a.room.h};${ts(a.seal)};${a.side}`;
  const plan = !s ? "none" : what === "secret" ? [way(s), ts(s.dials), s.code, s.clues.map((c) => `${c.dial}${c.kind}${c.ref ?? -1}@${t(c)}${c.sealed ? 1 : 0}`).join(" ")].join("|")
    : [way(s.outer), way(s.inner), ts(s.pillars), s.order, ts(s.plates), s.sequence].join("|");
  console.log(`${what} ${floor} ${seed} ${hash([...m.tiles].join(""))} ${m.shrineRoom?.index ?? -1} ${m.crack ? 1 : 0} ${s ? 1 : 0} ${hash(plan)}`);
}
for (let seed = 1; seed <= 40; seed++) console.log(`hidden ${seed} ${[...vaultFloors(seed * 99991)].slice(0, 6)} ${[...sanctumFloors(seed * 99991)].slice(0, 6)}`);
for (let seed = 1; seed <= 60; seed++) console.log(`run ${seed} ${rollCurse(seed, 7)} ${rollTheme(seed, 7)} ${dailySeed(`2027-01-${seed}`)}`);
const stats = (s) => ["hp", "mp", "atk", "def", "crit", "speed", "lifesteal", "cdr"].map((k) => n(s[k])).join(" ");
for (const c of CLASS_ORDER) {
  for (const slot of ["weapon", "armor", "accessory"]) for (const rarity of ["common", "rare", "epic", "legendary"]) for (let seed = 1; seed <= 5; seed++) {
    const it = makeItem(makeRng(seed * 97), slot, rarity, 3 + seed * 4, c), show = () => Object.entries(it.stats).map(([k, v]) => `${k}=${n(v)}`).join(",");
    const a = `${it.name};${it.value};${it.summon || ""};${it.set || ""};${show()};${upgradeCost(it)}`; upgradeItem(it); upgradeItem(it);
    console.log(`item ${c} ${slot} ${rarity} ${seed} ${a};${show()};${it.value}`);
  }
  const ch = newCharacter(c); console.log(`hero ${c} 1 ${stats(computeStats(ch))}`);
  ch.level = 30; ch.skillPoints = 99; ch.relics = [...RELIC_IDS]; ch.pacts = ["blood", "iron"]; ch.rules = ["glass", "overflow"]; ch.boons = { warden: 2, drake: 1 }; ch.triumph = { id: "fallen", until: 9 }; ch.floor = 8; ch.kindle = { id: "blaze", until: 10 };
  for (const t of skillTree(c)) for (let i = 0; i < t.maxRank; i++) learn(ch, t.id);
  for (const slot of ["weapon", "armor", "accessory"]) ch.equipment[slot] = makeItem(makeRng(5), slot, "epic", 12, c);
  console.log(`hero ${c} 30 ${stats(computeStats(ch))} ${Object.entries(computeStats(ch).talents).map(([k, v]) => `${k}=${n(v)}`).sort().join(",")} ${n(abilityPower(ch, ch.slots[0]).dmgMul)} ${n(abilityPower(ch, ch.slots[0]).cdMul)}`);
}
for (const f of [1, 9, 25]) { for (const s of ["mob", "chest", "mini", "boss"]) { const o = rarityOdds(f, s); console.log(`odds ${f} ${s} ${["common", "rare", "epic", "legendary"].map((r) => n(o[r])).join(" ")}`); } console.log(`misc ${f} ${n(mobDropChance(f))} ${xpToNext(f)}`); }
