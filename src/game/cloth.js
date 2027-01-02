// Cloth on characters: capes, robes, loincloths, torn hems and wide sleeves.
//
// Lacquered plates (the Samurai) and rock aren't cloth, so those characters aren't listed.
//
// The models are single solid meshes, so nothing in the files says which part is cloth.
// rigCloth() works it out once per file: whatever hangs clear of the body, inside the region
// listed for that character below. That part is re-weighted onto a small grid of extra bones.
// ClothSim then moves the grid as real cloth: points with momentum (Verlet), links that can
// fold but not stretch, drag against the air, and the legs, body and floor to rest on.
// The graphics chip bends the mesh with the bones, so a character costs a few dozen points.
import * as THREE from "three";
import { advancePhysics, PHYSICS_STEP as STEP } from "./physics.js";

// Sizes are shares of the character's height.
//   top     where the cloth is pinned: a cape hangs from here down the back
//   leg     how far from the leg bones the leg itself reaches (armour is thicker)
//   back    how far behind the spine a cape starts; leave out when there's no cape
//   apron   with a cape: half the width of the cloth hanging in front; leave out when there's none
//   robe    the cape closes round the front, so its sides are cloth too
//   sleeve  how far from the forearm the arm itself reaches; leave out for tight sleeves
//   hem     nothing below this is cloth (boots, a tail)
//   front   in front of the body, nothing above this is cloth (a belly)
//   out     nothing further than this from the middle is cloth (a bow, a scabbard)
//   stiff   how firmly it holds its shape: heavy hide 2, thin silk 0.7
export const CLOTH = {
  player_mage: { top: 0.5, leg: 0.05, sleeve: 0.035, stiff: 1.2 },
  player_knight: { top: 0.76, hem: 0.05, leg: 0.07, back: 0.07 },
  player_archer: { top: 0.74, apron: 0.07, hem: 0.05, leg: 0.065, back: 0.07 },
  player_ranger: { top: 0.7, hem: 0.05, leg: 0.065, back: 0.07, stiff: 1.2 },
  player_deathknight: { top: 0.76, apron: 0.06, hem: 0.05, leg: 0.075, back: 0.07 },
  player_necromancer: { top: 0.5, leg: 0.05, sleeve: 0.035, stiff: 1.2 },
  archer: { top: 0.74, apron: 0.08, hem: 0.05, leg: 0.06, back: 0.07, out: 0.17 },
  lich: { top: 0.5, leg: 0.05, sleeve: 0.045, stiff: 1.2 },
  goblin: { top: 0.48, leg: 0.065, hem: 0.24, stiff: 1.3 },
  ogre: { top: 0.48, leg: 0.085, hem: 0.24, out: 0.13, stiff: 1.6 },
  skeleton: { top: 0.54, leg: 0.05, hem: 0.26 },
  ghoul: { top: 0.5, leg: 0.065, hem: 0.26, stiff: 1.4 },
  zombie: { top: 0.5, leg: 0.065, hem: 0.26, stiff: 1.4 },
  sentinel: { top: 0.44, leg: 0.1, hem: 0.18, out: 0.09, stiff: 1.5 },
  trader: { top: 0.5, leg: 0.06, sleeve: 0.045, hem: 0.1, stiff: 1.4 },
  boss_emberking: { top: 0.74, hem: 0.05, leg: 0.075, back: 0.08 },
  boss_fallen: { top: 0.76, apron: 0.06, hem: 0.05, leg: 0.075, back: 0.07 },
  boss_gaoler: { top: 0.48, leg: 0.068, hem: 0.2, stiff: 2 },
  boss_goblinking: { top: 0.72, apron: 0.12, hem: 0.05, leg: 0.085, back: 0.1, stiff: 1.2 },
  boss_hierophant: { top: 0.5, leg: 0.05, sleeve: 0.04, stiff: 1.2 },
  boss_lichlord: { top: 0.5, leg: 0.05, sleeve: 0.04 },
  boss_plaguemother: { top: 0.72, robe: true, front: 0.4, leg: 0.055, back: 0.07, sleeve: 0.04, stiff: 1.2 },
  boss_revenant: { top: 0.74, apron: 0.06, hem: 0.05, leg: 0.075, back: 0.07 },
  boss_warden: { top: 0.48, leg: 0.1, hem: 0.1, stiff: 1.5 },
  miniboss_brute: { top: 0.5, leg: 0.065, hem: 0.2, out: 0.12, stiff: 1.3 },
  miniboss_warchief: { top: 0.74, apron: 0.07, hem: 0.05, leg: 0.08, back: 0.07 },
  stalker: { top: 0.5, leg: 0.07, hem: 0.15, out: 0.2 },
};

export const PREFIX = "cloth_";
const COLS = 12, ROWS = 4, SCOLS = 3, SROWS = 3; // round the body, down it; along a forearm, down it
const TAU = Math.PI * 2;
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
const lerp = (a, b, t) => a + (b - a) * t;
const smooth = (k) => { k = clamp(k, 0, 1); return k * k * (3 - 2 * k); };
const _m = new THREE.Matrix4(), _m2 = new THREE.Matrix4(), _v = new THREE.Vector3(), _a = new THREE.Vector3(), _b = new THREE.Vector3();
const _g = new THREE.Vector3(), _q = new THREE.Quaternion(), _x = new THREE.Vector3(), _y = new THREE.Vector3(), _z = new THREE.Vector3(), _inv = new THREE.Matrix4();

// Distance from a point to the line a-b. seg.t is how far along the nearest spot is.
function distSeg(x, y, z, s) {
  const dx = s.b.x - s.a.x, dy = s.b.y - s.a.y, dz = s.b.z - s.a.z;
  const t = clamp(((x - s.a.x) * dx + (y - s.a.y) * dy + (z - s.a.z) * dz) / (dx * dx + dy * dy + dz * dz || 1), 0, 1);
  s.t = t;
  return Math.hypot(x - s.a.x - dx * t, y - s.a.y - dy * t, z - s.a.z - dz * t);
}

// Under a cape the leg is a surface of its own, with a gap before the cloth. Look outwards from
// the bone in every direction: the skin is whatever comes first, up to that gap.
const RINGS = 10, SIDES = 12;
function legSurface(mesh, toModel, X, legs, H, waist) {
  const nrm = mesh.geometry.attributes.normal, near = new Map(), outer = new Map();
  const cell = (s, x, y, z) => {
    const px = s.a.x + (s.b.x - s.a.x) * s.t, pz = s.a.z + (s.b.z - s.a.z) * s.t;
    return [Math.min(RINGS - 1, Math.floor(s.t * RINGS)), Math.floor(((Math.atan2(x - px, z - pz) / TAU + 1) % 1) * SIDES) % SIDES];
  };
  for (const s of legs) { near.set(s, Array.from({ length: RINGS * SIDES }, () => [])); outer.set(s, new Float32Array(RINGS * SIDES)); }
  for (let i = 0; i < X.length / 3; i++) {
    const x = X[i * 3], y = X[i * 3 + 1], z = X[i * 3 + 2];
    if (y > waist) continue;
    for (const s of legs) {
      if (y > Math.max(s.a.y, s.b.y) + 0.35 * H || y < Math.min(s.a.y, s.b.y) - 0.35 * H) continue;
      const d = distSeg(x, y, z, s);
      if (d > 0.35 * H) continue;
      const px = s.a.x + (s.b.x - s.a.x) * s.t, py = s.a.y + (s.b.y - s.a.y) * s.t, pz = s.a.z + (s.b.z - s.a.z) * s.t;
      if (nrm) { _v.fromBufferAttribute(nrm, i).transformDirection(toModel); if (_v.x * (x - px) + _v.y * (y - py) + _v.z * (z - pz) < 0.25 * d) continue; } // the inside of the cape
      const [r, a] = cell(s, x, y, z), i2 = r * SIDES + a, O = outer.get(s);
      if (d > O[i2]) O[i2] = d;
      if (d < 0.16 * H) near.get(s)[i2].push(d);
    }
  }
  const skin = new Map();
  for (const [s, bins] of near) {
    const R = bins.map((b) => {
      if (!b.length) return 0;
      b.sort((p, q) => p - q);
      let e = b[0];
      for (const d of b) { if (d - e > 0.014 * H) break; e = d; }
      return Math.min(e, 0.12 * H);
    });
    // A direction with nothing in it borrows from the ones beside it.
    skin.set(s, R.map((v, i) => { const r = i - (i % SIDES), a = i % SIDES; return Math.max(v, 0.8 * R[r + ((a + 1) % SIDES)], 0.8 * R[r + ((a + SIDES - 1) % SIDES)]); }));
  }
  return {
    skin: (s, x, y, z) => { const [r, a] = cell(s, x, y, z); return skin.get(s)[r * SIDES + a] + 0.004 * H; },
    // Is this the outermost layer here? Then it can be a cape lying on the leg, never the leg under one.
    outside: (s, x, y, z) => { const d = distSeg(x, y, z, s), [r, a] = cell(s, x, y, z); return d > outer.get(s)[r * SIDES + a] - 0.015 * H; },
  };
}

// Once per model file, before anything clones it. Returns the cloth's description or null.
export function rigCloth(gltf, key) {
  if (gltf.userData.cloth !== undefined) return gltf.userData.cloth;
  gltf.userData.cloth = null;
  const spec = CLOTH[key];
  if (!spec) return null;
  let mesh = null;
  gltf.scene.updateMatrixWorld(true);
  gltf.scene.traverse((o) => { if (o.isSkinnedMesh && !mesh) mesh = o; });
  if (!mesh) return null;
  const old = mesh.skeleton, bone = (n) => old.bones.findIndex((b) => b.name === n);
  const need = ["Hips", "neck", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot", "LeftToeBase", "RightToeBase", "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand"];
  if (need.some((n) => bone(n) < 0)) return null;

  // Everything is measured in the model's own upright space: metres, +Y up, facing +Z.
  const hips = bone("Hips");
  const M = new THREE.Matrix4().multiplyMatrices(old.bones[hips].matrixWorld, old.boneInverses[hips]);
  const Mi = M.clone().invert();
  const at = (n) => new THREE.Vector3().setFromMatrixPosition(_m.multiplyMatrices(M, _m2.copy(old.boneInverses[bone(n)]).invert()));
  const J = {};
  for (const n of need) J[n] = at(n);
  const P = mesh.geometry.attributes.position, N = P.count, X = new Float32Array(N * 3);
  _m.multiplyMatrices(M, mesh.bindMatrix);
  let lo = 1e9, hi = -1e9;
  for (let i = 0; i < N; i++) {
    _v.fromBufferAttribute(P, i).applyMatrix4(_m).toArray(X, i * 3);
    if (_v.y < lo) lo = _v.y;
    if (_v.y > hi) hi = _v.y;
  }
  const H = hi - lo, yOf = (k) => lo + k * H;

  // The body, as lines with a thickness.
  const legs = [], arms = [];
  for (const s of ["Left", "Right"]) {
    const toe = J[`${s}Foot`].clone(); toe.y = lo + 0.03 * H; toe.z += 0.09 * H;
    legs.push({ a: J[`${s}UpLeg`], b: J[`${s}Leg`], bone: `${s}UpLeg`, to: `${s}Leg` }, { a: J[`${s}Leg`], b: J[`${s}Foot`], bone: `${s}Leg`, to: `${s}Foot` }, { a: J[`${s}Foot`], b: toe, bone: `${s}Foot`, to: `${s}ToeBase` });
    arms.push({ a: J[`${s}Arm`], b: J[`${s}ForeArm`] }, { a: J[`${s}ForeArm`], b: J[`${s}Hand`], fore: s }, { a: J[`${s}Hand`], b: J[`${s}Hand`].clone().multiplyScalar(2).sub(J[`${s}ForeArm`]).lerp(J[`${s}Hand`], 0.5), hand: true });
  }
  const mid = { x: J.Hips.x, z: J.Hips.z };
  const top = yOf(spec.top), waist = Math.min(top, J.Hips.y + 0.03 * H), hem = yOf(spec.hem ?? 0.02), legR = spec.leg * H, back = spec.back ? spec.back * H : 0, out = (spec.out ?? 9) * H, sleeve = spec.sleeve ? spec.sleeve * H : 0;

  // How sure we are that each point is cloth (0..1): 0 main panel, 1 left sleeve, 2 right sleeve.
  const K = [new Float32Array(N), sleeve ? new Float32Array(N) : null, sleeve ? new Float32Array(N) : null];
  const soft = 0.018 * H, front = yOf(spec.front ?? 1);
  // Whatever the hands carry is not cloth: a bow or staff that is part of the model.
  const SI = mesh.geometry.attributes.skinIndex, SW = mesh.geometry.attributes.skinWeight, grip = new Set([bone("LeftHand"), bone("RightHand")]);
  const held = (i) => { let w = 0; for (let j = 0; j < 4; j++) if (grip.has(SI.getComponent(i, j))) w += SW.getComponent(i, j); return w; };
  const may = new Uint8Array(N); // could be cape, judging by where it is
  const cape = back && !spec.robe;
  const skinOf = cape ? legSurface(mesh, _m, X, legs, H, waist) : null;
  for (let i = 0; i < N; i++) {
    const x = X[i * 3], y = X[i * 3 + 1], z = X[i * 3 + 2];
    let dl = 1e9, leg = null, dn = 1e9, da = 1e9, arm = null, at2 = 0;
    for (const s of legs) {
      const d = distSeg(x, y, z, s);
      if (d < dn) { dn = d; leg = s; }
      dl = Math.min(dl, skinOf ? d - skinOf.skin(s, x, y, z) + legR : d); // measured, where we can
    }
    for (const s of arms) { const d = distSeg(x, y, z, s); if (d < da) { da = d; arm = s; at2 = s.t; } }
    const dx = x - mid.x, dz = z - mid.z, r = Math.hypot(dx, dz);
    if (sleeve && arm.fore && da < dl && da < r * 0.8) {
      const line = arm.a.y + (arm.b.y - arm.a.y) * at2;
      if (y < line) K[arm.fore === "Left" ? 1 : 2][i] = smooth((da - sleeve) / soft) * smooth((at2 + 0.05) / 0.2);
      continue;
    }
    if (y > top || y < hem || r > out || (dz > 0 && y > front) || held(i) > 0.4) continue;
    // Under a cape, whatever sits between back and front is the legs themselves.
    if (cape && y < waist && dz > -0.35 * back && !(spec.apron && dz > 0.025 * H && Math.abs(dx) < spec.apron * H)) continue;
    if (da < 0.05 * H && r > 0.12 * H && !(back && dz < -back)) continue; // a hand or wrist
    if (arm.hand && da < 0.07 * H) continue;
    may[i] = y >= waist ? (dz < -0.35 * back ? 1 : 0) : !skinOf || skinOf.outside(leg, x, y, z) ? 1 : 0;
    if (y < waist) K[0][i] = smooth((dl - legR) / soft) * smooth((waist - y) / (0.05 * H) + (back && dz < 0 ? 1 : 0));
    if (back && y >= waist - 0.06 * H) {
      // Behind the spine. Higher up only the back itself; lower down it reaches round the sides.
      const k = smooth((-dz - back * clamp(0.35 + (y - waist) / (top - waist) * 0.65, 0.35, 1)) / soft) * smooth((top - y) / (0.06 * H) + 0.2);
      K[0][i] = y < waist ? Math.max(K[0][i], k * smooth((dl - legR) / soft)) : k;
    }
  }

  // Blend over the surface so cloth and body meet gently. Points sharing a spot count as one.
  const weld = new Int32Array(N), seen = new Map(), q = 4096 / H, at0 = (v) => Math.round(v * q) + 32768;
  for (let i = 0; i < N; i++) {
    const h = (at0(X[i * 3]) * 65536 + at0(X[i * 3 + 1] - lo)) * 65536 + at0(X[i * 3 + 2]); // fits a double exactly
    const w = seen.get(h);
    if (w === undefined) { seen.set(h, i); weld[i] = i; } else weld[i] = w;
  }
  const I = mesh.geometry.index?.array, T = I ? I.length : N, tri = new Int32Array(T);
  for (let i = 0; i < T; i++) tri[i] = weld[I ? I[i] : i];
  const id = (i) => tri[i];
  // Only the triangles that could matter: this runs while a floor is loading.
  const pick = (ok) => { const out = []; for (let t = 0; t < T; t += 3) if (ok(tri[t], tri[t + 1], tri[t + 2])) out.push(t); return Int32Array.from(out); };
  for (const k of K) {
    if (!k) continue;
    for (let i = 0; i < N; i++) if (weld[i] !== i) { k[weld[i]] = Math.max(k[weld[i]], k[i]); may[weld[i]] |= may[i]; }
    if (cape && k === K[0]) for (let i = 0; i < N; i++) if (k[i] > 0.9) may[i] = 1;
    // Where a cape lies against the body it can be mistaken for body. Fill such patches in along
    // the cape's own surface: spread, then shrink back by as much.
    if (cape && k === K[0]) { const was = k.slice(), sheet = pick((a, b, c) => may[a] && may[b] && may[c]); for (let pass = 0; pass < 24; pass++) {
      const grow = pass < 12, n = k.slice();
      for (const t of sheet) {
        const a = id(t), b = id(t + 1), c = id(t + 2), m = grow ? Math.max(k[a], k[b], k[c]) : Math.min(k[a], k[b], k[c]);
        if (grow) { if (m > n[a] && may[a]) n[a] = m; if (m > n[b] && may[b]) n[b] = m; if (m > n[c] && may[c]) n[c] = m; }
        else { if (m < n[a]) n[a] = m; if (m < n[b]) n[b] = m; if (m < n[c]) n[c] = m; }
      }
      k.set(n);
    }
    for (let i = 0; i < N; i++) if (was[i] > k[i]) k[i] = was[i]; } // never less than was already found
    const near = pick((a, b, c) => k[a] || k[b] || k[c] || X[a * 3 + 1] < top + 0.02 * H);
    for (let pass = 0; pass < 4; pass++) {
      const sum = new Float32Array(N), n = new Float32Array(N);
      for (const t of near) {
        const a = id(t), b = id(t + 1), c = id(t + 2);
        sum[a] += k[b] + k[c]; sum[b] += k[a] + k[c]; sum[c] += k[a] + k[b];
        n[a] += 2; n[b] += 2; n[c] += 2;
      }
      for (let i = 0; i < N; i++) if (n[i]) k[i] = k[i] * 0.4 + (sum[i] / n[i]) * 0.6;
    }
    for (let i = 0; i < N; i++) k[i] = k[weld[i]];
  }

  const bones = old.bones.slice(), inverses = old.boneInverses.map((m) => m.clone());
  const panels = [];
  const addPanel = (tag, k, cols, rows, loop, uv, anchorOf) => {
    // Average the cloth into grid cells to find where each grid point rests.
    const U = new Float32Array(N), V = new Float32Array(N), hi2 = new Float32Array(cols).fill(-1e9), lo2 = new Float32Array(cols).fill(1e9), cnt = new Float32Array(cols);
    for (let i = 0; i < N; i++) {
      if (k[i] < 0.35) continue;
      const [u, y] = uv(i); U[i] = u; V[i] = y;
      for (const c0 of [Math.floor(u), Math.floor(u) + 1]) {
        const c = loop ? (c0 + cols) % cols : clamp(c0, 0, cols - 1);
        if (Math.abs(u - c0) > 0.75) continue;
        cnt[c]++; if (y > hi2[c]) hi2[c] = y; if (y < lo2[c]) lo2[c] = y;
      }
    }
    const on = [...cnt].map((n, c) => n > 6 && hi2[c] - lo2[c] > 0.05 * H);
    if (!on.some(Boolean)) return;
    const rest = new Float32Array(cols * rows * 3), wsum = new Float32Array(cols * rows);
    for (let i = 0; i < N; i++) {
      if (k[i] < 0.35) continue;
      for (let c = 0; c < cols; c++) {
        if (!on[c]) continue;
        let du = Math.abs(U[i] - c); if (loop) du = Math.min(du, cols - du);
        if (du > 0.8) continue;
        const v = ((hi2[c] - V[i]) / (hi2[c] - lo2[c])) * (rows - 1);
        for (let r = Math.max(0, Math.floor(v)); r <= Math.min(rows - 1, Math.ceil(v)); r++) {
          const w = Math.exp(-du * du * 6 - (v - r) * (v - r) * 8) * k[i], j = c * rows + r;
          rest[j * 3] += X[i * 3] * w; rest[j * 3 + 1] += X[i * 3 + 1] * w; rest[j * 3 + 2] += X[i * 3 + 2] * w; wsum[j] += w;
        }
      }
    }
    for (let c = 0; c < cols; c++) for (let r = 0; r < rows; r++) {
      const j = c * rows + r;
      if (!on[c]) continue;
      if (wsum[j] > 1e-6) { rest[j * 3] /= wsum[j]; rest[j * 3 + 2] /= wsum[j]; }
      else if (r) { rest[j * 3] = rest[j * 3 - 3]; rest[j * 3 + 2] = rest[j * 3 - 1]; }
      rest[j * 3 + 1] = hi2[c] - ((hi2[c] - lo2[c]) * r) / (rows - 1);
    }
    // One extra bone per grid point, hanging off the body part that carries that column.
    const anchors = [], local = new Float32Array(cols * rows * 3), slot = new Int32Array(cols * rows).fill(-1);
    for (let c = 0; c < cols; c++) {
      const an = on[c] ? anchorOf(hi2[c]) : -1; anchors.push(an < 0 ? null : old.bones[an].name);
      if (an < 0) continue;
      for (let r = 0; r < rows; r++) {
        const j = c * rows + r, b = new THREE.Bone();
        _v.fromArray(rest, j * 3).applyMatrix4(Mi).applyMatrix4(old.boneInverses[an]).toArray(local, j * 3);
        b.name = `${PREFIX}${tag}_${c}_${r}`; b.position.copy(_v); old.bones[an].add(b);
        slot[j] = bones.length; bones.push(b);
        inverses.push(new THREE.Matrix4().makeTranslation(-_v.x, -_v.y, -_v.z).multiply(old.boneInverses[an]));
      }
    }
    // Neighbouring columns, and how each point is turned at rest (in its own anchor's space).
    const near = anchors.map((_, c) => [-1, 1].map((d) => { const k = loop ? (c + d + cols) % cols : c + d; return k >= 0 && k < cols && anchors[k] ? k : -1; }));
    const back = [], down = [], pts = new Float32Array(cols * rows * 3);
    for (let c = 0; c < cols; c++) {
      if (!anchors[c]) continue;
      const an = old.bones.findIndex((b) => b.name === anchors[c]);
      for (let j = 0; j < cols * rows; j++) _v.fromArray(rest, j * 3).applyMatrix4(Mi).applyMatrix4(old.boneInverses[an]).toArray(pts, j * 3);
      const [l, r] = near[c];
      for (let j = c * rows, i = 0; i < rows; i++, j++) back[j] = frame(pts, j, rows, l < 0 ? -1 : l * rows + i, r < 0 ? -1 : r * rows + i, new THREE.Quaternion()).invert();
      _m.multiplyMatrices(M, _m2.copy(old.boneInverses[an]).invert()).decompose(_a, _q, _b);
      down[c] = _q.clone().invert();
    }
    panels.push({ near, back, down, tag, cols, rows, loop, on, anchors, local, rest, slot, hi: hi2, lo: lo2, uv, k });
  };
  // Round the body: column 0 is straight behind.
  const spine = [];
  for (let b = old.bones[bone("neck")].parent; b?.isBone && b !== old.bones[hips]; b = b.parent) spine.push(b);
  const chest = old.bones.indexOf(spine[Math.min(1, spine.length - 1)] || old.bones[hips]);
  addPanel("m", K[0], COLS, ROWS, true, (i) => {
    const a = Math.atan2(X[i * 3] - mid.x, -(X[i * 3 + 2] - mid.z));
    return [((a / TAU + 1) % 1) * COLS, X[i * 3 + 1]];
  }, (y) => (y > waist + 0.06 * H ? chest : hips));
  if (sleeve) ["Left", "Right"].forEach((s, n) => {
    const a = J[`${s}ForeArm`], b = J[`${s}Hand`], seg = { a, b };
    addPanel(s[0], K[n + 1], SCOLS, SROWS, false, (i) => { distSeg(X[i * 3], X[i * 3 + 1], X[i * 3 + 2], seg); return [seg.t * (SCOLS - 1), X[i * 3 + 1]]; }, () => bone(`${s}ForeArm`));
  });
  if (!panels.length) return null;

  // Hand the cloth part of the mesh over to the new bones.
  const g = mesh.geometry;
  const si = new Uint16Array(N * 4), sw = new Float32Array(N * 4), show = new Float32Array(N);
  const cand = [];
  for (let i = 0; i < N; i++) {
    cand.length = 0;
    let left = 1;
    for (const p of panels) {
      const k = smooth(p.k[i] * 1.15); if (k < 0.01) continue;
      const [u, y] = p.uv(i), c0 = Math.floor(u), f = u - c0;
      const cs = [[c0, 1 - f], [c0 + 1, f]].map(([c, w]) => [p.loop ? ((c % p.cols) + p.cols) % p.cols : clamp(c, 0, p.cols - 1), w]).filter(([c, w]) => p.on[c] && w > 0.001);
      const tot = cs.reduce((a, [, w]) => a + w, 0);
      if (!tot) continue;
      left -= k;
      for (const [c, w] of cs) {
        const v = clamp(((p.hi[c] - y) / (p.hi[c] - p.lo[c])) * (p.rows - 1), 0, p.rows - 1), r = Math.min(p.rows - 2, Math.floor(v)), h = v - r;
        cand.push([p.slot[c * p.rows + r], (k * w * (1 - h)) / tot], [p.slot[c * p.rows + r + 1], (k * w * h) / tot]);
      }
      show[i] = Math.max(show[i], k);
    }
    left = Math.max(0, left);
    for (let j = 0; j < 4; j++) cand.push([SI.getComponent(i, j), SW.getComponent(i, j) * left]);
    if (cand.length > 4) cand.sort((a, b) => b[1] - a[1]);
    let s = 0;
    for (let j = 0; j < 4; j++) s += cand[j][1];
    for (let j = 0; j < 4; j++) { si[i * 4 + j] = cand[j][0]; sw[i * 4 + j] = cand[j][1] / (s || 1); }
  }
  g.setAttribute("skinIndex", new THREE.BufferAttribute(si, 4));
  g.setAttribute("skinWeight", new THREE.BufferAttribute(sw, 4));
  mesh.bind(new THREE.Skeleton(bones, inverses), mesh.bindMatrix);

  // What the cloth can rest against. A point that starts closer than the body's thickness keeps
  // its own distance, so nothing is pushed out of place while standing still.
  const caps = legs.filter((s) => s.bone).map((s) => ({ a: s.a, b: s.b, bone: s.bone, to: s.to, r: legR }));
  caps.push({ a: J.Hips, b: J.neck, bone: "Hips", to: "neck", r: (spec.back ?? 0.07) * H });
  for (const p of panels) {
    p.gap = caps.map((s) => {
      const d = new Float32Array(p.cols * p.rows);
      for (let j = 0; j < d.length; j++) d[j] = Math.min(s.r, distSeg(p.rest[j * 3], p.rest[j * 3 + 1], p.rest[j * 3 + 2], s) * 0.92);
      return d;
    });
    delete p.uv; delete p.k; delete p.slot;
  }
  const info = { panels, caps: caps.map(({ bone: a, to }) => ({ a, b: to })), H, stiff: spec.stiff ?? 1, show };
  gltf.userData.cloth = info;
  return info;
}

// ---------- the simulation ----------
const GRAVITY = 11;

// Which way a grid point faces: y along the cloth, x across it. All in its anchor's own space.
function frame(pts, j, rows, l, r, out) {
  const row = j % rows, up = row ? j - 1 : j, dn = row < rows - 1 ? j + 1 : j;
  _y.set(pts[up * 3] - pts[dn * 3], pts[up * 3 + 1] - pts[dn * 3 + 1], pts[up * 3 + 2] - pts[dn * 3 + 2]).normalize();
  const a = l < 0 ? j : l, b = r < 0 ? j : r;
  _x.set(pts[b * 3] - pts[a * 3], pts[b * 3 + 1] - pts[a * 3 + 1], pts[b * 3 + 2] - pts[a * 3 + 2]);
  if (_x.lengthSq() < 1e-12) _x.set(1, 0, 0);
  _x.addScaledVector(_y, -_x.dot(_y));
  if (_x.lengthSq() < 1e-14) _x.set(-_y.y, _y.x, 0);
  _x.normalize(); _z.crossVectors(_x, _y);
  return out.setFromRotationMatrix(_m.makeBasis(_x, _y, _z));
}

export class ClothSim {
  constructor(avatar, body, info) {
    this.av = avatar; this.info = info; this.acc = 0; this.t = Math.random() * 20; this.still = true;
    const by = {};
    body.traverse((o) => { if (o.isBone) by[o.name] ??= o; });
    this.caps = info.caps.map((c) => ({ a: by[c.a], b: by[c.b], pa: new THREE.Vector3(), pb: new THREE.Vector3() }));
    this.body = body;
    this.panels = info.panels.map((p) => {
      const n = p.cols * p.rows, S = { p, n, x: new Float32Array(n * 3), o: new Float32Array(n * 3), goal: new Float32Array(n * 3), loc: new Float32Array(n * 3), bone: [], links: [], pull: p.anchors.map(() => new THREE.Vector3()) };
      S.anchor = p.anchors.map((a) => a && by[a]);
      const link = (a, b, down) => S.links.push([a, b, Math.hypot(p.rest[a * 3] - p.rest[b * 3], p.rest[a * 3 + 1] - p.rest[b * 3 + 1], p.rest[a * 3 + 2] - p.rest[b * 3 + 2]), down]);
      for (let c = 0; c < p.cols; c++) {
        if (!S.anchor[c]) continue;
        const nx = p.near[c][1];
        for (let r = 0; r < p.rows; r++) {
          const j = c * p.rows + r;
          S.bone[j] = by[`${PREFIX}${p.tag}_${c}_${r}`];
          if (r) link(j - 1, j, true);
          if (r && nx >= 0) link(j, nx * p.rows + r, false);
        }
      }
      return S;
    });
    this.root = new THREE.Vector3();
  }

  // World units per metre in the model file.
  size() { return this.body.scale.x * this.av.root.scale.x; }

  // Where the body carries each point right now, before the cloth has its say.
  goals() {
    for (const c of this.caps) { c.a.updateWorldMatrix(true, false); c.b.updateWorldMatrix(true, false); c.pa.setFromMatrixPosition(c.a.matrixWorld); c.pb.setFromMatrixPosition(c.b.matrixWorld); }
    for (const S of this.panels) {
      const { p } = S;
      let last = null;
      for (let c = 0; c < p.cols; c++) {
        const A = S.anchor[c]; if (!A) continue;
        if (A !== last) {
          last = A; A.updateWorldMatrix(true, false);
          // The model's own shape already hangs in balance, so only a tilted body adds a pull.
          A.matrixWorld.decompose(_a, _q, _b);
          _g.set(0, -1, 0).applyQuaternion(_q.multiply(p.down[c]));
          _g.set(-_g.x * GRAVITY, (-1 - _g.y) * GRAVITY, -_g.z * GRAVITY);
        }
        S.pull[c].copy(_g);
        for (let j = c * p.rows, e = j + p.rows; j < e; j++) _v.fromArray(p.local, j * 3).applyMatrix4(A.matrixWorld).toArray(S.goal, j * 3);
      }
    }
  }

  // Start over from rest: just spawned, or blinked across the room.
  reset() {
    this.goals();
    for (const S of this.panels) { S.x.set(S.goal); S.o.set(S.goal); }
    this.root.copy(this.av.root.position); this.still = false; this.acc = 0;
  }

  // Far away: let it hang as modelled.
  rest() {
    if (this.still) return;
    this.still = true;
    for (const S of this.panels) S.bone.forEach((b, j) => { if (b) { b.position.fromArray(S.p.local, j * 3); b.quaternion.identity(); } });
  }

  // Thrown by a blow, at (x, z) metres a second.
  push(x, z, y = 0) {
    if (this.still) return;
    for (const S of this.panels) for (let j = 0; j < S.n; j++) if (j % S.p.rows) { S.o[j * 3] -= x * STEP; S.o[j * 3 + 1] -= y * STEP; S.o[j * 3 + 2] -= z * STEP; }
  }

  update(dt) {
    if (!Number.isFinite(dt) || dt <= 0) return;
    const rp = this.av.root.position;
    if (this.still || rp.distanceToSquared(this.root) > 4) this.reset();
    this.root.copy(rp);
    this.goals();
    this.acc = advancePhysics(this.acc, dt, (h) => { this.t += h; this.step(h); });
    this.pose();
  }

  step(h) {
    const size = this.size(), scale = this.av.height / 2.4, stiff = this.info.stiff, floor = this.av.root.position.y + 0.03 * scale, t = this.t;
    for (const S of this.panels) {
      const { p, x, o, goal } = S, rows = p.rows, sleeve = p.tag !== "m";
      for (let c = 0; c < p.cols; c++) {
        if (!S.anchor[c]) continue;
        const pull = S.pull[c];
        for (let r = 0; r < rows; r++) {
          const j = (c * rows + r) * 3;
          if (!r) { o[j] = x[j]; o[j + 1] = x[j + 1]; o[j + 2] = x[j + 2]; x[j] = goal[j]; x[j + 1] = goal[j + 1]; x[j + 2] = goal[j + 2]; continue; }
          const d = r / (rows - 1), keep = Math.exp(-h * (sleeve ? 4.5 : 2.9)), k = Math.min(0.5, (lerp(70, 16, d) * stiff * h * h) / Math.max(0.6, scale));
          const gust = Math.sin(t * 1.7 + c * 0.55 + r * 0.7) * 0.6 + Math.sin(t * 3.1 + c * 1.3) * 0.35;
          for (let a = 0; a < 3; a++) {
            const now = x[j + a], vel = (now - o[j + a]) * keep;
            o[j + a] = now;
            x[j + a] = now + vel + (goal[j + a] - now) * k + (a === 0 ? pull.x + gust * d * 1.3 : a === 1 ? pull.y : pull.z + gust * d * 0.9) * h * h;
          }
        }
      }
      // However hard it is thrown, it stays within reach of its shape, so it never folds over itself.
      for (let j = 0; j < S.n; j++) {
        const r = j % rows; if (!r) continue;
        const i = j * 3, far = 0.4 * this.av.height * (sleeve ? 0.4 : 1) * (r / (rows - 1)), dx = x[i] - goal[i], dy = x[i + 1] - goal[i + 1], dz = x[i + 2] - goal[i + 2], l = Math.hypot(dx, dy, dz);
        if (l > far) { const f = far / l; x[i] = goal[i] + dx * f; x[i + 1] = goal[i + 1] + dy * f; x[i + 2] = goal[i + 2] + dz * f; }
      }
      for (let it = 0; it < 3; it++) {
        for (const [a, b, len, down] of S.links) {
          const rest = len * size;
          const i = a * 3, j = b * 3, dx = x[j] - x[i], dy = x[j + 1] - x[i + 1], dz = x[j + 2] - x[i + 2], l = Math.hypot(dx, dy, dz) || 1e-6;
          // Cloth folds freely but does not stretch.
          const want = l > rest * 1.02 ? rest * 1.02 : l < rest * 0.55 ? rest * 0.55 : l;
          if (want === l) continue;
          const wa = a % rows ? (down ? 0.35 : 0.5) : 0, wb = b % rows ? 1 - wa : 0, f = (l - want) / l;
          x[i] += dx * f * wa; x[i + 1] += dy * f * wa; x[i + 2] += dz * f * wa;
          x[j] -= dx * f * wb; x[j + 1] -= dy * f * wb; x[j + 2] -= dz * f * wb;
        }
        if (!sleeve) this.collide(S);
      }
      for (let j = 0; j < S.n; j++) if (j % rows && x[j * 3 + 1] < floor) { x[j * 3 + 1] = floor; o[j * 3] += (x[j * 3] - o[j * 3]) * 0.4; o[j * 3 + 2] += (x[j * 3 + 2] - o[j * 3 + 2]) * 0.4; }
    }
  }

  // Legs and body push the cloth out of the way.
  collide(S) {
    const { p, x, n } = S, k = this.size();
    for (let q = 0; q < this.caps.length; q++) {
      const { pa, pb } = this.caps[q], gap = p.gap[q], dx = pb.x - pa.x, dy = pb.y - pa.y, dz = pb.z - pa.z, L = dx * dx + dy * dy + dz * dz || 1;
      for (let j = 0; j < n; j++) {
        if (!(j % p.rows) || !S.bone[j]) continue;
        const i = j * 3, t = clamp(((x[i] - pa.x) * dx + (x[i + 1] - pa.y) * dy + (x[i + 2] - pa.z) * dz) / L, 0, 1);
        let ex = x[i] - pa.x - dx * t, ey = x[i + 1] - pa.y - dy * t, ez = x[i + 2] - pa.z - dz * t;
        let d = Math.hypot(ex, ey, ez);
        const r = gap[j] * k;
        if (d >= r) continue;
        if (d < 1e-5) {
          // A point exactly on the capsule axis still needs a stable outward direction.
          ex = -dz; ey = 0; ez = dx;
          d = Math.hypot(ex, ez);
          if (d < 1e-5) { ex = 1; ez = 0; d = 1; }
          x[i] += ex * r / d; x[i + 1] += ey * r / d; x[i + 2] += ez * r / d;
          continue;
        }
        const f = r / d - 1;
        x[i] += ex * f; x[i + 1] += ey * f; x[i + 2] += ez * f;
      }
    }
  }

  // Move the extra bones to match, each in its anchor's own space.
  pose() {
    for (const S of this.panels) {
      const { p, x, loc } = S, rows = p.rows;
      for (let c = 0; c < p.cols; c++) { // every column in its own anchor's space
        const A = S.anchor[c]; if (!A) continue;
        _inv.copy(A.matrixWorld).invert();
        for (const k of [c, p.near[c][0], p.near[c][1]]) if (k >= 0) for (let j = k * rows, e = j + rows; j < e; j++) _v.fromArray(x, j * 3).applyMatrix4(_inv).toArray(loc, j * 3);
        for (let r = 0; r < rows; r++) {
          const j = c * rows + r, b = S.bone[j];
          b.position.fromArray(loc, j * 3);
          frame(loc, j, rows, p.near[c][0] < 0 ? -1 : p.near[c][0] * rows + r, p.near[c][1] < 0 ? -1 : p.near[c][1] * rows + r, b.quaternion).multiply(p.back[j]);
        }
      }
    }
  }
}
