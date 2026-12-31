// Painted icons for abilities, potions and gear: one square picture each in public/icons.
import { CLASS_GEAR, itemType } from "../data/items.js";

const pic = (name) => `<img src="icons/${name}.webp" alt="" draggable="false">`;

export const abilityIcon = (id) => pic(id);
export const potionIcon = (kind) => pic(kind === "mp" ? "potion_mp" : "potion_hp");

// A weapon looks like the hero's who carries that type; armor and trinkets have their own.
export function gearIcon(item) {
  if (item.slot !== "weapon") return pic(item.slot === "armor" ? "gear_armor" : "gear_accessory");
  const type = itemType(item), id = Object.keys(CLASS_GEAR).find((c) => CLASS_GEAR[c].weapon.includes(type));
  return pic(`gear_${id || "knight"}`);
}
