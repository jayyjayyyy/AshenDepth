import * as THREE from "three";
import { share } from "./dispose.js";
import { ELEMENTS } from "./magic.js";

let trailGeometry, impactGeometry;
const shapes = new Map();
function shape(key, make) {
  if (!shapes.has(key)) shapes.set(key, share(make()));
  return shapes.get(key);
}

function flameShape() {
  return shape("flame", () => {
    const p = [], indices = [];
    const profile = [[-1.2, 0.01, 0.38], [-0.83, 0.16, 0.24], [-0.5, 0.29, 0.08],
      [-0.1, 0.44, 0], [0.32, 0.43, 0], [0.62, 0.25, 0], [0.75, 0.01, 0]];
    for (const [z, r, bend] of profile) for (let j = 0; j < 8; j++) {
      const a = j * Math.PI / 4;
      p.push(bend + Math.cos(a) * r, Math.sin(a) * r, z);
    }
    for (let i = 0; i < profile.length - 1; i++) for (let j = 0; j < 8; j++) {
      const a = i * 8 + j, b = i * 8 + (j + 1) % 8;
      indices.push(a, b, a + 8, b, b + 8, a + 8);
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute("position", new THREE.Float32BufferAttribute(p, 3)); g.setIndex(indices);
    g.computeVertexNormals(); return g;
  });
}

function lightningShape() {
  return shape("lightning", () => {
    const points = [[0, 0, -1], [0.28, 0.06, -0.4], [-0.22, 0, -0.12],
      [0.2, 0.08, 0.27], [-0.05, 0, 0.5], [0, 0, 0.92]].map(p => new THREE.Vector3(...p));
    const path = new THREE.CurvePath();
    for (let i = 1; i < points.length; i++) path.add(new THREE.LineCurve3(points[i - 1], points[i]));
    return new THREE.TubeGeometry(path, 20, 0.055, 4, false);
  });
}

// Shared solid meshes give each spell a silhouette even without its particles.
function spellMesh(el, size) {
  const palette = ELEMENTS[el];
  if (!palette) return null;
  const root = new THREE.Group(), spin = new THREE.Group(); root.add(spin);
  root.scale.setScalar(Math.max(0.12, size || 0.3) * 1.55);
  const gem = shape("gem", () => new THREE.IcosahedronGeometry(1, 0));
  const orb = shape("orb", () => new THREE.IcosahedronGeometry(1, 1));
  const ring = shape("ring", () => new THREE.TorusGeometry(0.8, 0.075, 5, 24));
  const mats = new Map();
  const part = (geo, color, x, y, z, sx, sy, sz, rx = 0, ry = 0, rz = 0) => {
    if (!mats.has(color)) mats.set(color, new THREE.MeshStandardMaterial({ color, emissive: color, emissiveIntensity: 0.22, roughness: 0.45, flatShading: true }));
    const m = new THREE.Mesh(geo, mats.get(color));
    m.position.set(x, y, z); m.scale.set(sx, sy, sz); m.rotation.set(rx, ry, rz); spin.add(m);
  };
  if (el === "fire") {
    part(flameShape(), palette.mid, 0, 0, 0, 1, 1, 1);
    part(flameShape(), palette.hot, 0, 0, 0.15, 0.65, 0.65, 0.75);
    part(gem, palette.core, 0, 0, 0.49, 0.18, 0.18, 0.28);
    part(flameShape(), palette.mid, 0.3, 0.13, -0.28, 0.27, 0.27, 0.65, 0, 0.15, 0.5);
  } else if (el === "frost") {
    part(gem, palette.hot, 0, 0, 0, 0.45, 0.45, 1.1);
    for (let i = 0; i < 4; i++) {
      const a = i * Math.PI / 2;
      part(gem, palette.mid, Math.cos(a) * 0.4, Math.sin(a) * 0.4, -0.25, 0.18, 0.18, 0.65, 0, 0, a);
    }
  } else if (el === "storm") {
    part(lightningShape(), palette.core, 0, 0, 0, 1, 1, 1);
    part(lightningShape(), palette.mid, 0, 0, 0, 0.85, 0.85, 0.9, 0, 0, Math.PI / 2);
    part(gem, palette.hot, 0, 0, 0.1, 0.25, 0.25, 0.36);
  } else if (el === "holy") {
    part(orb, palette.core, 0, 0, 0, 0.38, 0.38, 0.38);
    part(ring, palette.hot, 0, 0, 0, 0.8, 0.8, 0.8);
    for (let i = 0; i < 8; i++) {
      const a = i * Math.PI / 4;
      part(gem, palette.hot, Math.cos(a) * 0.65, Math.sin(a) * 0.65, 0,
        0.27, 0.09, 0.12, 0, 0, a);
    }
  } else if (el === "arcane") {
    part(orb, palette.mid, 0, 0, 0, 0.48, 0.48, 0.48);
    part(ring, palette.hot, 0, 0, 0, 1, 1, 1, 0.5, 0.25, 0);
    part(ring, palette.core, 0, 0, 0, 0.83, 0.83, 0.83, 1.3, 0.7, 0);
  } else if (el === "death" || el === "venom") {
    part(orb, palette.deep, 0, 0, 0, 0.48, 0.48, 0.48);
    for (let i = 0; i < 6; i++) {
      const a = i * Math.PI / 3;
      part(orb, i % 2 ? palette.mid : palette.hot, Math.cos(a) * 0.46, Math.sin(a) * 0.46,
        Math.sin(a * 2) * 0.25, 0.23, 0.23, 0.32);
    }
  } else {
    part(orb, palette.mid, 0, 0, 0, 0.63, 0.63, 0.72);
    const count = el === "fire" ? 5 : 4;
    for (let i = 0; i < count; i++) {
      const a = i * Math.PI * 2 / count;
      part(gem, i % 2 ? palette.hot : palette.deep, Math.cos(a) * 0.5, Math.sin(a) * 0.5,
        -0.28, 0.2, 0.2, 0.55, 0.15 * Math.sin(a), 0.15 * Math.cos(a), a);
    }
    part(gem, palette.core, 0, 0, 0.52, 0.25, 0.25, 0.32);
  }
  root.spellSpin = spin;
  return root;
}

// A soft, tapered ribbon makes moving effects readable from the overhead camera.
export function trailShape() {
  if (trailGeometry) return trailGeometry;
  const positions = [], colors = [];
  const point = (x, y, z, a) => { positions.push(x, y, z); colors.push(1, 1, 1, a); };
  for (let strand = -1; strand <= 1; strand++) for (let plane = 0; plane < 2; plane++) {
    const edge = (t, side) => {
      const bend = Math.sin(t * Math.PI) * (strand * 0.55 + Math.sin(t * 5 + strand) * 0.15);
      const w = Math.pow(1 - t, 1.3) * (strand ? 0.12 : 0.24) * side;
      return plane ? [bend + strand * 0.18, w, -t] : [bend + w, strand * 0.13, -t];
    };
    for (let i = 0; i < 10; i++) {
      const a = i / 10, b = (i + 1) / 10;
      for (const [t, side] of [[a, -1], [a, 1], [b, -1], [a, 1], [b, 1], [b, -1]]) {
        const [x, y, z] = edge(t, side); point(x, y, z, (1 - t) ** 1.5);
      }
    }
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute("position", new THREE.Float32BufferAttribute(positions, 3));
  g.setAttribute("color", new THREE.Float32BufferAttribute(colors, 4));
  g.computeBoundingSphere();
  return trailGeometry = share(g);
}

export function enemyFlightVisual(core, color, size, dx, dz, el) {
  const group = new THREE.Group();
  const spell = el && spellMesh(el, size);
  if (spell) {
    spell.rotation.y = Math.atan2(dx || 0, dz || 0); group.add(spell); group.spellVisual = spell;
  } else {
    // Non-elemental effects use a solid, faceted light shard.
    if (core.isMesh) {
      core.geometry = shape("gem", () => new THREE.IcosahedronGeometry(1, 0));
      core.scale.multiply(new THREE.Vector3(0.65, 0.65, 1.6));
      core.rotation.y = Math.atan2(dx || 0, dz || 0);
    }
    group.add(core);
  }
  const mat = new THREE.MeshBasicMaterial({ color: color ?? 0xffa36b, vertexColors: true,
    transparent: true, opacity: 0.85, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending });
  const trail = new THREE.Mesh(trailShape(), mat), width = Math.max(0.16, (size || 0.3) * 1.5);
  const length = Math.max(0.65, Math.min(2.2, width * 3.4 + 0.4));
  trail.scale.set(width, width, 0.01); trail.rotation.y = Math.atan2(dx || 0, dz || 0);
  group.add(trail); group.enemyTrail = { mesh: trail, length, age: 0 };
  return group;
}

export function updateEnemyFlight(group, dt, speed) {
  const trail = group?.enemyTrail;
  if (!trail || !Number.isFinite(dt) || !Number.isFinite(speed) || dt <= 0) return;
  trail.age += dt;
  trail.mesh.scale.z = Math.max(0.01, Math.min(trail.length, trail.age * Math.abs(speed)));
  if (group.spellVisual) group.spellVisual.spellSpin.rotation.z += dt * 2.4;
}

// Short floor-level fragments give a landing a clear silhouette at low cost.
function impactShape() {
  if (impactGeometry) return impactGeometry;
  const p = [], c = [];
  const vertex = (x, y, z, a) => { p.push(x, y, z); c.push(1, 1, 1, a); };
  for (let i = 0; i < 14; i++) {
    const a = i * Math.PI * 2 / 14 + Math.sin(i * 4.3) * 0.09;
    const r = 0.65 + (Math.sin(i * 7.1) + 1) * 0.13, w = 0.035 + (i % 3) * 0.012;
    const x = Math.cos(a), z = Math.sin(a);
    vertex(x * 0.24, 0, z * 0.24, 0);
    vertex(x * r - z * w, 0.02, z * r + x * w, 0.75);
    vertex(x * (r + 0.12), 0, z * (r + 0.12), 0);
    vertex(x * 0.24, 0, z * 0.24, 0);
    vertex(x * (r + 0.12), 0, z * (r + 0.12), 0);
    vertex(x * r + z * w, 0.02, z * r - x * w, 0.75);
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute("position", new THREE.Float32BufferAttribute(p, 3));
  g.setAttribute("color", new THREE.Float32BufferAttribute(c, 4));
  g.computeBoundingSphere();
  return impactGeometry = share(g);
}

export function enemyImpactVisual(fx, pos, color, size) {
  const mat = new THREE.MeshBasicMaterial({ color: color ?? 0xeab58b, vertexColors: true, transparent: true,
    opacity: 0.75, depthWrite: false, side: THREE.DoubleSide });
  const mesh = new THREE.Mesh(impactShape(), mat);
  mesh.position.set(pos.x, 0.09, pos.z);
  const radius = Math.max(0.45, Math.min(1.8, (size || 0.3) * 2.5));
  fx.add(mesh, 0.3, (_it, k) => {
    const t = 1 - k, r = radius * (0.35 + t * 0.9);
    mesh.scale.set(r, 1, r); mat.opacity = 0.75 * k * k;
  });
  return mesh;
}

// A single shared mesh of irregular stones adds depth to an enemy ground slam.
function rubbleShape() {
  return shape("rubble", () => {
    const base = new THREE.IcosahedronGeometry(1, 0);
    const source = base.getAttribute("position"), p = [], c = [];
    const colors = [0x69584b, 0x89715a, 0x504942, 0xa18465].map(v => new THREE.Color(v));
    const v = new THREE.Vector3(), q = new THREE.Quaternion(), e = new THREE.Euler();
    for (let i = 0; i < 24; i++) {
      const a = i * 2.39996, r = 0.2 + 0.66 * Math.sqrt((i + 1) / 24);
      const s = 0.035 + 0.055 * (0.5 + 0.5 * Math.sin(i * 8.13));
      const x = Math.cos(a) * r, z = Math.sin(a) * r;
      q.setFromEuler(e.set(i * 1.7, i * 2.3, i * 0.7));
      const col = colors[i % colors.length];
      for (let j = 0; j < source.count; j++) {
        v.fromBufferAttribute(source, j).applyQuaternion(q);
        p.push(x + v.x * s, 0.035 + Math.abs(Math.sin(i * 4.7)) * 0.1 + v.y * s * 1.8, z + v.z * s * 0.8);
        c.push(col.r, col.g, col.b);
      }
    }
    base.dispose();
    const g = new THREE.BufferGeometry();
    g.setAttribute("position", new THREE.Float32BufferAttribute(p, 3));
    g.setAttribute("color", new THREE.Float32BufferAttribute(c, 3));
    g.computeVertexNormals(); g.computeBoundingSphere(); return g;
  });
}

export function enemySlamVisual(fx, pos, radius) {
  const mat = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 1, flatShading: true, transparent: true });
  const mesh = new THREE.Mesh(rubbleShape(), mat);
  mesh.position.set(pos.x, 0.045, pos.z);
  const r = Math.max(0.5, Math.min(8, radius || 3));
  fx.add(mesh, 0.65, (_it, k) => {
    const t = 1 - k, spread = r * (0.55 + t * 0.45);
    mesh.scale.set(spread, r * (0.08 + Math.sin(t * Math.PI) * 0.85), spread);
    mat.opacity = Math.min(1, k * 3);
  });
  return mesh;
}

// Area spells briefly raise solid elemental forms from the point of impact.
function spellEruptionShape(el) {
  return shape(`eruption:${el}`, () => {
    const palette = ELEMENTS[el], positions = [], colors = [];
    const gem = shape("gem", () => new THREE.IcosahedronGeometry(1, 0));
    const ring = shape("ring", () => new THREE.TorusGeometry(0.8, 0.075, 5, 24));
    const v = new THREE.Vector3(), mat = new THREE.Matrix4(), q = new THREE.Quaternion();
    const e = new THREE.Euler(), s = new THREE.Vector3(), p = new THREE.Vector3();
    const append = (geo, color, x, y, z, sx, sy, sz, rx, ry, rz) => {
      const attr = geo.getAttribute("position"), idx = geo.index, col = new THREE.Color(color);
      q.setFromEuler(e.set(rx, ry, rz)); mat.compose(p.set(x, y, z), q, s.set(sx, sy, sz));
      for (let j = 0; j < (idx ? idx.count : attr.count); j++) {
        v.fromBufferAttribute(attr, idx ? idx.getX(j) : j).applyMatrix4(mat);
        positions.push(v.x, v.y, v.z); colors.push(col.r, col.g, col.b);
      }
    };
    append(ring, palette.mid, 0, 0.035, 0, 1, 1, 1, Math.PI / 2, 0, 0);
    for (let i = 0; i < 12; i++) {
      const a = i * Math.PI / 6, r = 0.35 + (i % 3) * 0.2;
      const x = Math.cos(a) * r, z = Math.sin(a) * r;
      const h = 0.18 + 0.16 * (0.5 + 0.5 * Math.sin(i * 5.2));
      if (el === "fire") append(flameShape(), i % 2 ? palette.mid : palette.hot, x, h * 0.45, z,
        0.28, 0.28, h, -Math.PI / 2, a, 0);
      else if (el === "storm") append(lightningShape(), palette.hot, x, h * 0.5, z,
        0.4, 0.4, h * 1.3, -Math.PI / 2, a, 0);
      else append(gem, i % 2 ? palette.mid : palette.hot, x, h * 0.45, z,
        0.075, h, 0.075, Math.sin(a) * 0.35, a, Math.cos(a) * 0.35);
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute("position", new THREE.Float32BufferAttribute(positions, 3));
    g.setAttribute("color", new THREE.Float32BufferAttribute(colors, 3));
    g.computeVertexNormals(); g.computeBoundingSphere(); return g;
  });
}

export function enemySpellBurst(fx, pos, radius, el) {
  if (!ELEMENTS[el]) return null;
  const mat = new THREE.MeshStandardMaterial({ vertexColors: true, flatShading: true, roughness: 0.5,
    emissive: ELEMENTS[el].deep, emissiveIntensity: 0.3, transparent: true });
  const mesh = new THREE.Mesh(spellEruptionShape(el), mat);
  mesh.position.set(pos.x, 0.06, pos.z);
  const r = Math.max(0.5, Math.min(10, radius || 2));
  fx.add(mesh, 0.65, (_it, k) => {
    const t = 1 - k, spread = r * (0.3 + 0.7 * Math.min(1, t * 4));
    mesh.scale.set(spread, r * Math.sin(Math.PI * t) * 0.75 + 0.01, spread);
    mat.opacity = Math.min(1, k * 3);
  });
  return mesh;
}
