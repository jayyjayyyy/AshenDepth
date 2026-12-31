// Keeps held weapons out of the body that carries them.
//
// Weapons hang off the hand bone, so any clip that turns the wrist inwards would drive the blade
// or shield through a hip, the chest or the head. Once per model file the body is measured as a
// few capsules (a line between two joints with a thickness). Each frame the weapon starts from
// its normal grip and turns in the hand, only as far as it must, until it is clear of them.
import * as THREE from "three";
import { CLOTH, PREFIX } from "./cloth.js";

const TORSO = [["LeftUpLeg", "RightUpLeg"], ["Hips", "neck"], ["LeftArm", "RightArm"], ["neck", "Head"]];
const LIMBS = (s) => [[`${s}UpLeg`, `${s}Leg`], [`${s}Leg`, `${s}Foot`], [`${s}Arm`, `${s}ForeArm`], [`${s}ForeArm`, `${s}Hand`], [`${s}Foot`, `${s}ToeBase`]];
const SEGS = [...TORSO, ...LIMBS("Left"), ...LIMBS("Right")];
const POINTS = 24, SHAFT = 9, STEPS = 12;
const MAX_TURN = 2.1; // radians the weapon may turn in the hand
const outlines = {}; // by weapon name, shared by everyone holding one
const { clamp, smoothstep } = THREE.MathUtils;

const FOLD = 0.2; // how close to a cape's points a weapon may come, as a share of hips to neck
const TURN_SPEED = 9; // radians a second
const WRIST = 0.7; // of which the wrist bends this much
const _hqi = new THREE.Quaternion(), _from = new THREE.Quaternion();
const _m = new THREE.Matrix4(), _q = new THREE.Quaternion(), _hq = new THREE.Quaternion(), _s = new THREE.Vector3();
const _p = new THREE.Vector3(), _n = new THREE.Vector3(), _ax = new THREE.Vector3(), _push = new THREE.Vector3(), _c = new THREE.Vector3();

// Nearest spot on a-b to p, written to `out`. Returns the distance.
export function nearSeg(p, a, b, out) {
  out.subVectors(b, a);
  const t = clamp(_c.subVectors(p, a).dot(out) / (out.lengthSq() || 1), 0, 1);
  out.multiplyScalar(t).add(a);
  return out.distanceTo(p);
}

// How thick the body is round each line, in the model file's own units.
export function measureBody(model, key) {
  let mesh = null;
  model.traverse((o) => { if (o.isSkinnedMesh && !mesh) mesh = o; });
  if (!mesh) return null;
  const { bones, boneInverses } = mesh.skeleton, joint = {};
  bones.forEach((b, i) => { joint[b.name] ??= new THREE.Vector3().setFromMatrixPosition(_m.copy(boneInverses[i]).invert()); });
  const has = SEGS.filter(([a, b]) => joint[a] && joint[b]);
  if (has.length < SEGS.length - 2) return null; // toes may be missing, nothing else
  const segs = has.map(([a, b]) => ({ a, b, pa: joint[a], pb: joint[b], d: [] }));
  const { position: P, skinIndex: SI, skinWeight: SW } = mesh.geometry.attributes;
  const crown = [];
  const cape = CLOTH[key]?.back && !CLOTH[key].robe; // a cape hangs clear and swings; robes and skirts are part of the shape
  const step = Math.max(1, Math.floor(P.count / 6000));
  for (let i = 0; i < P.count; i += step) {
    let top = 0;
    for (let j = 1; j < 4; j++) if (SW.getComponent(i, j) > SW.getComponent(i, top)) top = j;
    const name = bones[SI.getComponent(i, top)].name;
    if (/Hand/.test(name) || (cape && name.startsWith(PREFIX))) continue;
    _p.fromBufferAttribute(P, i).applyMatrix4(mesh.bindMatrix);
    if (name === "Head") crown.push(_p.clone());
    let best = Infinity, seg = null;
    for (const s of segs) { const d = nearSeg(_p, s.pa, s.pb, _n); if (d < best) { best = d; seg = s; } }
    seg.d.push(best);
  }
  const size = joint.Hips.distanceTo(joint.neck);
  const thick = (d) => d.sort((x, y) => x - y)[Math.floor(d.length * 0.72)];
  // Wide sleeves hang off the forearm; they aren't the arm.
  const caps = segs.filter((s) => s.d.length > 8).map(({ a, b, d }) => ({ a, b, r: /ForeArm/.test(a) ? Math.min(thick(d), size * 0.25) : thick(d) }));
  // Hats, horns and helmets: a line from the head bone up to the highest point, fixed to the head.
  const up = joint.neck.clone().sub(joint.Hips).normalize(), head = bones.findIndex((b) => b.name === "Head");
  let top = 0;
  for (const p of crown) top = Math.max(top, p.sub(joint.Head).dot(up));
  if (top > size * 0.2) {
    const r = thick(crown.map((p) => p.addScaledVector(up, -clamp(p.dot(up), 0, top)).length()));
    const tip = joint.Head.clone().addScaledVector(up, Math.max(0, top - r)).applyMatrix4(boneInverses[head]);
    caps.push({ a: "Head", b: "Head", tip, r });
  }
  return { size, caps, cape: !!cape };
}

// A few points that stand for the weapon's outline: each new one is the furthest from those so far.
export function outline(weapon, shield) {
  const all = [];
  weapon.updateMatrixWorld(true);
  const inv = weapon.matrixWorld.clone().invert();
  weapon.traverse((o) => {
    if (!o.isMesh) return;
    const P = o.geometry.attributes.position, step = Math.max(1, Math.floor(P.count / 1500));
    _m.multiplyMatrices(inv, o.matrixWorld);
    for (let i = 0; i < P.count; i += step) all.push(new THREE.Vector3().fromBufferAttribute(P, i).applyMatrix4(_m));
  });
  if (!all.length) return [];
  const far = all.map((p) => p.lengthSq()), out = [];
  while (out.length < Math.min(POINTS, all.length)) {
    let k = 0;
    for (let i = 1; i < all.length; i++) if (far[i] > far[k]) k = i;
    out.push(all[k]);
    for (let i = 0; i < all.length; i++) far[i] = Math.min(far[i], all[i].distanceToSquared(all[k]));
  }
  if (shield) return out;
  // A plain shaft or blade has nothing modelled between its ends, so add points along it.
  const ys = all.map((p) => p.y), lo = Math.min(...ys), hi = Math.max(...ys);
  for (let i = 1; i <= SHAFT; i++) out.push(new THREE.Vector3(0, lo + ((hi - lo) * i) / (SHAFT + 1), 0));
  return out;
}

// When nudging gets stuck (a blade straight through the middle), try these turns and keep the best.
const TRIES = [];
for (const x of [-1, 0, 1]) for (const y of [-1, 0, 1]) for (const z of [-1, 0, 1]) {
  if (x || y || z) for (const a of [0.6, 1.2, 1.9]) TRIES.push({ q: new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(x, y, z).normalize(), a), a });
}

export class WeaponGuard {
  // `held` is the avatar's list of { node, bone, weapon }; `body` comes from measureBody().
  constructor(model, body, held, twoHanded, cloth) {
    const by = {};
    model.traverse((o) => { if (o.isBone) by[o.name] ??= o; });
    this.size = body.size; this.hips = by.Hips; this.neck = by.neck;
    this.caps = body.caps.map((c) => ({ ...c, A: by[c.a], B: by[c.b], pa: new THREE.Vector3(), pb: new THREE.Vector3(), rad: 0 }));
    this.items = held.map(({ node, bone, weapon }) => {
      const S = bone.startsWith("Left") ? "Left" : "Right", O = S === "Left" ? "Right" : "Left";
      const shield = /shield/i.test(weapon), pts = outlines[weapon] ||= outline(node, shield);
      return {
        node, pts, now: pts.map(() => new THREE.Vector3()), try: pts.map(() => new THREE.Vector3()), shield,
        rest: node.quaternion.clone(), at: node.position.clone(),
        turn: new THREE.Quaternion(), slide: new THREE.Vector3(), // the correction in use, in the hand's space
        // A long handle would run up the arm in a slam, so the hands move down to its end.
        choke: new THREE.Vector3(0, Math.max(0, -Math.min(...pts.map((p) => p.y)) - 0.14) * node.scale.x, 0).applyQuaternion(node.quaternion),
        grip: new THREE.Vector3(), want: new THREE.Quaternion(), shift: new THREE.Vector3(),
        // A shield is strapped to its own arm, and both arms belong on a two-handed weapon.
        caps: this.caps.filter((c) => !(shield && c.a === `${S}ForeArm`) && !(twoHanded && c.a === `${O}ForeArm`)),
      };
    });
    // A cape swings about, so go by where its points really are.
    this.cape = body.cape && cloth ? cloth.panels.filter((S) => S.p.tag === "m") : [];
    this.clothSim = cloth; this.folds = [];
    this.fresh = true;
    this.floor = -Infinity; // motion.js says where the ground is
  }

  // free: the pose already keeps the weapon clear (a slam), so just hold it true in the hand.
  update(dt, free = false, quick = false) {
    for (const c of this.caps) { c.A.updateWorldMatrix(true, false); c.B.updateWorldMatrix(true, false); c.pa.setFromMatrixPosition(c.A.matrixWorld); if (c.tip) c.pb.copy(c.tip).applyMatrix4(c.B.matrixWorld); else c.pb.setFromMatrixPosition(c.B.matrixWorld); }
    this.mid = (this.mid || new THREE.Vector3()).setFromMatrixPosition(this.hips.matrixWorld);
    this.tall = this.mid.distanceTo(_n.setFromMatrixPosition(this.neck.matrixWorld)); // hips to neck
    for (const c of this.caps) c.rad = (c.r * this.tall) / this.size;
    this.folds.length = 0;
    if (!this.clothSim?.still) for (const S of this.cape) for (let j = 0; j < S.n; j++) if (S.bone[j]) this.folds.push(j * 3, S);
    for (const it of this.items) this.clear(it, this.fresh ? 9 : dt, free && !it.shield, quick || free);
    this.fresh = false;
  }

  // The deepest point inside the body: leaves the way out in _push. Points near the grip don't count.
  deepest(it, pts, near) {
    let deep = this.tall * 0.01, hit = null;
    for (const p of pts) {
      if (p.lengthSq() < near * near) continue;
      _p.copy(p).add(it.grip).add(it.shift);
      if (this.floor - _p.y > deep) { deep = this.floor - _p.y; hit = p; _push.set(0, 1, 0); }
      for (const c of it.caps) {
        const d = c.rad - nearSeg(_p, c.pa, c.pb, _n);
        if (d > deep) { deep = d; hit = p; _push.subVectors(_p, _n); }
      }
      for (let k = 0; k < this.folds.length; k += 2) {
        const i = this.folds[k], x = this.folds[k + 1].x, dx = _p.x - x[i], dy = _p.y - x[i + 1], dz = _p.z - x[i + 2];
        const l = dx * dx + dy * dy + dz * dz;
        if (l < FOLD * FOLD * this.tall * this.tall) {
          const d = FOLD * this.tall - Math.sqrt(l);
          if (d > deep) { deep = d; hit = p; _push.set(dx, dy, dz); }
        }
      }
    }
    this.deep = hit ? deep : 0;
    return hit;
  }

  // Turn the weapon about the hand where there's leverage; otherwise move it out.
  nudge(it, near, most) {
    const { tall } = this;
    for (let n = 0; n < STEPS; n++) {
      const hit = this.deepest(it, it.now, near), deep = this.deep;
      if (!hit) return 0;
      if (_push.lengthSq() < 1e-10) _push.subVectors(it.grip, this.mid);
      _push.normalize();
      _ax.crossVectors(hit, _push);
      const lever = _ax.length();
      if (lever > hit.length() * 0.35 && lever > tall * 0.08) {
        _q.setFromAxisAngle(_ax.divideScalar(lever), Math.min(0.45, (deep * 1.05) / lever));
        it.want.premultiply(_q);
        for (const p of it.now) p.applyQuaternion(_q);
      } else it.shift.addScaledVector(_push, deep * 0.8).clampLength(0, most);
      if (it.shield) it.shift.addScaledVector(_push, deep * 0.35).clampLength(0, most);
    }
    this.deepest(it, it.now, near);
    return this.deep;
  }

  // Starts from last frame's answer, lets it relax towards the natural grip, then nudges it clear.
  // That keeps the weapon steady: it never flicks between two ways of getting out.
  clear(it, dt, free, quick) {
    const { node, pts, now, want, shift } = it, hand = node.parent, { tall } = this;
    hand.updateWorldMatrix(true, false);
    hand.matrixWorld.decompose(_p, _hq, _s);
    _hqi.copy(_hq).invert();
    const unit = _s.x * node.scale.x, near = it.shield ? 0 : tall * 0.22, most = tall * (it.shield ? 0.35 : 0.12);
    const relax = 1 - Math.exp(-dt * (free ? 30 : 5)), rest = _from.identity();
    it.grip.copy(it.at).applyMatrix4(hand.matrixWorld);
    if (it.shield) {
      // Strapped to the forearm, but top edge up, whichever way the arm points.
      _q.copy(_hq).multiply(it.rest);
      const face = _ax.set(0, 0, 1).applyQuaternion(_q), top = _push.set(0, 1, 0).applyQuaternion(_q), up = _n.set(0, 1, 0).addScaledVector(face, -face.y);
      const k = smoothstep(up.length(), 0.15, 0.6);
      rest.setFromAxisAngle(face, Math.atan2(_c.crossVectors(top, up).dot(face), top.dot(up)) * k).premultiply(_hqi).multiply(_hq);
    }
    want.copy(it.turn).slerp(rest, relax).premultiply(_hq).multiply(_hqi); // in the world
    shift.copy(it.slide).multiplyScalar((1 - relax) * _s.x).applyQuaternion(_hq);
    _q.copy(want).multiply(_hq).multiply(it.rest);
    for (let i = 0; i < pts.length; i++) now[i].copy(pts[i]).multiplyScalar(unit).applyQuaternion(_q);
    const left = free ? 0 : this.nudge(it, near, most);
    if (left > tall * 0.05) {
      for (let i = 0; i < now.length; i++) it.try[i].copy(now[i]);
      let best = left * 0.85, turn = null;
      for (const t of TRIES) {
        for (let i = 0; i < now.length; i++) now[i].copy(it.try[i]).applyQuaternion(t.q);
        this.deepest(it, now, near);
        const cost = this.deep + t.a * tall * 0.03;
        if (cost < best) { best = cost; turn = t.q; }
      }
      if (turn) want.premultiply(turn);
    }
    const a = 2 * Math.acos(clamp(Math.abs(want.w), 0, 1));
    if (a > MAX_TURN && !it.shield) want.slerp(_q.identity(), 1 - MAX_TURN / a);
    // From the world into the hand's space, no faster than a wrist can turn.
    want.premultiply(_hqi).multiply(_hq);
    shift.applyQuaternion(_hqi).divideScalar(_s.x || 1);
    it.turn.rotateTowards(want, TURN_SPEED * (quick ? 4 : 1) * dt);
    it.slide.lerp(free ? it.choke : shift, 1 - Math.exp(-dt * 25));
    // The wrist takes the first part of the turn so the fist stays closed on the grip.
    const b = 2 * Math.acos(clamp(Math.abs(it.turn.w), 0, 1)), wrist = it.shield || b < 1e-3 ? 0 : Math.min(1, WRIST / b);
    _q.identity().slerp(it.turn, wrist);
    hand.quaternion.multiply(_q);
    node.quaternion.copy(_q.invert()).multiply(it.turn).multiply(it.rest);
    node.position.copy(it.at).add(it.slide);
    hand.updateWorldMatrix(false, true);
  }
}
