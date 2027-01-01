import * as THREE from "three";
import { mergeGeometries } from "three/examples/jsm/utils/BufferGeometryUtils.js";
import { share } from "./dispose.js";
import { trailShape } from "./enemy-vfx.js";

// Arrows and crossbow bolts, built in code. They point along +Z. Looks only: hits use the projectile's own size.
const STYLES = {
  arrow: { length: 1.25, shaft: 0.032, wood: 0x9a6b3c, head: 0xc9d0d8, fletch: 0xe8dcc0 },
  husk: { length: 1.25, shaft: 0.032, wood: 0x6b4a30, head: 0x9a9488, fletch: 0xa8402c },
  heavy: { length: 1.45, shaft: 0.042, wood: 0x6a4526, head: 0xffe2a0, fletch: 0xd8a040 },
  fire: { length: 1.25, shaft: 0.034, wood: 0x5a3420, head: 0xff6a1a, fletch: 0xff9a3a, tip: 1.7 },
  frost: { length: 1.25, shaft: 0.034, wood: 0x7f9fb4, head: 0xa8ecff, fletch: 0xe4f8ff, tip: 1.5 },
  star: { length: 1.35, shaft: 0.034, wood: 0xd8b860, head: 0xfff4b0, fletch: 0xffe27a, tip: 1.3 },
  phantom: { length: 1.25, shaft: 0.032, wood: 0xb8b090, head: 0xf4ecd0, fletch: 0xd8d0b0 },
  bolt: { length: 0.9, shaft: 0.036, wood: 0x6b4a2a, head: 0xb8c0c8, fletch: 0x7fae5a },
};
export const ARROW_STYLES = Object.keys(STYLES);

// Which abilities loose something with a shaft and a point.
const ABILITY_STYLE = {
  arrow_shot: "arrow", multishot: "arrow", grapple_arrow: "arrow", piercing_shot: "heavy",
  explosive_arrow: "fire", frost_arrow: "frost", starfall_barrage: "star", hunters_volley: "bolt",
};
export const arrowStyle = (abilityId) => ABILITY_STYLE[abilityId] || null;

const shapes = new Map();
let material;

export function arrowShape(style) {
  const key = STYLES[style] ? style : "arrow";
  if (shapes.has(key)) return shapes.get(key);
  const s = STYLES[key], half = s.length / 2, parts = [];
  const add = (geo, color) => {
    const g = geo.index ? geo.toNonIndexed() : geo;
    if (g !== geo) geo.dispose();
    g.deleteAttribute("uv");
    const c = new THREE.Color(color), n = g.getAttribute("position").count, col = new Float32Array(n * 3);
    for (let i = 0; i < n; i++) c.toArray(col, i * 3);
    g.setAttribute("color", new THREE.BufferAttribute(col, 3));
    parts.push(g);
  };
  const shaft = new THREE.CylinderGeometry(s.shaft, s.shaft, s.length - 0.2, 6);
  shaft.rotateX(Math.PI / 2); shaft.translate(0, 0, -0.1); add(shaft, s.wood);
  // A flat, four-sided broadhead.
  const head = new THREE.ConeGeometry(s.shaft * 3.4, 0.3, 4);
  head.rotateX(Math.PI / 2); head.scale(1, 0.55, 1); head.translate(0, 0, half - 0.15);
  add(head, new THREE.Color(s.head).multiplyScalar(s.tip || 1));
  // Three swept feathers around the tail.
  for (let i = 0; i < 3; i++) {
    const h = s.shaft + 0.1, z0 = -half, g = new THREE.BufferGeometry();
    g.setAttribute("position", new THREE.Float32BufferAttribute([
      0, 0, z0 + 0.34, 0, h, z0 + 0.14, 0, h, z0 - 0.04,
      0, 0, z0 + 0.34, 0, h, z0 - 0.04, 0, 0, z0 + 0.04], 3));
    g.rotateZ(i * Math.PI * 2 / 3); g.computeVertexNormals(); add(g, s.fletch);
  }
  const merged = mergeGeometries(parts);
  for (const p of parts) p.dispose();
  merged.computeBoundingSphere();
  shapes.set(key, share(merged));
  return merged;
}

// One material for every arrow. The faint glow keeps them readable on pitch dark floors.
function arrowMaterial() {
  return material ||= share(new THREE.MeshStandardMaterial({ vertexColors: true, flatShading: true,
    side: THREE.DoubleSide, roughness: 0.6, metalness: 0.1, emissive: 0x4a3c2c }));
}

const arrowMesh = (style) => new THREE.Mesh(arrowShape(style), arrowMaterial());

// An arrow in flight with a thin streak behind it. updateEnemyFlight() grows the streak as it travels.
export function arrowVisual(style, color, size, dx, dz) {
  const group = new THREE.Group(), yaw = Math.atan2(dx || 0, dz || 0);
  const arrow = arrowMesh(style);
  arrow.rotation.y = yaw; arrow.scale.setScalar(Math.max(1, Math.min(1.35, (size || 0.22) / 0.25)));
  const trail = new THREE.Mesh(trailShape(), new THREE.MeshBasicMaterial({ color: color ?? 0xf2e3b5, vertexColors: true,
    transparent: true, opacity: 0.4, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending }));
  trail.scale.set(0.16, 0.16, 0.01); trail.rotation.y = yaw;
  group.add(arrow, trail);
  group.arrow = arrow; group.enemyTrail = { mesh: trail, length: 1.5, age: 0 };
  return group;
}

// One wave of Rain of Arrows: they drop in at a slant, stick in the floor, then sink away.
export function arrowRain(fx, pos, radius, count = 9) {
  const group = new THREE.Group(), fall = 0.22, life = 0.75, lean = 0.28;
  group.position.set(pos.x, 0, pos.z);
  const drops = Array.from({ length: count }, (_, i) => {
    const a = Math.random() * Math.PI * 2, r = Math.sqrt((i + Math.random()) / count) * radius * 0.92;
    const mesh = arrowMesh("arrow");
    mesh.rotation.x = Math.PI / 2 + lean;
    group.add(mesh);
    return { mesh, x: Math.cos(a) * r, z: Math.sin(a) * r, late: Math.random() * 0.08 };
  });
  const paint = (age) => {
    for (const d of drops) {
      const up = Math.max(0, 1 - Math.max(0, age - d.late) / fall) * 7;
      const sink = Math.max(0, age - 0.55) * 4;
      d.mesh.position.set(d.x, 0.42 + up - sink, d.z + up * Math.tan(lean));
    }
  };
  paint(0);
  fx.add(group, life, (_it, k) => paint((1 - k) * life));
  return group;
}
