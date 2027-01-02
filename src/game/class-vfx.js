import * as THREE from "three";
import { CLASSES } from "../data/classes.js";
import { share } from "./dispose.js";

const shapes = new Map();
const TAU = Math.PI * 2;

export function effectSeed(id) {
  let h = 2166136261;
  for (const c of String(id)) h = Math.imul(h ^ c.charCodeAt(0), 16777619);
  return h >>> 0;
}

// Thin, unlit ribbons form each class's visual signature. Geometry is reused across casts.
export function classGlyph(classId, variation = 0) {
  const key = `${classId}:${variation % 4}`;
  if (shapes.has(key)) return shapes.get(key);
  const vertices = [], phase = (variation % 4) * 0.12;
  const stroke = (points, width = 0.035) => {
    for (let i = 1; i < points.length; i++) {
      const a = points[i - 1], b = points[i], dx = b[0] - a[0], dz = b[2] - a[2];
      const length = Math.hypot(dx, dz) || 1;
      const x = -dz / length * width / 2, z = dx / length * width / 2;
      const p = [a[0] + x, a[1], a[2] + z], q = [a[0] - x, a[1], a[2] - z];
      const r = [b[0] + x, b[1], b[2] + z], s = [b[0] - x, b[1], b[2] - z];
      vertices.push(...p, ...q, ...r, ...q, ...s, ...r);
    }
  };
  const curve = (fn, n = 24, width) => stroke(Array.from({ length: n + 1 }, (_, i) => fn(i / n)), width);
  const circle = (r, y, n = 48, offset = 0) => curve(t => [Math.cos(t * TAU + offset) * r, y, Math.sin(t * TAU + offset) * r], n);
  const polygon = (r, n, y, offset = 0) => curve(t => [Math.cos(t * TAU + offset) * r, y, Math.sin(t * TAU + offset) * r], n);
  switch (classId) {
    case "samurai":
      for (let j = 0; j < 3; j++) curve(t => {
        const a = -1.8 + t * 3.4 + j * 0.13, r = 0.65 + j * 0.15;
        return [Math.cos(a) * r, 0.05 + Math.sin(t * Math.PI) * (0.15 + j * 0.06), Math.sin(a) * r];
      }, 32, 0.04);
      break;
    case "mage":
      polygon(0.95, 6, 0.05, phase); polygon(0.55, 3, 0.07, phase); polygon(0.55, 3, 0.07, phase + Math.PI);
      break;
    case "knight":
      polygon(0.98, 8, 0.04, phase); polygon(0.72, 4, 0.06, phase + Math.PI / 4);
      for (let j = 0; j < 4; j++) curve(t => {
        const a = j * Math.PI / 2 + t * 0.35; return [Math.cos(a) * 0.85, 0.05 + t * 0.12, Math.sin(a) * 0.85];
      }, 5, 0.07);
      break;
    case "deathknight":
      for (let j = 0; j < 3; j++) curve(t => {
        const a = t * TAU * 0.72 + j * TAU / 3 + phase, r = 0.2 + t * 0.8;
        return [Math.cos(a) * r, 0.04 + (1 - t) * 0.32, Math.sin(a) * r];
      }, 28, 0.045);
      break;
    case "necromancer":
      polygon(0.95, 5, 0.05, phase);
      for (let j = 0; j < 5; j++) { const a = j * TAU / 5 + phase, b = a + TAU * 0.4; stroke([[Math.cos(a) * 0.95, 0.05, Math.sin(a) * 0.95], [Math.cos(b) * 0.95, 0.05, Math.sin(b) * 0.95]]); }
      break;
    case "archer":
      for (let j = -2; j <= 2; j++) curve(t => {
        const z = (t - 0.5) * 1.85;
        return [j * 0.24 + Math.sin(t * Math.PI * 1.5 + j * 0.4 + phase) * 0.17, 0.06 + Math.sin(t * Math.PI) * 0.16, z];
      }, 24, 0.04);
      break;
    case "jester":
      for (let j = 0; j < 4; j++) curve(t => {
        const a = j * Math.PI / 2 + phase, r = 0.54 + Math.sin(t * Math.PI) * 0.4, b = a + Math.sin(t * TAU) * 0.22;
        return [Math.cos(b) * r, 0.06 + Math.sin(t * Math.PI) * 0.18, Math.sin(b) * r];
      }, 16, 0.05);
      polygon(0.4, 4, 0.06, phase);
      break;
    case "ranger":
      for (let j = 0; j < 4; j++) curve(t => {
        const a = j * TAU / 4 + phase, r = 0.12 + Math.sin(t * Math.PI) * 0.84, b = a + Math.sin(t * TAU) * 0.22;
        return [Math.cos(b) * r, 0.05 + Math.sin(t * Math.PI) * 0.22, Math.sin(b) * r];
      }, 22, 0.045);
      break;
    default: circle(0.9, 0.05);
  }
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute("position", new THREE.Float32BufferAttribute(vertices, 3));
  geometry.computeBoundingSphere();
  shapes.set(key, share(geometry));
  return geometry;
}

// This is presentation only. Hit timing and game rules stay with the existing ability system.
export function emitClassCast(fx, { classId, abilityId, origin, direction, wind = 0.2, big = false }) {
  const hero = CLASSES[classId];
  if (!hero) return;
  const seed = effectSeed(abilityId), geometry = classGlyph(classId, seed % 4);
  const group = new THREE.Group();
  const material = (color, opacity) => new THREE.MeshBasicMaterial({ color, opacity, transparent: true,
    depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending });
  const base = new THREE.Mesh(geometry, material(hero.accent, 0.8));
  group.add(base);
  let upper;
  if (fx.magic?.scale !== 0.45) {
    upper = new THREE.Mesh(geometry, material(hero.color, 0.45));
    upper.rotation.x = 0.22; group.add(upper);
  }
  const yaw = Math.atan2(direction.x, direction.z), life = Math.max(0.38, Math.min(1, wind + 0.42));
  const size = big ? 1.65 : 1.1, turn = (seed & 4 ? 1 : -1) * (0.4 + (seed % 7) * 0.08);
  const paint = k => {
    const t = 1 - k, fade = Math.min(1, k * 3), grow = size * (0.55 + t * 0.75);
    group.position.set(origin.x, 0.12, origin.z); group.rotation.y = yaw;
    base.scale.setScalar(grow); base.rotation.y = (seed % 100) * 0.01 + turn * t;
    base.material.opacity = 0.8 * fade;
    if (upper) {
      upper.position.set(0, 0.1 + t * 0.42, 0.08 + t * 0.2);
      upper.scale.setScalar(grow * 0.64); upper.rotation.y = -turn * t;
      upper.material.opacity = 0.45 * fade;
    }
  };
  paint(1);
  fx.add(group, life, (_item, k) => paint(k));
  return group;
}

// Decorate the existing visual path with a class glyph. The path and collisions are unchanged.
export function flightGlyph(classId, abilityId, color, size) {
  const hero = CLASSES[classId];
  if (!hero) return null;
  const seed = effectSeed(abilityId), group = new THREE.Group();
  const mat = new THREE.MeshBasicMaterial({ color: color ?? hero.accent, transparent: true, opacity: 0.9,
    depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending });
  const glyph = new THREE.Mesh(classGlyph(classId, seed % 4), mat);
  glyph.scale.setScalar(Math.max(0.25, (size || 0.3) * 1.8));
  group.add(glyph); group.userData.spin = (seed & 1 ? 1 : -1) * 5; group.userData.age = 0;
  return group;
}

export function updateFlightGlyph(group, dt, dx, dz) {
  if (!group?.userData?.spin) return;
  group.userData.age += dt;
  group.rotation.y = Math.atan2(dx, dz);
  const glyph = group.children[0];
  glyph.rotation.x = 0.55 + Math.sin(group.userData.age * 8) * 0.12;
  glyph.rotation.y = group.userData.age * group.userData.spin;
}
