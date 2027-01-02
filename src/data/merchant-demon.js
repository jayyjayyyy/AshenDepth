import { makeMythic } from "./items.js";

export const MERCHANT_DEMON = {
  name: "Mordecai, the Ash Demon", model: "imp",
  // Scaled five levels above you, so these sit below the other bosses' numbers. He is still the hardest early fight.
  hp: 560, atk: 15, def: 9, speed: 3.8, radius: 1.2, height: 4.1,
  color: 0xff5830, xp: 300, gold: [400, 500],
  windup: { claws: 0.8, nova: 1.7 }, // seconds of warning; other bosses give 0.5 and 1.3, too short for a Knight to outrun the nova
  orbDamage: 0.7, // share of his attack each orb deals; other bosses deal 0.8
  rest: { claws: 1.6, nova: 2.2 }, // seconds he stands still afterwards
  // Stay out of reach for too long and he leaps at you, then claws. Close fighters never see it.
  // far: how many units away counts; patience: seconds of that before he leaps; radius and damage (share of his attack) of the landing.
  leap: { far: 6, patience: 2.5, radius: 4, damage: 1.2 },
  ward: { far: 6, share: 0.55 }, // while his fire burns, hits from farther away than this deal only this share
  patterns: ["melee", "volley", "melee", "nova", "volley"],
};

export function merchantDemonLevel(characterLevel) {
  return Math.max(1, Math.floor(Number.isFinite(characterLevel) ? characterLevel : 1)) + 5;
}

export function merchantDemonRewards(rng, floor) {
  return [makeMythic(rng, floor), makeMythic(rng, floor)];
}
