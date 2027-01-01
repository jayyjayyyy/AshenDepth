import { makeMythic } from "./items.js";

export const MERCHANT_DEMON = {
  name: "Mordecai, the Ash Demon", model: "imp",
  hp: 850, atk: 21, def: 9, speed: 3.8, radius: 1.2, height: 4.1,
  color: 0xff5830, xp: 300, gold: [400, 500],
  patterns: ["melee", "volley", "melee", "nova", "volley"],
};

export function merchantDemonLevel(characterLevel) {
  return Math.max(1, Math.floor(Number.isFinite(characterLevel) ? characterLevel : 1)) + 5;
}

export function merchantDemonRewards(rng, floor) {
  return [makeMythic(rng, floor), makeMythic(rng, floor)];
}
