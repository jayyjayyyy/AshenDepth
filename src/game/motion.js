import * as THREE from "three";
import { advancePhysics, slideXZ } from "./physics.js";
import { bindCreatureMotion, applyCreatureMotion } from "./creature-motion.js";

// Natural movement for every character, layered on top of the model's own clips each frame.
//
//   Gait              walk and run blend by real speed, and the foot rolls heel to toe
//   Foot locking      a planted foot stays on its spot; it steps when the body moves too far away
//   Counter-rotation  shoulders twist against the hips
//   Overlap           head, arms, tails, ears and capes with bones arrive late
//   Additive lean     tips into turns, forward when speeding up, back when stopping
//   Stride warping    steps get longer with speed, not just faster
//   Anticipation      crouch before a big move or leap
//   Landing recovery  the knees soak up a landing
//   Motion warping    a swing closes the gap to its target and aims at its height
//   Hand IK           the free hand holds on to two-handed weapons
//   Inertialization   a new move starts from the current pose and speed, so nothing snaps
//   Kinetic chain     a swing runs from the hips through the spine to the arm
//   Active ragdoll    bodies fold around a blow, and go limp when they die
//
// It only changes how things look. Positions, hit timing and damage all stay in game.js.

const { clamp, lerp } = THREE.MathUtils;
const PI = Math.PI;
const UP = new THREE.Vector3(0, 1, 0);
const SAMPLES = 48;
const TELEPORT = 26; // units/sec: faster than this is a blink or a pull, not a step
const smooth = (x) => { x = clamp(x, 0, 1); return x * x * (3 - 2 * x); };

// Match the peak of a procedural swing to the game's hit time, even for short moves.
export function fallbackTiming(hitIn) {
  const hit = Number.isFinite(hitIn) ? Math.max(0.05, hitIn) : 0.15;
  const duration = Math.min(0.3, hit / 0.4);
  const delay = Math.max(0, hit - duration * 0.4);
  return { hit, duration, delay, end: delay + duration };
}
const wrap01 = (x) => x - Math.floor(x);
const wrapPi = (a) => { a = (a + PI) % (2 * PI); return (a < 0 ? a + 2 * PI : a) - PI; };

const _q = new THREE.Quaternion(), _q2 = new THREE.Quaternion(), _q3 = new THREE.Quaternion();
const _v = new THREE.Vector3(), _v2 = new THREE.Vector3(), _v3 = new THREE.Vector3(), _s = new THREE.Vector3();
const _m = new THREE.Matrix4();
const _a = new THREE.Vector3(), _b = new THREE.Vector3(), _c = new THREE.Vector3();

// ---------- small bone helpers ----------
const worldPos = (o, out) => out.setFromMatrixPosition(o.matrixWorld);
function worldQuat(o, out) { o.matrixWorld.decompose(_s, out, _s); return out; }
// Recompute one bone's world matrix from its (already up to date) parent.
const refresh = (o) => o.updateWorldMatrix(false, false);
// Turn a bone by a rotation given in world space.
function rotateWorld(bone, q) {
  worldQuat(bone.parent, _q2);
  _q3.copy(_q2).invert().multiply(q).multiply(_q2);
  bone.quaternion.premultiply(_q3);
  refresh(bone);
}
function setWorldQuat(bone, q) {
  worldQuat(bone.parent, _q2);
  bone.quaternion.copy(_q2.invert()).multiply(q);
  refresh(bone);
}
const angleAt = (at, p, q) => {
  _v.subVectors(p, at); _v2.subVectors(q, at);
  const l = _v.length() * _v2.length();
  return l > 1e-9 ? Math.acos(clamp(_v.dot(_v2) / l, -1, 1)) : 0;
};

// Two-bone IK: bend and aim up/low so `end` reaches `target`. `pole` is where the joint points.
const ikAxis = new THREE.Vector3(), ikQ = new THREE.Quaternion();
export function solveTwoBone(up, low, end, target, pole) {
  worldPos(up, _a); worldPos(low, _b); worldPos(end, _c);
  const lab = _a.distanceTo(_b), lcb = _b.distanceTo(_c);
  if (lab < 1e-5 || lcb < 1e-5) return;
  const lat = clamp(_a.distanceTo(target), Math.abs(lab - lcb) + 1e-4, (lab + lcb) * 0.998);
  // Bend in the plane the limb is already in; a straight limb bends toward the pole.
  ikAxis.subVectors(_c, _a).cross(_v3.subVectors(_b, _a));
  if (ikAxis.lengthSq() < 1e-4 * lab * lab * lcb * lcb) ikAxis.subVectors(_c, _a).cross(pole);
  if (ikAxis.lengthSq() < 1e-12) return;
  ikAxis.normalize();
  const a0 = angleAt(_a, _c, _b), b0 = angleAt(_b, _a, _c);
  const a1 = Math.acos(clamp((lab * lab + lat * lat - lcb * lcb) / (2 * lab * lat), -1, 1));
  const b1 = Math.acos(clamp((lab * lab + lcb * lcb - lat * lat) / (2 * lab * lcb), -1, 1));
  rotateWorld(up, ikQ.setFromAxisAngle(ikAxis, a1 - a0));
  refresh(low);
  rotateWorld(low, ikQ.setFromAxisAngle(ikAxis, b1 - b0));
  refresh(end);
  worldPos(end, _c);
  _v.subVectors(_c, _a).normalize(); _v2.subVectors(target, _a).normalize();
  rotateWorld(up, ikQ.setFromUnitVectors(_v, _v2));
  refresh(low); refresh(end);
}

// A springy value that overshoots a little and settles.
class Spring {
  constructor(k = 120, d = 11) { this.k = k; this.d = d; this.x = 0; this.v = 0; }
  step(dt, target = 0) {
    for (let n = Math.max(1, Math.ceil(dt / 0.012)), h = dt / n, i = 0; i < n; i++) {
      this.v += ((target - this.x) * this.k - this.v * this.d) * h;
      this.x += this.v * h;
    }
    return this.x;
  }
}

// ---------- rig lookup ----------
const SIDES = ["Left", "Right"];
function findRig(model) {
  const by = {}, bones = [];
  model.traverse((o) => { if (o.isBone && !o.name.startsWith("cloth_")) { bones.push(o); by[o.name] ??= o; } }); // cloth.js moves its own bones
  const need = ["Hips", "neck", "Head"];
  for (const s of SIDES) need.push(`${s}UpLeg`, `${s}Leg`, `${s}Foot`, `${s}Arm`, `${s}ForeArm`, `${s}Hand`);
  const human = need.every((n) => by[n]);
  const rig = { bones, by, human, spine: [], legs: [], chains: [] };
  if (human) {
    // Meshy numbers the spine backwards on some rigs, so walk it instead of trusting names.
    for (let b = by.neck.parent; b && b !== by.Hips; b = b.parent) rig.spine.unshift(b);
    rig.legs = SIDES.map((s, i) => ({ side: i ? -1 : 1, up: by[`${s}UpLeg`], low: by[`${s}Leg`], foot: by[`${s}Foot`], toe: by[`${s}ToeBase`] || null }));
  }
  // Tails, ears and capes that have their own bones: each link follows the one before it.
  const loose = (b) => !!b && (/tail|^ear|cape|cloak|hair/i.test(b.name) || (human && /^Bone_\d+$/.test(b.name) && b.parent !== by.Hips));
  for (const b of bones) {
    if (!loose(b) || loose(b.parent)) continue;
    const chain = [];
    for (let c = b; c; c = c.children.find((x) => x.isBone && loose(x))) chain.push(c);
    rig.chains.push(chain);
  }
  return rig;
}

// ---------- reading a walk or run clip ----------
// How fast its feet push the ground back (the speed it was made for), and when each foot is down.
// Lengths are in the model's own units; the avatar multiplies by its scale.
function readGait(model, clip, feet) {
  if (!clip || !feet.length) return null;
  const mixer = new THREE.AnimationMixer(model);
  mixer.clipAction(clip).play();
  model.updateWorldMatrix(true, false);
  const inv = new THREE.Matrix4().copy(model.matrixWorld).invert();
  const pos = feet.map(() => []);
  for (let i = 0; i < SAMPLES; i++) {
    mixer.setTime((clip.duration * i) / SAMPLES);
    model.updateMatrixWorld(true);
    feet.forEach((f, k) => pos[k].push(worldPos(f.foot, new THREE.Vector3()).applyMatrix4(inv)));
  }
  mixer.stopAllAction(); mixer.uncacheRoot(model);
  model.updateMatrixWorld(true);
  const step = clip.duration / SAMPLES, back = [];
  const out = { dur: clip.duration, feet: [], speed: 0 };
  for (const P of pos) {
    const ys = P.map((p) => p.y), lo = Math.min(...ys), hi = Math.max(...ys), range = Math.max(1e-4, hi - lo);
    const vz = P.map((p, i) => (P[(i + 1) % SAMPLES].z - P[(i + SAMPLES - 1) % SAMPLES].z) / (2 * step));
    const down = P.map((p, i) => p.y < lo + range * 0.3 && vz[i] < 0);
    down.forEach((d, i) => { if (d) back.push(-vz[i]); });
    let strike = down.findIndex((d, i) => d && !down[(i + SAMPLES - 1) % SAMPLES]);
    if (strike < 0) strike = 0;
    out.feet.push({ down, lo, strike: strike / SAMPLES });
  }
  back.sort((a, b) => a - b);
  out.speed = back.length ? back[Math.floor(back.length / 2)] : 0;
  return out.speed > 1e-3 ? out : null;
}

// Once per model file.
export function readModel(gltf, model, anim) {
  if (gltf.userData.motion) return gltf.userData.motion;
  const rig = findRig(model);
  let feet = rig.legs;
  if (!rig.human) feet = rig.bones.filter((b) => /^(front|rear)Foot[LR]?(_01)?$/.test(b.name)).map((foot) => ({ foot }));
  const info = {
    walk: anim.walk && anim.walk !== anim.run ? readGait(model, anim.walk, feet) : null,
    run: readGait(model, anim.run, feet),
    ground: null,
  };
  if (rig.human) {
    const g = info.walk || info.run;
    if (g) info.ground = g.feet.map((f) => f.lo);
  }
  gltf.userData.motion = info;
  return info;
}

// ---------- the layer itself ----------
export class Motion {
  constructor(avatar) {
    this.av = avatar;
    this.pos = new THREE.Vector3(); this.vel = new THREE.Vector3(); this.acc = new THREE.Vector3();
    this.disp = new THREE.Vector3();
    this.fresh = true; this.yaw = 0; this.yawRate = 0; this.speed = 0;
    this.leanX = 0; this.leanZ = 0;
    this.turn = 0; this.reverse = 1; // which way the legs face against the body
    this.phase = Math.random(); this.warp = 1; this.runK = 1; this.loco = 0; this.treadmill = false;
    this.striding = false; // are the legs on the walk/run right now (not a full-body attack)?
    this.dip = new Spring(190, 17); this.brace = 0; this.braceT = 0;
    // The bend from a blow, as a world-space rotation vector, plus how far the hips are knocked.
    this.hx = new Spring(105, 9.5); this.hz = new Spring(105, 9.5);
    this.px = new Spring(150, 15); this.pz = new Spring(150, 15);
    this.lagYaw = new Spring(70, 8); this.lagX = new Spring(70, 8); this.lagZ = new Spring(70, 8);
    this.lift = 0; this.wasUp = 0; this.sink = 0;
    this.swing = null; this.slamming = null;
    this.body = null; this.saved = null;
  }

  // Called when the avatar gets its body (again): stand-in shapes, then the real model.
  bind(body, info = null) {
    this.body = body; this.info = info;
    this.saved = { p: body.position.clone(), r: body.rotation.clone(), s: body.scale.clone() };
    this.rig = info ? findRig(body) : null;
    this.creatureRig = info ? bindCreatureMotion(body, this.av.key) : null;
    this.inert = null; this.feet = null; this.grip = null;
    const R = this.rig;
    if (!R) return;
    const n = R.bones.length;
    this.raw = new Float32Array(n * 4); this.p1 = new Float32Array(n * 4); this.p2 = new Float32Array(n * 4);
    this.off = new Float32Array(n * 6); // axis xyz, angle, speed, blend time
    this.hip = R.by.Hips || null;
    this.hipRaw = new THREE.Vector3(); this.hip1 = new THREE.Vector3(); this.hipOff = new THREE.Vector3();
    this.readRaw(); this.p1.set(this.raw); this.p2.set(this.raw); this.hip1.copy(this.hipRaw);
    if (R.human) this.feet = R.legs.map(() => ({ lock: null, off: new THREE.Vector3(), step: 0, want: new THREE.Vector3(), q: new THREE.Quaternion() }));
  }

  // After weapons are in hand: does the free hand belong on the weapon too?
  bindWeapons(items) {
    this.grip = null; this.guard = null; this.staff = null; this.weapons = items;
    if (!this.rig?.human) return;
    const st = items.find((x) => /staff/.test(x.weapon));
    if (st) this.staff = { side: st.bone === "RightHand" ? "Right" : "Left", w: 0 };
    if (items.length !== 1 || !/hammer|staff|axe|runeblade|fallen_blade|ogre_weapon|revenant_blade/i.test(items[0].weapon)) return;
    const right = items[0].bone === "RightHand";
    this.grip = { weapon: items[0].node, tip: items[0].tip, hand: right ? "Left" : "Right", w: 0 };
  }

  readRaw() {
    const B = this.rig.bones;
    for (let i = 0; i < B.length; i++) B[i].quaternion.toArray(this.raw, i * 4);
    if (this.hip) this.hipRaw.copy(this.hip.position);
  }

  // Before the clips play: take last frame's extra movement off again, so it never piles up.
  restore() {
    const b = this.body, s = this.saved;
    if (!b) return;
    b.position.copy(s.p); b.rotation.copy(s.r); b.scale.copy(s.s);
    if (!this.rig) return;
    const B = this.rig.bones;
    for (let i = 0; i < B.length; i++) B[i].quaternion.fromArray(this.raw, i * 4);
    if (this.hip) this.hip.position.copy(this.hipRaw);
  }

  // ----- how the character is actually moving -----
  track(dt, moving) {
    const root = this.av.root;
    if (this.fresh) { this.pos.copy(root.position); this.yaw = root.rotation.y; this.fresh = false; }
    this.disp.subVectors(root.position, this.pos); this.disp.y = 0;
    this.pos.copy(root.position);
    const raw = this.disp.length() / dt;
    if (raw > TELEPORT) {
      // Blinked, or dragged by a chain: start clean at the new spot.
      this.disp.set(0, 0, 0); this.vel.set(0, 0, 0); this.acc.set(0, 0, 0);
      if (this.feet) for (const f of this.feet) { f.lock = null; f.off.set(0, 0, 0); }
    }
    const k = 1 - Math.exp(-dt * 16);
    _v.copy(this.vel);
    this.vel.addScaledVector(_v2.copy(this.disp).divideScalar(dt).sub(this.vel), k);
    _v2.subVectors(this.vel, _v).divideScalar(dt);
    this.acc.lerp(_v2, 1 - Math.exp(-dt * 10));
    const dy = wrapPi(root.rotation.y - this.yaw); this.yaw = root.rotation.y;
    this.yawRate += (clamp(dy / dt, -12, 12) - this.yawRate) * (1 - Math.exp(-dt * 12));
    this.speed = Math.hypot(this.vel.x, this.vel.z);
    this.treadmill = moving && this.speed < 0.15; // menus, the gallery, or pushing against a wall
    this.loco += ((moving && this.striding ? 1 : 0) - this.loco) * (1 - Math.exp(-dt * 12));

    // Legs point where the body travels while the chest keeps facing the target; past
    // sideways, they walk backwards instead.
    let want = 0, rev = 1;
    if (moving && this.speed > 0.4) {
      want = wrapPi(Math.atan2(this.vel.x, this.vel.z) - this.yaw);
      const flip = this.reverse < 0 ? PI * 0.42 : PI * 0.58;
      if (Math.abs(want) > flip) { rev = -1; want = wrapPi(want + PI); }
    }
    if (rev !== this.reverse) { this.reverse = rev; this.inertialize(0.2); }
    this.turn += (clamp(want, -1.2, 1.2) - this.turn) * (1 - Math.exp(-dt * 11));
  }

  scale() { return this.body.scale.x * this.av.root.scale.x; }

  // Advance the walk/run by the ground really covered. Extra speed is shared between quicker
  // and longer steps. Returns the clip times, or null when this rig has no readable gait.
  stride(dt) {
    const I = this.info;
    if (!I?.run) return null;
    const s = this.scale(), run = I.run, walk = I.walk || run;
    const vw = walk.speed * s, vr = Math.max(run.speed * s, vw * 1.05);
    const v = this.treadmill ? vr : this.speed;
    this.runK += ((I.walk ? smooth((v - vw * 1.05) / Math.max(0.01, (vr - vw) * 0.75)) : 1) - this.runK) * (1 - Math.exp(-dt * 9));
    const K = this.runK;
    const cad = lerp(1 / walk.dur, 1 / run.dur, K);
    const len = lerp(vw * walk.dur, vr * run.dur, K);
    const need = v / Math.max(1e-3, len * cad);
    const quick = clamp(Math.sqrt(need), 0.7, 1.45);
    const warp = clamp(need / quick, 0.55, 1.5);
    this.warp += (warp - this.warp) * (1 - Math.exp(-dt * 10));
    if (this.treadmill) this.phase += dt * cad;
    else {
      const along = Math.min(this.disp.length(), v * dt * 2.5 + 0.02);
      this.phase += (this.reverse * along) / Math.max(1e-3, len * this.warp);
    }
    this.phase = wrap01(this.phase);
    // Line the walk up with the run on the left foot's heel strike.
    const wp = wrap01(this.phase - run.feet[0].strike + walk.feet[0].strike);
    return { run: this.phase * run.dur, walk: wp * walk.dur, wp };
  }

  footDown(i) {
    const I = this.info, walk = this.runK < 0.5 && I.walk;
    const g = walk || I.run;
    const p = walk ? wrap01(this.phase - I.run.feet[0].strike + walk.feet[0].strike) : this.phase;
    const f = g.feet[i];
    return { down: f.down[Math.floor(p * SAMPLES) % SAMPLES], since: wrap01((p - f.strike) * this.reverse) };
  }

  // ----- things that happen to the body -----
  // The next pose is a new move: carry the current pose and its speed into it.
  inertialize(t) { this.pending = Math.max(this.pending || 0, t); }

  crouch(amount, secs) { this.brace = amount; this.braceT = secs; }
  land(strength = 1) { this.brace = 0; this.braceT = 0; this.dip.v += 9 * strength; }

  // A blow pushing along (dx, dz). The middle gives way first and the head and arms whip after.
  hit(dx, dz, strength = 0.5) {
    const l = Math.hypot(dx, dz);
    if (l < 1e-4) return;
    dx /= l; dz /= l;
    const k = clamp(strength, 0, 1.4), side = (Math.random() - 0.5) * 0.5;
    const x = dx - dz * side, z = dz + dx * side;
    // Turn that throws the top of the body against the push.
    this.hx.v += -z * 9 * k; this.hz.v += x * 9 * k;
    this.px.v += dx * 3.2 * k; this.pz.v += dz * 3.2 * k;
    this.dip.v += 1.6 * k;
    // Quick hits add up only so far.
    for (const [sp, m] of [[this.hx, 11], [this.hz, 11], [this.px, 4], [this.pz, 4]]) sp.v = clamp(sp.v, -m, m);
  }

  // Overhead slam that lands `hitIn` seconds from now. Returns how long it all takes.
  slam(hitIn) {
    hitIn = Number.isFinite(hitIn) ? Math.max(0.05, hitIn) : 0.15;
    this.swing = null;
    this.slamming = { t: 0, hit: hitIn, landed: false, pose: slamPose(0, hitIn) };
    return hitIn + SLAM_HOLD + SLAM_RISE;
  }

  attack({ strikeIn, end, big, ranged, aim, move = "attack" }) {
    this.slamming = null;
    this.swing = { t: 0, strikeIn, end, amp: ranged ? 0 : big ? 1.25 : 1, aim, big, move };
    if (big && !ranged) this.crouch(0.32, strikeIn * 0.6);
  }

  // ----- every frame, after the clips -----
  apply(dt) {
    const av = this.av, b = this.body, h = av.height;
    // Leaping: the body is off the floor until lift returns to zero.
    if (this.wasUp > 0.3 && this.lift < 0.05) this.land(1.25);
    this.wasUp = this.lift > 0.05 ? Math.max(this.wasUp, this.lift) : 0;
    if (this.braceT > 0 && (this.braceT -= dt) <= 0) this.brace = 0;
    const dip = clamp(this.dip.step(dt, this.brace), -0.25, 1);
    const hx = clamp(this.hx.step(dt), -0.75, 0.75), hz = clamp(this.hz.step(dt), -0.75, 0.75);
    const px = this.px.step(dt), pz = this.pz.step(dt);

    // Lean, in the character's own directions.
    const sy = Math.sin(this.yaw), cy = Math.cos(this.yaw);
    const aF = this.acc.x * sy + this.acc.z * cy, aS = this.acc.x * cy - this.acc.z * sy;
    const vF = this.vel.x * sy + this.vel.z * cy;
    const heavy = clamp(2.3 / h, 0.45, 1.15); // big things lean less
    const k = 1 - Math.exp(-dt * 9);
    this.leanX += (clamp(aF * 0.007 + vF * 0.014, -0.2, 0.24) * heavy - this.leanX) * k;
    this.leanZ += (clamp(-aS * 0.011, -0.24, 0.24) * heavy - this.leanZ) * k;
    const lagYaw = clamp(this.lagYaw.step(dt, -this.yawRate * 0.07), -0.6, 0.6);
    const lagX = clamp(this.lagX.step(dt, -aF * 0.012 - vF * 0.02), -0.6, 0.6);
    const lagZ = clamp(this.lagZ.step(dt, aS * 0.016), -0.6, 0.6);
    const Z = this.slamming;
    if (Z) {
      // On the move again: get up sooner.
      Z.t += Z.t > Z.hit && av.root && this.speed > 0.8 ? dt * 2.5 : dt;
      if (!Z.landed && Z.t >= Z.hit) { Z.landed = true; this.dip.v += 5; }
      if (Z.t >= Z.hit + SLAM_HOLD + SLAM_RISE) this.slamming = null;
      else slamPose(Z.t, Z.hit, Z.pose);
    }
    const S = this.swing;
    if (S && (S.t += dt) > S.end + 0.3) this.swing = null;

    const R = this.rig;
    if (R) {
      this.readRaw();
      if (av.detail === false) {
        // Too far away to see: just the clip, and be ready to pick up smoothly.
        this.p1.set(this.raw); this.p2.set(this.raw); this.hip1.copy(this.hipRaw);
        this.pending = 0; this.inert = null;
        if (this.feet) for (const f of this.feet) { f.lock = null; f.off.set(0, 0, 0); f.step = 0; }
        return;
      }
      this.settle(dt);
    }
    b.rotation.x += this.leanX; b.rotation.z += this.leanZ;

    if (!R?.human) {
      // No arms and legs to work with: the whole body takes the blow and the crouch.
      const u = (this.vecInRoot(hx, hz, _v)); // same turn, seen from the character
      b.rotation.x -= u.x * 0.55; b.rotation.z -= u.z * 0.55;
      if (this.slamming) {
        // Creatures rear up and drop their weight.
        const f = this.slamming.pose.fold * this.slamming.pose.w;
        b.rotation.x += f < 0 ? f * 1.5 : f * 0.16; b.position.y += Math.max(0, -f) * h * 0.55;
      }
      const squash = clamp(dip, -0.2, 1) * 0.16;
      b.scale.set(b.scale.x * (1 + squash * 0.5), b.scale.y * (1 - squash), b.scale.z * (1 + squash * 0.5));
      if (R) this.chains(lagYaw, lagX, lagZ);
      const P = av.parts;
      if (P?.cape) { P.cape.rotation.x += clamp(-lagX, -0.1, 0.5); P.cape.rotation.z += lagZ * 0.6; }
      if (P?.tail) P.tail.rotation.y += lagYaw;
      applyCreatureMotion(this.creatureRig, S, av.time);
      return;
    }
    this.humanoid(dt, { dip, hx, hz, px, pz, lagYaw, lagX, lagZ, S });
    this.chains(lagYaw, lagX, lagZ);
    applyCreatureMotion(this.creatureRig, S, av.time);
  }

  // World-space x/z turned into the character's own x/z.
  vecInRoot(x, z, out) {
    const s = Math.sin(this.yaw), c = Math.cos(this.yaw);
    return out.set(x * c - z * s, 0, x * s + z * c);
  }

  // Inertialization: fade out the gap between the old pose and the new clip along a curve that
  // starts at the old pose's own speed (Bollo, "Inertialization", GDC 2018).
  settle(dt) {
    const B = this.rig.bones, O = this.off;
    if (this.pending) {
      const T = this.pending; this.pending = 0;
      for (let i = 0; i < B.length; i++) {
        _q.fromArray(this.raw, i * 4).invert();
        _q2.fromArray(this.p1, i * 4).multiply(_q);
        if (_q2.w < 0) _q2.set(-_q2.x, -_q2.y, -_q2.z, -_q2.w);
        const s = Math.hypot(_q2.x, _q2.y, _q2.z), ang = 2 * Math.atan2(s, _q2.w), j = i * 6;
        if (s < 1e-4) { O[j + 3] = 0; continue; }
        O[j] = _q2.x / s; O[j + 1] = _q2.y / s; O[j + 2] = _q2.z / s; O[j + 3] = ang;
        // Speed of that gap along the same axis.
        _q3.fromArray(this.p2, i * 4).multiply(_q);
        if (_q3.w < 0) _q3.set(-_q3.x, -_q3.y, -_q3.z, -_q3.w);
        const before = 2 * Math.atan2(_q3.x * O[j] + _q3.y * O[j + 1] + _q3.z * O[j + 2], _q3.w);
        const v = clamp((ang - before) / Math.max(dt, 1 / 120), -20, 0);
        O[j + 4] = v; O[j + 5] = v < 0 ? Math.min(T, (-5 * ang) / v) : T;
      }
      if (this.hip) this.hipOff.subVectors(this.hip1, this.hipRaw);
      this.inert = { t: 0, T };
    }
    const I = this.inert;
    if (I) {
      I.t += dt;
      for (let i = 0; i < B.length; i++) {
        const j = i * 6, x0 = O[j + 3], T = O[j + 5];
        if (!x0 || I.t >= T) continue;
        B[i].quaternion.premultiply(_q.setFromAxisAngle(_v.set(O[j], O[j + 1], O[j + 2]), fadeCurve(x0, O[j + 4], T, I.t)));
      }
      if (this.hip) this.hip.position.addScaledVector(this.hipOff, fadeCurve(1, 0, I.T, Math.min(I.t, I.T)));
      if (I.t >= I.T) this.inert = null;
    }
    const t = this.p2; this.p2 = this.p1; this.p1 = t;
    for (let i = 0; i < B.length; i++) B[i].quaternion.toArray(this.p1, i * 4);
    if (this.hip) this.hip1.copy(this.hip.position);
  }

  chains(yaw, x, z) {
    if (!this.rig.chains.length) return;
    const c = Math.cos(this.yaw), s = Math.sin(this.yaw), t = this.av.time;
    for (const chain of this.rig.chains) {
      this.body.updateWorldMatrix(true, false);
      chain[0].parent.updateWorldMatrix(true, false);
      const n = chain.length;
      chain.forEach((b, i) => {
        refresh(b);
        const w = (0.5 + (0.6 * i) / n) / Math.sqrt(n), wave = Math.sin(t * 2.4 - i * 0.9) * 0.03;
        rotateWorld(b, _q.setFromAxisAngle(UP, (yaw + wave) * w));
        rotateWorld(b, _q.setFromAxisAngle(_v.set(c, 0, -s), -x * w));
        rotateWorld(b, _q.setFromAxisAngle(_v.set(s, 0, c), z * w));
      });
    }
  }

  humanoid(dt, m) {
    const { by, spine, legs } = this.rig, av = this.av, hips = by.Hips;
    const s = Math.sin(this.yaw), c = Math.cos(this.yaw);
    const right = this._r ||= new THREE.Vector3(), fwd = this._f ||= new THREE.Vector3();
    right.set(c, 0, -s); fwd.set(s, 0, c); // +X and forward, in the world
    av.root.updateMatrixWorld(true);
    const legLen = worldPos(legs[0].up, _a).distanceTo(worldPos(legs[0].low, _b)) + _b.distanceTo(worldPos(legs[0].foot, _c));

    // Where the clip puts each ankle, before the hips move.
    legs.forEach((L, i) => { worldPos(L.foot, this.feet[i].want); worldQuat(L.foot, this.feet[i].q); });
    worldPos(hips, _a);
    const hipX = _a.x, hipZ = _a.z;

    const hipTurn = this.turn * this.loco;
    // Counter-rotation: the hips follow the leading leg, the shoulders go the other way.
    let gait = 0;
    if (this.loco > 0.02) {
      const lead = (this.feet[0].want.x - this.feet[1].want.x) * s + (this.feet[0].want.z - this.feet[1].want.z) * c;
      gait = clamp(lead / (legLen * 1.1), -1, 1) * this.loco * (m.S ? 0.3 : 1);
    }
    // Kinetic chain: coil, then let go from the ground up. Each part goes a beat after the last.
    const chain = (lead) => (m.S ? coil(m.S, lead) * m.S.amp : 0);
    let pitch = 0;
    if (m.S?.aim) {
      // Aim the blow at the target's middle: down at goblins, up at giants.
      const near = smooth(1 - Math.abs(m.S.t - m.S.strikeIn) / 0.22);
      pitch = m.S.aim * near;
    }

    // Hips: knocked by a blow, lowered by a crouch, landing or long stride.
    const long = Math.max(0, this.warp - 1) * 0.1 * this.loco;
    const Z = this.slamming?.pose;
    const drop = clamp(m.dip * 0.42 + long + (Z ? (Z.drop + (this.weapons?.length ? 0 : 0.14 * Z.down)) * Z.w : 0), -0.03, 0.6) * legLen + this.sink * legLen;
    hips.parent.updateWorldMatrix(false, false);
    _v.set(_a.x + m.px * 0.28 * legLen, _a.y - drop, _a.z + m.pz * 0.28 * legLen);
    hips.position.copy(hips.parent.worldToLocal(_v));
    refresh(hips);
    // Left foot leading (+X side) turns the hips toward -Y.
    const hipYaw = hipTurn - gait * 0.13 + chain(0.075) * 0.16;
    rotateWorld(hips, _q.setFromAxisAngle(UP, hipYaw));
    // Bend forward over a crouch so the weight stays over the feet.
    const fold = Math.max(0, m.dip) * 0.42 + pitch + (Z ? Z.fold * Z.w : 0);
    const n = spine.length || 1;
    const square = Z ? -this.chestYaw(by, right, fwd) * Z.w : 0; // both shoulders behind the blow
    const twist = square - hipTurn + gait * 0.27 + chain(0.03) * 0.2;
    const bend = Math.hypot(m.hx, m.hz);
    spine.forEach((b) => {
      refresh(b);
      rotateWorld(b, _q.setFromAxisAngle(UP, twist / n));
      if (fold) rotateWorld(b, _q.setFromAxisAngle(right, fold / n));
      if (bend > 0.002) rotateWorld(b, _q.setFromAxisAngle(_v.set(m.hx / bend, 0, m.hz / bend), (bend * 0.95) / n));
    });
    refresh(by.neck);
    if (bend > 0.002) rotateWorld(by.neck, _q.setFromAxisAngle(_v.set(m.hx / bend, 0, m.hz / bend), bend * 0.45));
    // The head keeps its eyes up through a crouch, holds against the shoulders and turns late.
    refresh(by.Head);
    rotateWorld(by.Head, _q.setFromAxisAngle(right, -fold * 0.7));
    rotateWorld(by.Head, _q.setFromAxisAngle(UP, -gait * 0.12 + m.lagYaw * 0.55));
    for (let i = 0; i < 2; i++) {
      const S = SIDES[i], sh = by[`${S}Shoulder`], arm = by[`${S}Arm`], fore = by[`${S}ForeArm`], hand = by[`${S}Hand`];
      if (sh) refresh(sh);
      refresh(arm);
      if (bend > 0.002) rotateWorld(arm, _q.setFromAxisAngle(_v.set(m.hx / bend, 0, m.hz / bend), bend * 0.7));
      if (!m.S) {
        rotateWorld(arm, _q.setFromAxisAngle(right, -m.lagX * 0.35));
        rotateWorld(arm, _q.setFromAxisAngle(fwd, m.lagZ * 0.35));
      }
      refresh(fore);
      if (!m.S) rotateWorld(fore, _q.setFromAxisAngle(right, -m.lagX * 0.3));
      refresh(hand);
    }

    if (this.info.ground) this.plant(dt, legLen, hipX, hipZ, fwd);
    else for (const L of legs) { refresh(L.up); refresh(L.low); refresh(L.foot); }
    if (Z) this.slamArms(Z, by, right, fwd);
    if (this.staff) this.carryStaff(dt, by, right, fwd);
    if (this.guard) this.guard.floor = av.root.position.y - (this.lift || 0);
    this.guard?.update(dt, !!Z && Z.w > 0.6, !!this.swing);
    if (this.grip) this.holdWeapon(dt, by, fwd);
  }

  // Foot locking, stride warping and the heel-to-toe roll, solved with leg IK.
  plant(dt, legLen, hipX, hipZ, fwd) {
    const { legs } = this.rig, scale = this.scale();
    const floor = this.av.root.position.y - (this.lift || 0);
    const up = this.lift > 0.05 || this.av.hover > 0;
    const walking = this.striding && this.loco > 0.3 && this.info.run;
    const dirX = Math.sin(this.yaw + this.turn), dirZ = Math.cos(this.yaw + this.turn);
    const ct = Math.cos(this.turn * this.loco), st = Math.sin(this.turn * this.loco);
    const fade = Math.exp(-dt * 13);
    const pole = this._pole ||= new THREE.Vector3();
    let short = 0; // how much lower the hips must be for the planted feet to reach
    legs.forEach((L, i) => {
      refresh(L.up);
      const F = this.feet[i], T = F.want;
      // Swing the clip's step around to the travel direction, then stretch it along that line.
      let ox = T.x - hipX, oz = T.z - hipZ;
      const rx = ox * ct + oz * st, rz = -ox * st + oz * ct;
      ox = rx; oz = rz;
      const along = ox * dirX + oz * dirZ, more = (this.warp - 1) * this.loco * along;
      T.x = hipX + ox + dirX * more; T.z = hipZ + oz + dirZ * more;
      const low = floor + (this.info.ground[i] * scale + this.body.position.y * this.av.root.scale.y);
      let roll = 0, lifted = 0;
      if (up) {
        // In the air: knees come up, highest at the top of the leap.
        F.lock = null; F.off.multiplyScalar(fade);
        T.y += Math.min(0.32, this.lift * 0.14) * legLen * (i ? 1 : 0.7);
      } else {
        const g = walking ? this.footDown(i) : null;
        const down = g ? g.down && !this.treadmill : T.y < low + legLen * 0.1;
        if (g && !this.swing) {
          // Heel lands first with the toes up, then rolls flat; the push-off comes from the clip.
          roll = -0.3 * (1 - smooth(g.since / 0.12)) * (g.since < 0.12 ? 1 : 0) * lerp(1, 0.5, this.runK) * this.loco;
        }
        if (F.step > 0) {
          F.step -= dt;
          lifted = Math.sin(clamp(1 - F.step / 0.17, 0, 1) * PI) * legLen * 0.13;
          F.off.multiplyScalar(Math.exp(-dt * 20));
        } else if (down && !this.treadmill) {
          if (!F.lock) F.lock = new THREE.Vector3(T.x + F.off.x, 0, T.z + F.off.z);
          const dx = F.lock.x - T.x, dz = F.lock.z - T.z, far = Math.hypot(dx, dz);
          const slack = legLen * (g ? 0.4 : 0.2);
          if (far > slack && (g || !(this.feet[1 - i].step > 0.05))) {
            // Too far from the body to keep standing on: take a step.
            F.lock = null; F.off.set(dx, 0, dz);
            if (!g) F.step = 0.17;
          } else {
            const k = far > slack * 1.8 ? (slack * 1.8) / far : 1;
            F.off.set(dx * k, 0, dz * k);
            if (k < 1) F.lock.set(T.x + F.off.x, 0, T.z + F.off.z);
          }
        } else { F.lock = null; F.off.multiplyScalar(fade); }
        T.x += F.off.x; T.z += F.off.z;
        T.y = Math.max(T.y + lifted, low - legLen * 0.01);
        if (F.lock) {
          worldPos(L.up, _a);
          const flat = Math.hypot(T.x - _a.x, T.z - _a.z), full = legLen * 0.985;
          const tall = Math.sqrt(Math.max(0.09 * full * full, full * full - flat * flat)), over = _a.y - T.y - tall;
          if (over > 0) {
            short = Math.max(short, over / legLen + this.sink);
            // Whatever the hips can't make up, the heel does: it peels off behind the body.
            if ((T.x - _a.x) * dirX + (T.z - _a.z) * dirZ < 0) T.y += over;
          } else short = Math.max(short, this.sink + over / legLen);
        }
      }
      refresh(L.low); refresh(L.foot);
      pole.copy(fwd).addScaledVector(UP, 0.1);
      solveTwoBone(L.up, L.low, L.foot, T, pole);
      // Keep the sole at the angle the clip had, turned with the legs.
      _q.setFromAxisAngle(UP, this.turn * this.loco).multiply(F.q);
      if (roll) _q.premultiply(ikQ.setFromAxisAngle(_v.set(dirZ, 0, -dirX), roll));
      setWorldQuat(L.foot, _q3.copy(_q).clone());
      if (L.toe) refresh(L.toe);
    });
    this.sink += (clamp(short, 0, 0.13) - this.sink) * (1 - Math.exp(-dt * 14));
  }

  // How far the shoulders are turned from the way the character faces (left is positive).
  chestYaw(by, right, fwd) {
    refresh(by.LeftArm.parent); refresh(by.RightArm.parent); refresh(by.LeftArm); refresh(by.RightArm);
    const across = _v.subVectors(worldPos(by.LeftArm, _a), worldPos(by.RightArm, _c)); // left shoulder is on +X
    return Math.atan2(-across.dot(fwd), across.dot(right));
  }

  // Both hands overhead, then down in an arc. The weapon's head meets the floor.
  slamArms(Z, by, right, fwd) {
    const held = this.weapons?.find((w) => !/shield/i.test(w.weapon)), main = held?.bone === "LeftHand" ? "Left" : "Right";
    const mid = worldPos(by.LeftArm, new THREE.Vector3()).add(worldPos(by.RightArm, _a)).multiplyScalar(0.5);
    const floor = this.av.root.position.y;
    const reach = worldPos(by.RightArm, _a).distanceTo(worldPos(by.RightForeArm, _b)) + _b.distanceTo(worldPos(by.RightHand, _c));
    const dir = (a, out) => out.copy(UP).multiplyScalar(Math.cos(a)).addScaledVector(fwd, Math.sin(a));
    const grip = dir(held ? Z.arms : lerp(Z.arms, 2.65, Z.down), new THREE.Vector3()).multiplyScalar(reach * 0.93).add(mid), low = reach * 0.16;
    if (grip.y < floor + low) grip.y = floor + low; // knuckles stop at the stone
    const shaft = dir(Z.shaft, new THREE.Vector3()), palm = new THREE.Vector3();
    for (const S of [main, main === "Left" ? "Right" : "Left"]) {
      const arm = by[`${S}Arm`], fore = by[`${S}ForeArm`], hand = by[`${S}Hand`], side = S === "Left" ? 1 : -1;
      const at = worldPos(hand, new THREE.Vector3()), spot = grip.clone().addScaledVector(right, side * reach * (held ? 0.05 : 0.13));
      if (held && S !== main) spot.addScaledVector(shaft, -0.14 * reach);
      const pole = (this._elbow ||= new THREE.Vector3()).copy(right).multiplyScalar(side).addScaledVector(fwd, -0.3);
      solveTwoBone(arm, fore, hand, at.lerp(spot, Z.w), pole);
      if (S === main) {
        let tilt = Z.shaft;
        if (held && Z.down > 0) {
          // Tip the weapon so its head just touches the floor from where the hand really is.
          const size = held.node.getWorldScale(_s).x, len = held.tip * size, above = (held.node.updateWorldMatrix(true, false), worldPos(held.node, _c)).y - floor - 0.02 * this.av.height - held.head * size * 0.75;
          tilt = lerp(tilt, PI / 2 + Math.asin(clamp(above / len, -0.1, 0.8)), Z.down);
        }
        dir(tilt, shaft); dir(tilt + PI / 2, palm);
      }
      // Thumb side (+Z) along the shaft, fingers (+Y) round the front.
      _q.setFromRotationMatrix(_m.makeBasis(_v2.crossVectors(palm, shaft), palm, shaft));
      setWorldQuat(hand, worldQuat(hand, new THREE.Quaternion()).slerp(_q, Z.w));
    }
  }

  // Between swings a staff is carried upright in front of the shoulder, not laid across the belly.
  carryStaff(dt, by, right, fwd) {
    const T = this.staff, S = T.side;
    const busy = this.swing || this.slamming;
    T.w += ((busy ? 0 : 1) - T.w) * (1 - Math.exp(-dt * (busy ? 22 : 7)));
    if (T.w < 0.02) return;
    // Go by where the chest faces: a clip can turn it well away from the feet.
    const yaw = this.chestYaw(by, right, fwd), cs = Math.cos(yaw), sn = Math.sin(yaw), f0 = _b.copy(fwd);
    fwd = (this._cf ||= new THREE.Vector3()).copy(fwd).multiplyScalar(cs).addScaledVector(right, sn);
    right = (this._cr ||= new THREE.Vector3()).copy(right).multiplyScalar(cs).addScaledVector(f0, -sn);
    const arm = by[`${S}Arm`], fore = by[`${S}ForeArm`], hand = by[`${S}Hand`];
    const at = worldPos(hand, new THREE.Vector3()), sh = worldPos(arm, _a), reach = sh.distanceTo(worldPos(fore, _b)) + _b.distanceTo(at);
    const spot = (this._spot ||= new THREE.Vector3()).copy(sh).addScaledVector(UP, -0.5 * reach)
      .addScaledVector(fwd, 0.55 * reach).addScaledVector(right, (S === "Right" ? -0.3 : 0.3) * reach); // the right hand is on -X
    solveTwoBone(arm, fore, hand, spot.lerp(at, 1 - T.w), (this._elbow ||= new THREE.Vector3()).copy(fwd).multiplyScalar(-0.6).sub(UP));
    // The staff runs along the hand's +Z (thumb side) and the fingers along +Y: thumb up, fist following the forearm.
    const up = _v3.copy(UP).addScaledVector(fwd, 0.12).normalize();
    const along = _v.subVectors(worldPos(hand, _c), worldPos(fore, _b)).addScaledVector(fwd, 0.2 * reach);
    along.addScaledVector(up, -along.dot(up)).normalize();
    _q.setFromRotationMatrix(_m.makeBasis(_v2.crossVectors(along, up), along, up));
    setWorldQuat(hand, worldQuat(hand, new THREE.Quaternion()).slerp(_q, T.w));
  }

  // Hand IK: the free hand closes on the shaft when the clip already brings it close.
  holdWeapon(dt, by, fwd) {
    const G = this.grip, S = G.hand;
    const arm = by[`${S}Arm`], fore = by[`${S}ForeArm`], hand = by[`${S}Hand`];
    G.weapon.updateWorldMatrix(true, false);
    const at = worldPos(hand, _c), reach = worldPos(arm, _a).distanceTo(worldPos(fore, _b)) + _b.distanceTo(at);
    // Nearest point on the shaft, clear of the other hand.
    const p0 = worldPos(G.weapon, this._g0 ||= new THREE.Vector3());
    const dir = (this._g1 ||= new THREE.Vector3()).set(0, 1, 0).transformDirection(G.weapon.matrixWorld);
    let t = _v.subVectors(at, p0).dot(dir);
    const gap = reach * 0.22;
    if (Math.abs(t) < gap) t = t < 0 ? -gap : gap;
    t = clamp(t, -gap * 1.3, reach * 0.8);
    const spot = p0.addScaledVector(dir, t);
    const far = spot.distanceTo(at) / reach;
    const want = this.loco > 0.5 && !this.swing ? 0 : smooth((0.5 - far) / 0.2);
    G.w += (want - G.w) * (1 - Math.exp(-dt * 12));
    if (G.w < 0.02) return;
    const q = worldQuat(hand, new THREE.Quaternion());
    spot.lerpVectors(at, spot, G.w);
    solveTwoBone(arm, fore, hand, spot, (this._elbow ||= new THREE.Vector3()).copy(fwd).multiplyScalar(-0.4).sub(UP));
    setWorldQuat(hand, q);
  }
}

// ---------- the overhead slam ----------
export const SLAM_HOLD = 0.34, SLAM_RISE = 0.62; // seconds down on the floor, then getting up
// Where the body is `t` seconds into a slam that lands at `hit`. Angles are from straight up,
// forwards positive. w = how much of the slam shows over the idle.
export function slamPose(t, hit, out = {}) {
  hit = Number.isFinite(hit) ? Math.max(0.05, hit) : 0.15;
  const drop = Math.min(hit * 0.5, clamp(hit * 0.19, 0.13, 0.2)), fall = hit - drop, up = Math.min(hit * 0.46, 0.55);
  const raise = smooth(t / up), wait = smooth((t - up) / Math.max(0.05, fall - up));
  const k = clamp((t - fall) / drop, 0, 1), s = k ** 2.1; // slow to start, fastest as it lands
  const rise = smooth((t - hit - SLAM_HOLD) / SLAM_RISE);
  out.w = smooth(t / Math.min(0.26, up)) * (1 - rise);
  out.arms = lerp(lerp(1.3, -0.24, raise) - wait * 0.14, 2.2, s);
  out.shaft = lerp(lerp(0.5, -1.05, raise) - wait * 0.3, 1.75, k ** 2.7); // the head trails the hands
  out.fold = lerp(lerp(0, -0.24, raise) - wait * 0.1, 1.12, s);
  out.drop = lerp(lerp(0.06, -0.02, raise), 0.38, s);
  out.down = k ** 4;
  return out;
}

// -1 while coiling, whips to +1 through the strike, then relaxes. `lead` = seconds early.
function coil(S, lead) {
  const tau = S.t - S.strikeIn + lead, w = Math.max(0.12, S.strikeIn);
  if (tau < -0.1) return -Math.sin((PI / 2) * clamp((tau + w) / Math.max(0.02, w - 0.1), 0, 1));
  if (tau < 0.04) return -1 + 2 * smooth((tau + 0.1) / 0.14);
  return 1 - smooth((tau - 0.04) / 0.3);
}

export function fadeCurve(x0, v0, T, t) {
  if (t >= T || T <= 0) return 0;
  const a0 = Math.max(0, (-8 * v0 * T - 20 * x0) / (T * T)), T2 = T * T, T3 = T2 * T;
  const A = -(a0 * T2 + 6 * v0 * T + 12 * x0) / (2 * T3 * T2);
  const B = (3 * a0 * T2 + 16 * v0 * T + 30 * x0) / (2 * T2 * T2);
  const C = -(3 * a0 * T2 + 12 * v0 * T + 20 * x0) / (2 * T3);
  return ((((A * t + B) * t + C) * t + a0 / 2) * t + v0) * t + x0;
}

// ======================= ragdoll =======================
// The body goes limp from whatever pose it was in, keeps its speed, and is pushed by the last
// blow. For the first moment the muscles still hold, so it crumples instead of dropping flat.
const STICKS = [
  ["hips", "chest"], ["hips", "lu"], ["hips", "ru"], ["lu", "ru"], ["chest", "la"], ["chest", "ra"], ["la", "ra"],
  ["lu", "la"], ["ru", "ra"], ["lu", "ra"], ["ru", "la"], ["lu", "chest"], ["ru", "chest"],
  ["chest", "head"], ["la", "lf"], ["lf", "lh"], ["ra", "rf"], ["rf", "rh"], ["lu", "ll"], ["ll", "lt"], ["ru", "rl"], ["rl", "rt"],
];
// Keep these apart by at least this share of their starting distance, so limbs don't fold flat.
const APART = [["head", "la", 0.8], ["head", "ra", 0.8], ["head", "hips", 0.75], ["lu", "lt", 0.45], ["ru", "rt", 0.45], ["la", "lh", 0.4], ["ra", "rh", 0.4], ["ll", "rl", 0.35], ["lt", "rt", 0.3], ["lh", "hips", 0.5], ["rh", "hips", 0.5]];

export class Ragdoll {
  constructor(avatar, motion, push, isWall = null) {
    this.av = avatar; this.t = 0; this.acc = 0; this.isWall = isWall;
    const R = motion.rig, root = avatar.root;
    root.updateMatrixWorld(true);
    this.floor = root.position.y - (motion.lift || 0);
    if (!R?.human) { this.topple(avatar, motion, push); return; }
    this.rig = R;
    const by = R.by, h = avatar.height * root.scale.y;
    const src = { hips: by.Hips, chest: by.neck, head: by.head_end || by.Head, la: by.LeftArm, lf: by.LeftForeArm, lh: by.LeftHand, ra: by.RightArm, rf: by.RightForeArm, rh: by.RightHand, lu: by.LeftUpLeg, ll: by.LeftLeg, lt: by.LeftFoot, ru: by.RightUpLeg, rl: by.RightLeg, rt: by.RightFoot };
    this.p = {};
    const v = _v3.copy(motion.vel).multiplyScalar(0.6);
    for (const [k, b] of Object.entries(src)) {
      const x = worldPos(b, new THREE.Vector3());
      const high = clamp((x.y - this.floor) / h, 0, 1);
      const thick = (k === "hips" || k === "chest" ? 0.085 : k === "head" ? 0.07 : k === "la" || k === "ra" || k === "lu" || k === "ru" ? 0.065 : 0.035) * h;
      // The blow lands around the chest: the top is thrown further than the feet.
      const kick = new THREE.Vector3(push.x, 0, push.z).multiplyScalar(0.35 + high * 0.9).add(v);
      kick.y = push.y * (0.4 + high * 0.6);
      kick.x += (Math.random() - 0.5) * 0.5; kick.z += (Math.random() - 0.5) * 0.5;
      this.p[k] = { x, o: x.clone().addScaledVector(kick, -1 / 60), r: thick, s: x.clone() };
    }
    const P = this.p;
    // Held weapons fall with the hand instead of sinking through the floor.
    this.held = [];
    for (const w of motion.weapons || []) {
      const tip = w.node.localToWorld(new THREE.Vector3(0, w.tip, 0)), hand = w.bone === "LeftHand" ? "lh" : "rh";
      if (/shield/.test(w.weapon)) continue;
      P[`${hand}w`] = { x: tip, o: tip.clone(), r: 0.02 * h, s: tip.clone() };
      this.held.push([`${hand}`, `${hand}w`, hand === "lh" ? "lf" : "rf"]);
    }
    this.sticks = [...STICKS, ...this.held].map(([a, b]) => [P[a], P[b], P[a].x.distanceTo(P[b].x)]);
    this.apart = [...APART, ...this.held.map(([, w, f]) => [f, w, 0.75])].map(([a, b, k]) => [P[a], P[b], P[a].x.distanceTo(P[b].x) * k]);
    this.q0 = new Map(R.bones.map((b) => [b, worldQuat(b, new THREE.Quaternion())]));
    this.hipF = frame(P.lu.x, P.ru.x, P.hips.x, P.chest.x, new THREE.Quaternion()).invert();
    this.chF = frame(P.la.x, P.ra.x, P.hips.x, P.chest.x, new THREE.Quaternion()).invert();
    this.calm = 0;
  }

  step(dt) {
    if (!Number.isFinite(dt) || dt <= 0) return;
    this.acc = advancePhysics(this.acc, dt, (h) => {
      this.t += h;
      if (!this.p) this.fall(h);
      else if (this.calm <= 25) this.tick();
    });
    if (!this.p) return;
    const sh = this.av.shadow, sy = sh.position.y;
    this.av.root.worldToLocal(sh.position.copy(this.p.hips.x)); sh.position.y = sy;
    if (this.calm > 25) return; // lying still
    this.pose();
  }

  tick() {
    const P = this.p, all = Object.values(P), h2 = 1 / 3600;
    const hold = Math.max(0, 1 - this.t / 0.3) * 0.1; // muscles
    let moved = 0;
    const base = P.hips;
    for (const q of all) {
      q.startX = q.x.x; q.startZ = q.x.z;
      const vx = (q.x.x - q.o.x) * 0.985, vy = (q.x.y - q.o.y) * 0.99, vz = (q.x.z - q.o.z) * 0.985;
      q.o.copy(q.x);
      q.x.x += vx; q.x.y += vy - 17 * h2; q.x.z += vz;
      if (hold && q !== base) q.x.lerp(_v.copy(q.s).sub(base.s).add(base.x), hold);
    }
    for (let i = 0; i < 7; i++) {
      for (const [a, b, d] of this.sticks) pull(a, b, d);
      for (const [a, b, d] of this.apart) if (a.x.distanceToSquared(b.x) < d * d) pull(a, b, d);
      for (const q of all) if (q.x.y < this.floor + q.r) q.x.y = this.floor + q.r;
    }
    for (const q of all) {
      if (q.x.y <= this.floor + q.r + 1e-3) { q.o.x += (q.x.x - q.o.x) * 0.3; q.o.z += (q.x.z - q.o.z) * 0.3; if (q.o.y > q.x.y) q.o.y = q.x.y + (q.x.y - q.o.y) * 0.15; }
      if (this.isWall) {
        const blocked = slideXZ(q.x, q.startX, q.startZ, q.x.x, q.x.z, this.isWall);
        if (blocked & 1) q.o.x = q.x.x;
        if (blocked & 2) q.o.z = q.x.z;
      }
      moved = Math.max(moved, q.x.distanceToSquared(q.o));
    }
    this.calm = this.t > 0.6 && moved < 2e-5 ? this.calm + 1 : 0;
  }

  // Turn the bones to match the points.
  pose() {
    const P = this.p, { by, spine } = this.rig, q0 = this.q0;
    const dH = (this._dh ||= new THREE.Quaternion()), dC = (this._dc ||= new THREE.Quaternion());
    frame(P.lu.x, P.ru.x, P.hips.x, P.chest.x, dH).multiply(this.hipF);
    frame(P.la.x, P.ra.x, P.hips.x, P.chest.x, dC).multiply(this.chF);
    const set = (b, d) => { refresh(b); setWorldQuat(b, _q.copy(d).multiply(q0.get(b)).clone()); };
    by.Hips.parent.updateWorldMatrix(true, false);
    by.Hips.position.copy(by.Hips.parent.worldToLocal(_v.copy(P.hips.x)));
    set(by.Hips, dH);
    spine.forEach((b, i) => set(b, _q2.slerpQuaternions(dH, dC, (i + 1) / spine.length).clone()));
    const limb = (b, from, to, d) => {
      _v.subVectors(to.s, from.s).normalize().applyQuaternion(d);
      _v2.subVectors(to.x, from.x).normalize();
      const nd = new THREE.Quaternion().setFromUnitVectors(_v, _v2).multiply(d);
      set(b, nd);
      return nd;
    };
    const dN = limb(by.neck, P.chest, P.head, dC);
    set(by.Head, dN);
    for (const [S, a, f, h, u, l, t] of [["Left", "la", "lf", "lh", "lu", "ll", "lt"], ["Right", "ra", "rf", "rh", "ru", "rl", "rt"]]) {
      if (by[`${S}Shoulder`]) set(by[`${S}Shoulder`], dC);
      const d1 = limb(by[`${S}Arm`], P[a], P[f], dC), d2 = limb(by[`${S}ForeArm`], P[f], P[h], d1);
      const hand = `${h}w`;
      if (P[hand]) limb(by[`${S}Hand`], P[h], P[hand], d2);
      else set(by[`${S}Hand`], d2);
      const d3 = limb(by[`${S}UpLeg`], P[u], P[l], dH), d4 = limb(by[`${S}Leg`], P[l], P[t], d3);
      set(by[`${S}Foot`], d4);
    }
  }

  // Creatures without a human skeleton: knocked back, tipped over (spiders onto their backs).
  topple(avatar, motion, push) {
    const b = avatar.body;
    this.v = new THREE.Vector3(push.x, push.y + 2.2, push.z).multiplyScalar(0.8);
    this.y0 = b.position.y; this.y = 0;
    this.drop = (avatar.hover || 0) * avatar.height; // flyers fall out of the air
    // Long bodies end up on their side; wide ones (spiders, moths, toads) on their back.
    const yaw = avatar.root.rotation.y;
    avatar.root.rotation.y = 0; avatar.root.updateMatrixWorld(true);
    const box = avatar.bounds();
    this.flip = box.max.x - box.min.x > (box.max.y - box.min.y) * 1.15;
    avatar.root.rotation.y = yaw;
    this.side = Math.random() < 0.5 ? -1 : 1;
    this.r0 = b.rotation.clone(); this.b0 = b.position.clone();
    // How far to raise the body so it lies on the floor, not in it: tip it over, measure, tip it back.
    b.rotation.z = this.r0.z + this.side * (this.flip ? PI : 1.45);
    avatar.root.updateMatrixWorld(true);
    // Four-legged bodies rest on their ribs, not on whichever paw hangs lowest.
    const ribs = this.flip ? [] : (motion.rig?.bones || []).filter((x) => /^(spine|hips|chest)/.test(x.name));
    const low = ribs.length ? Math.min(...ribs.map((x) => worldPos(x, _a).y)) - avatar.height * 0.17 : avatar.bounds().min.y;
    this.wide = this.floor + this.drop + 0.02 - low;
    b.rotation.copy(this.r0);
    this.k = 0;
  }

  fall(dt) {
    const root = this.av.root, b = this.av.body;
    this.v.y -= 17 * dt; this.y += this.v.y * dt;
    if (this.y <= -this.drop) { this.y = -this.drop; this.v.y = Math.abs(this.v.y) > 1.5 ? -this.v.y * 0.25 : 0; const f = Math.exp(-dt * 7); this.v.x *= f; this.v.z *= f; }
    const x = root.position.x, z = root.position.z;
    const blocked = slideXZ(root.position, x, z, x + this.v.x * dt, z + this.v.z * dt, this.isWall);
    if (blocked & 1) this.v.x = 0;
    if (blocked & 2) this.v.z = 0;
    this.k = Math.min(1, this.k + dt / 0.42);
    const e = this.k * this.k * (3 - 2 * this.k) + Math.sin(this.k * PI) * 0.06;
    b.rotation.z = this.r0.z + this.side * e * (this.flip ? PI : 1.45);
    b.position.y = this.b0.y + (this.y + e * this.wide) / root.scale.y;
  }
}

function pull(a, b, d) {
  _v.subVectors(b.x, a.x);
  const l = _v.length() || 1e-5;
  _v.multiplyScalar(((l - d) / l) * 0.5);
  a.x.add(_v); b.x.sub(_v);
}

// A rotation from the left-right line and the spine.
function frame(l, r, lo, hi, out) {
  const x = _a.subVectors(l, r).normalize(), y = _b.subVectors(hi, lo);
  y.addScaledVector(x, -y.dot(x)).normalize();
  _c.crossVectors(x, y);
  return out.setFromRotationMatrix(_m.makeBasis(x, y, _c));
}
