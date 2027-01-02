// Magic attacks, in the order they happen: charge, core, trail, burst, reaction, sound,
// aftermath, numbers, and ash when one kills. Looks only: nothing here deals damage.
// Every particle on screen is one instanced draw call.
import * as THREE from "three";

// core: white-hot middle. hot/mid/deep: colours from the middle outwards, and as a particle ages.
// rise: how particles drift (up like fire, down like frost). num: damage-number colour.
export const ELEMENTS = {
  fire: { core: 0xfff4cc, hot: 0xffc04a, mid: 0xff6a1a, deep: 0xb81e06, rise: 2.6, num: "#ffb054", boom: "fire_boom", pitch: 0.95 },
  frost: { core: 0xffffff, hot: 0xc8f4ff, mid: 0x5ac8ff, deep: 0x1a5ac8, rise: -1.6, num: "#a8ecff", boom: "frost_boom", pitch: 1.3 },
  storm: { core: 0xffffff, hot: 0xd8f0ff, mid: 0x7ab8ff, deep: 0x3a4aff, rise: 0.4, num: "#c4e4ff", boom: "storm_boom", pitch: 1.2 },
  arcane: { core: 0xffffff, hot: 0xdcc8ff, mid: 0x9a6aff, deep: 0x4a1ac8, rise: 0.9, num: "#cbb4ff", boom: "arcane_boom", pitch: 1.1 },
  death: { core: 0xf4ffe8, hot: 0xb0ff9a, mid: 0x4ae06a, deep: 0x0a6a4a, rise: 1.3, num: "#a4ff96", boom: "death_boom", pitch: 0.8 },
  venom: { core: 0xfaffd8, hot: 0xd4ff6a, mid: 0x8ae02a, deep: 0x2a6a0a, rise: -0.6, num: "#cdff6e", boom: "death_boom", pitch: 0.9 },
  holy: { core: 0xffffff, hot: 0xfff0b0, mid: 0xffc84a, deep: 0xc87a1a, rise: 1.8, num: "#ffe08a", boom: "arcane_boom", pitch: 1.15 },
  blood: { core: 0xffe0d8, hot: 0xff7a6a, mid: 0xd8202a, deep: 0x5a0410, rise: 0.8, num: "#ff8478", boom: "death_boom", pitch: 0.85 },
};

// Which abilities are spells. Blades and plain arrows keep their own hit effects.
export const SPELLS = {
  arcane_bolt: "arcane", fireball: "fire", frost_nova: "frost", chain_lightning: "storm", meteor: "fire",
  ice_lance: "frost", time_warp: "arcane", arcane_orb: "arcane", cataclysm: "fire",
  consecrate: "holy",
  explosive_arrow: "fire", frost_arrow: "frost", starfall_barrage: "holy",
  grand_finale: "fire",
  death_grip: "death", death_coil: "death", blood_boil: "blood", remorseless_winter: "frost", corpse_explosion: "death", lichs_dominion: "death",
  soul_bolt: "death", bone_prison: "death", grave_blight: "venom", life_siphon: "blood", wailing_spirits: "death", bone_titan: "death",
};

const MAX_LIVE = 700, MAX_DRAWN = 1200;
const rnd = (a, b) => a + Math.random() * (b - a);
const clamp01 = (v) => Math.max(0, Math.min(1, v));

// Linear RGB of each colour, worked out once.
const PAL = {};
for (const k in ELEMENTS) {
  const E = ELEMENTS[k];
  PAL[k] = {};
  for (const c of ["core", "hot", "mid", "deep"]) { const v = new THREE.Color(E[c]); PAL[k][c] = [v.r, v.g, v.b]; }
}
const ASH = [0.05, 0.045, 0.045], ASH_LIGHT = [0.2, 0.185, 0.175];

export class Magic {
  constructor(scene) {
    this.live = [];
    this.pool = [];
    this.charges = [];
    this.falls = [];
    this.n = 0;       // quads written this frame
    this.time = 0;
    this.scale = 1;   // fewer particles on Low graphics
    const quad = new THREE.PlaneGeometry(2, 2);
    const g = new THREE.InstancedBufferGeometry();
    g.index = quad.index;
    g.setAttribute("position", quad.attributes.position);
    const attr = (name, size) => {
      const a = new THREE.InstancedBufferAttribute(new Float32Array(MAX_DRAWN * size), size);
      a.setUsage(THREE.DynamicDrawUsage);
      g.setAttribute(name, a);
      return a;
    };
    this.aPos = attr("iPos", 3); this.aDir = attr("iDir", 3); this.aCol = attr("iCol", 4); this.aDat = attr("iDat", 3);
    g.instanceCount = 0;
    this.geo = g;
    // Premultiplied blending: glow 1 adds light (fire), glow 0 covers what's behind it (ash).
    this.mesh = new THREE.Mesh(g, new THREE.ShaderMaterial({
      transparent: true, depthWrite: false, side: THREE.DoubleSide,
      blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor,
      vertexShader: `
        attribute vec3 iPos; attribute vec3 iDir; attribute vec4 iCol; attribute vec3 iDat;
        varying vec2 vP; varying vec4 vCol; varying vec2 vDat;
        void main() {
          vec4 mv = modelViewMatrix * vec4(iPos, 1.0);
          vec2 d = (modelViewMatrix * vec4(iDir, 0.0)).xy;
          float len = length(d);
          vec2 along = len > 1e-4 ? d / len : vec2(0.0, 1.0);
          vec2 across = vec2(-along.y, along.x);
          mv.xy += along * position.y * (iDat.x + len) + across * position.x * iDat.x;
          vP = position.xy; vCol = iCol; vDat = iDat.yz;
          gl_Position = projectionMatrix * mv;
        }`,
      fragmentShader: `
        varying vec2 vP; varying vec4 vCol; varying vec2 vDat;
        void main() {
          // taper 1: a tongue of flame, wide at the head and pointed at the tail.
          float w = mix(1.0, mix(0.12, 1.0, smoothstep(-1.0, 0.7, vP.y)), vDat.y);
          float r = length(vec2(vP.x / w, vP.y));
          float a = 1.0 - smoothstep(0.0, 1.0, r);
          a = a * a * vCol.a;
          if (a < 0.004) discard;
          gl_FragColor = vec4(vCol.rgb, 1.0);
          #include <tonemapping_fragment>
          #include <colorspace_fragment>
          gl_FragColor = vec4(gl_FragColor.rgb * a, a * (1.0 - vDat.x));
        }`,
    }));
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 5;
    scene.add(this.mesh);
  }

  // One quad this frame. dir stretches it. gain above 1 makes it bloom.
  quad(x, y, z, size, c, alpha, gain = 1, dx = 0, dy = 0, dz = 0, glow = 1, taper = 0) {
    if (this.n >= MAX_DRAWN) return;
    const i = this.n++, p = this.aPos.array, d = this.aDir.array, k = this.aCol.array, t = this.aDat.array;
    p[i * 3] = x; p[i * 3 + 1] = y; p[i * 3 + 2] = z;
    d[i * 3] = dx; d[i * 3 + 1] = dy; d[i * 3 + 2] = dz;
    k[i * 4] = c[0] * gain; k[i * 4 + 1] = c[1] * gain; k[i * 4 + 2] = c[2] * gain; k[i * 4 + 3] = alpha;
    t[i * 3] = size; t[i * 3 + 1] = glow; t[i * 3 + 2] = taper;
  }

  // A particle that lives on its own. o: vx vy vz, life, size, c0, c1, and optionally
  // rise, drag, stretch, glow, gain, grow, to (a function giving the point it is pulled into).
  spawn(x, y, z, o) {
    if (this.live.length >= MAX_LIVE) return;
    const p = this.pool.pop() || {};
    p.x = x; p.y = y; p.z = z; p.vx = o.vx || 0; p.vy = o.vy || 0; p.vz = o.vz || 0;
    p.life = p.max = o.life; p.size = o.size; p.c0 = o.c0; p.c1 = o.c1;
    p.rise = o.rise || 0; p.drag = o.drag || 0; p.stretch = o.stretch || 0; p.glow = o.glow ?? 1; p.gain = o.gain ?? 1.6;
    p.grow = o.grow || 0; p.wob = o.wob || 0; p.to = o.to || null; p.ph = Math.random() * 6.3;
    if (p.to) { p.ox = x; p.oy = y; p.oz = z; }
    this.live.push(p);
  }

  count(n) { const v = n * this.scale; return Math.floor(v) + (Math.random() < v % 1 ? 1 : 0); }

  // ---------- 1. Charge: pull the element out of the air into the hand ----------
  charge(at, el, dur, size = 0.3) {
    if (!(dur > 0.05)) return;
    // Many particles ask for this point every frame; work it out once.
    const v = new THREE.Vector3();
    let when = -1, point = null;
    const cached = () => { if (when !== this.time) { when = this.time; point = at(v); } return point; };
    this.charges.push({ at: cached, el, t: 0, dur, size, acc: 0 });
  }

  drawCharge(c, dt) {
    const P = PAL[c.el], o = c.at();
    if (!o) return;
    const k = clamp01(c.t / c.dur), R = 0.55 + c.size * 1.5;
    c.acc += dt * 70 * this.scale;
    while (c.acc >= 1) {
      c.acc--;
      const a = Math.random() * 6.283, b = rnd(-0.6, 1), r = R * rnd(0.9, 1.7), h = Math.sqrt(Math.max(0, 1 - b * b));
      this.spawn(o.x + Math.cos(a) * h * r, Math.max(0.1, o.y + b * r), o.z + Math.sin(a) * h * r,
        { to: c.at, life: Math.min(0.26, Math.max(0.1, c.dur - c.t + 0.04)), size: rnd(0.035, 0.075), c0: P.mid, c1: P.hot, stretch: 0.014, gain: 1.7 });
    }
    // Two crescents winding in around the hand.
    const spin = this.time * 15, r = R * (1 - k * 0.55);
    for (let s = 0; s < 2; s++) for (let i = 0; i < 7; i++) {
      const a = spin + s * Math.PI + i * 0.24, f = (i + 1) / 7;
      const x = Math.cos(a) * r, z = Math.sin(a) * r, y = Math.sin(a * 0.5 + s * 2) * r * 0.45;
      this.quad(o.x + x, o.y + y, o.z + z, 0.09 * f * (0.6 + k), i > 4 ? P.hot : P.mid, 0.65 * f * Math.min(1, k * 4), 1.3, -Math.sin(a) * 0.1, 0, Math.cos(a) * 0.1);
    }
    // 2. Core: the ball swells in the hand.
    this.core(o.x, o.y, o.z, c.size * (0.15 + 0.85 * k * k), c.el, k);
  }

  // ---------- 2. Core: white-hot middle, coloured shell, soft halo, never quite still ----------
  core(x, y, z, size, el, a = 1) {
    const P = PAL[el], dim = Math.min(1, 0.45 / size), f = 1 + Math.sin(this.time * 47 + x) * 0.08 + Math.sin(this.time * 31 + z) * 0.06;
    this.quad(x, y, z, size * 3 * f, P.mid, 0.2 * a * dim, 0.7);
    this.quad(x, y, z, size * 1.75 * f, P.mid, 0.85 * a * dim, 1.1);
    this.quad(x, y, z, size * 1.1, P.hot, 0.8 * a * dim, 1.1);
    this.quad(x, y, z, size * 0.6, P.core, a, 1.7);
  }

  // The moment it leaves the hand.
  release(o, dir, el, size = 0.3) {
    const P = PAL[el];
    this.flash(o.x, o.y, o.z, size * 1.9, P.mid, 0.1, 0.9);
    for (let i = this.count(9); i > 0; i--) {
      const s = rnd(1.5, 5);
      this.spawn(o.x, o.y, o.z, { vx: dir.x * s + rnd(-1.6, 1.6), vy: rnd(-0.4, 2), vz: dir.z * s + rnd(-1.6, 1.6), life: rnd(0.15, 0.4), size: rnd(0.04, 0.09), c0: P.hot, c1: P.deep, rise: ELEMENTS[el].rise, drag: 3, stretch: 0.03, gain: 2 });
    }
  }

  flash(x, y, z, size, c, life, gain = 1.8) { this.spawn(x, y, z, { life, size, c0: c, c1: c, grow: 0.6, gain }); }

  // ---------- 3. Trail: tongues of flame streaming behind the core ----------
  flight(pr, dt) {
    const P = PAL[pr.el], E = ELEMENTS[pr.el], s = pr.size;
    pr.age = (pr.age || 0) + dt;
    // It starts in the hand and eases onto its real path in the first moments.
    let x = pr.pos.x, y = pr.y, z = pr.pos.z;
    if (pr.hand && pr.age < 0.14) {
      const e = 1 - pr.age / 0.14;
      x += (pr.hand.x - pr.start.x) * e; y += (pr.hand.y - pr.y) * e; z += (pr.hand.z - pr.start.z) * e;
    }
    pr.at.set(x, y, z);
    const grown = Math.min(1, pr.age / 0.16), L = (0.4 + s * 1.7) * grown, px = -pr.dz, pz = pr.dx;
    for (let i = 0; i < 5; i++) {
      const w = Math.sin(this.time * (21 + i * 5) + i * 2.1), len = L * (0.6 + 0.4 * Math.sin(this.time * (17 + i * 3) + i)) * (i ? 1 : 1.35);
      const side = (i ? w * s * 0.55 : 0), back = len * 0.85;
      this.quad(x - pr.dx * back + px * side, y + (i ? Math.cos(this.time * 23 + i * 1.7) * s * 0.35 : 0), z - pr.dz * back + pz * side,
        s * (i ? 0.55 : 1.05), i ? P.mid : P.hot, (i ? 0.7 : 0.55) * Math.min(1, 0.45 / s), 1.25, pr.dx * len, 0, pr.dz * len, 1, 1);
    }
    this.core(x, y, z, s * 0.85, pr.el);
    pr.shed = (pr.shed || 0) + dt * (38 + s * 60) * this.scale;
    while (pr.shed >= 1) {
      pr.shed--;
      const b = Math.random() * pr.speed * dt;
      this.spawn(x - pr.dx * b + rnd(-s, s) * 0.5, y + rnd(-s, s) * 0.5, z - pr.dz * b + rnd(-s, s) * 0.5,
        { vx: pr.dx * pr.speed * 0.12 + rnd(-0.5, 0.5), vy: rnd(-0.2, 0.7), vz: pr.dz * pr.speed * 0.12 + rnd(-0.5, 0.5), life: rnd(0.2, 0.5), size: s * rnd(0.12, 0.42), c0: P.hot, c1: P.deep, rise: E.rise, drag: 2, gain: 1.7 });
    }
  }

  // ---------- 4. Burst: a flash, and sparks spraying out through the far side ----------
  burst(x, y, z, dx, dz, el, big = false, power = 1) {
    const P = PAL[el], E = ELEMENTS[el], l = Math.hypot(dx, dz) || 1, m = (big ? 1.35 : 1) * power;
    dx /= l; dz /= l;
    this.flash(x, y, z, 0.5 * m, P.core, 0.09, 1);
    this.flash(x, y, z, 1.15 * m, P.mid, 0.2, 0.6);
    // Long hot streaks, in a cone along the way the spell was travelling.
    for (let i = this.count(13 * m); i > 0; i--) {
      const s = rnd(6, 15) * m, a = rnd(-0.55, 0.55), c = Math.cos(a), n = Math.sin(a);
      const ux = dx * c - dz * n, uz = dx * n + dz * c, o = rnd(0.1, 0.9);
      this.spawn(x + ux * o, y + rnd(-0.25, 0.35), z + uz * o, { vx: ux * s, vy: rnd(-1, 4.5), vz: uz * s, life: rnd(0.16, 0.36), size: rnd(0.022, 0.045), c0: P.hot, c1: P.mid, rise: -9, drag: 2.5, stretch: 0.03, gain: 1.7 });
    }
    // A slower puff all around.
    for (let i = this.count(9 * m); i > 0; i--) {
      const a = Math.random() * 6.283, s = rnd(0.8, 3.4) * m;
      this.spawn(x + Math.cos(a) * 0.3, y + rnd(-0.3, 0.3), z + Math.sin(a) * 0.3, { vx: Math.cos(a) * s + dx * 1.5, vy: rnd(0, 2.4), vz: Math.sin(a) * s + dz * 1.5, life: rnd(0.25, 0.6), size: rnd(0.09, 0.22) * m, c0: P.mid, c1: P.deep, rise: E.rise, drag: 3, gain: 1.1 });
    }
  }

  // An area spell going off: a wall of the element rolls out to the edge.
  blast(pos, radius, el, power = 1) {
    const P = PAL[el], E = ELEMENTS[el];
    this.flash(pos.x, 0.8, pos.z, radius * 0.5 * power, P.mid, 0.2, 0.4);
    for (let i = this.count((14 + radius * 7) * power); i > 0; i--) {
      const a = Math.random() * 6.283, life = rnd(0.28, 0.55), s = (radius / life) * rnd(0.7, 1.25);
      this.spawn(pos.x + Math.cos(a) * radius * 0.2, rnd(0.15, 0.7), pos.z + Math.sin(a) * radius * 0.2, { vx: Math.cos(a) * s, vy: rnd(0.2, 2.2), vz: Math.sin(a) * s, life, size: rnd(0.1, 0.32), c0: P.mid, c1: P.deep, rise: E.rise, drag: 1.4, stretch: 0.018, gain: 1.25 });
    }
  }

  // A meteor on its way down, landing after `delay`.
  fall(pos, delay, el, size) { this.falls.push({ x: pos.x, z: pos.z, t: 0, delay, el, size, shed: 0 }); }

  drawFall(f, dt) {
    const P = PAL[f.el], k = clamp01(f.t / f.delay), h = 15 * (1 - k * k), x = f.x - h * 0.42, z = f.z - h * 0.3, y = 0.4 + h, s = f.size;
    const n = Math.hypot(0.42, 1, 0.3), ux = 0.42 / n, uy = -1 / n, uz = 0.3 / n;
    for (let i = 0; i < 6; i++) {
      const len = s * (2.2 + Math.sin(this.time * (15 + i * 4) + i * 2) * 0.7), w = Math.sin(this.time * (19 + i * 3) + i * 1.9) * s * 0.4;
      this.quad(x - ux * len + w, y - uy * len, z - uz * len + w * 0.5, s * 0.75, i % 2 ? P.mid : P.hot, 0.55, 1.6, ux * len, uy * len, uz * len, 1, 1);
    }
    this.core(x, y, z, s, f.el);
    f.shed += dt * 70 * this.scale;
    while (f.shed >= 1) { f.shed--; this.spawn(x + rnd(-s, s) * 0.6, y + rnd(-s, s) * 0.6, z + rnd(-s, s) * 0.6, { vy: rnd(0, 2), life: rnd(0.3, 0.7), size: s * rnd(0.15, 0.4), c0: P.hot, c1: P.deep, rise: 1.5, drag: 1, gain: 1.6 }); }
  }

  // ---------- 7. Aftermath: the element clings to them and dies down. k: 1 fresh, 0 out ----------
  cling(avatar, el, k, dt) {
    const P = PAL[el], E = ELEMENTS[el], q = Math.min(1.7, Math.max(0.7, avatar.height / 2.4));
    avatar._cling = (avatar._cling || 0) + dt * 60 * (0.25 + 0.75 * k) * q * this.scale;
    while (avatar._cling >= 1) {
      avatar._cling--;
      const p = bodyPoint(avatar, 0.16 * q);
      this.spawn(p.x, p.y, p.z, { vx: rnd(-0.3, 0.3), vy: rnd(0.1, 0.8), vz: rnd(-0.3, 0.3), life: rnd(0.25, 0.6), size: rnd(0.13, 0.3) * q * (0.45 + 0.55 * k), c0: el === "fire" ? P.hot : P.mid, c1: P.deep, rise: E.rise, drag: 1.2, wob: 1.2, stretch: el === "fire" ? 0.09 : 0, gain: 1.15 });
    }
  }

  // ---------- The kill: burn it to ashes. rate 0..1 follows how fast the body is going ----------
  ashes(avatar, el, rate, dt) {
    const P = PAL[el], q = Math.min(2, Math.max(0.8, avatar.height / 2.4));
    avatar._ash = (avatar._ash || 0) + dt * 85 * rate * q * this.scale;
    while (avatar._ash >= 1) {
      avatar._ash--;
      const p = bodyPoint(avatar, 0.2 * q), ember = Math.random() < 0.42;
      if (ember) this.spawn(p.x, p.y, p.z, { vx: rnd(-0.8, 0.8), vy: rnd(0.4, 2), vz: rnd(-0.8, 0.8), life: rnd(0.5, 1.2), size: rnd(0.03, 0.075), c0: P.hot, c1: P.deep, rise: 1.4, drag: 1, wob: 2.4, gain: 2.4 });
      else this.spawn(p.x, p.y, p.z, { vx: rnd(-0.5, 0.5), vy: rnd(0.1, 1.1), vz: rnd(-0.5, 0.5), life: rnd(0.8, 1.7), size: rnd(0.04, 0.11), c0: ASH_LIGHT, c1: ASH, rise: 0.35, drag: 1, wob: 2, glow: 0, gain: 1 });
    }
  }

  update(dt) {
    this.time += dt;
    for (let i = this.charges.length - 1; i >= 0; i--) {
      const c = this.charges[i];
      c.t += dt;
      if (c.t >= c.dur) { this.charges.splice(i, 1); continue; }
      this.drawCharge(c, dt);
    }
    for (let i = this.falls.length - 1; i >= 0; i--) {
      const f = this.falls[i];
      f.t += dt;
      if (f.t >= f.delay) this.falls.splice(i, 1); else this.drawFall(f, dt);
    }
    const L = this.live;
    for (let i = L.length - 1; i >= 0; i--) {
      const p = L[i];
      p.life -= dt;
      if (p.life <= 0) { L[i] = L[L.length - 1]; L.pop(); p.to = null; this.pool.push(p); continue; }
      const k = p.life / p.max, u = 1 - k;
      if (p.to) {
        // Pulled in: slow at first, then it snaps to the hand with a bit of swirl.
        const o = p.to();
        if (!o) { p.life = 0; continue; }
        const e = u * u, r = 1 - e, s = Math.sin(u * 2.6), c = Math.cos(u * 2.6), X = p.ox - o.x, Z = p.oz - o.z;
        const nx = o.x + (X * c - Z * s) * r, ny = o.y + (p.oy - o.y) * r, nz = o.z + (X * s + Z * c) * r;
        if (dt > 0) { p.vx = (nx - p.x) / dt; p.vy = (ny - p.y) / dt; p.vz = (nz - p.z) / dt; }
        p.x = nx; p.y = ny; p.z = nz;
      } else {
        const d = Math.exp(-p.drag * dt);
        p.vx *= d; p.vz *= d; p.vy = p.vy * d + p.rise * dt;
        const w = p.wob ? Math.sin(this.time * 5 + p.ph) * p.wob * dt * 0.4 : 0;
        p.x += p.vx * dt + w; p.y += p.vy * dt; p.z += p.vz * dt + w * 0.6;
        if (p.y < 0.04) { p.y = 0.04; p.vy *= -0.3; }
      }
      const a = p.c0, b = p.c1, col = this._c || (this._c = [0, 0, 0]);
      col[0] = a[0] + (b[0] - a[0]) * u; col[1] = a[1] + (b[1] - a[1]) * u; col[2] = a[2] + (b[2] - a[2]) * u;
      const size = p.size * (p.grow ? 1 + u * p.grow : 0.35 + 0.65 * k), t = p.stretch;
      this.quad(p.x, p.y, p.z, size, col, Math.min(1, k * 2.2) * (p.to ? Math.min(1, u * 5) : p.grow ? 1 : Math.min(1, 0.25 + u * 6)), p.gain, p.vx * t, p.vy * t, p.vz * t, p.glow);
    }
    this.flush();
  }

  flush() {
    this.geo.instanceCount = this.n;
    this.mesh.visible = this.n > 0;
    if (this.n) for (const a of [this.aPos, this.aDir, this.aCol, this.aDat]) { a.clearUpdateRanges(); a.addUpdateRange(0, this.n * a.itemSize); a.needsUpdate = true; }
    this.n = 0;
  }

  clear() {
    for (const p of this.live) p.to = null;
    this.pool.push(...this.live);
    this.live.length = 0; this.charges.length = 0; this.falls.length = 0; this.n = 0;
    this.flush();
  }
}

// A random point on a character: by one of its bones, or up its middle if it has none.
const _p = new THREE.Vector3();
function bodyPoint(avatar, spread) {
  if (avatar._bonesOf !== avatar.body) {
    avatar._bonesOf = avatar.body; avatar._bones = [];
    avatar.body?.traverse((o) => { if (o.isBone) avatar._bones.push(o); });
  }
  const B = avatar._bones;
  if (B.length) _p.setFromMatrixPosition(B[(Math.random() * B.length) | 0].matrixWorld);
  else _p.copy(avatar.root.position).setY(avatar.root.position.y + Math.random() * avatar.height * 0.9);
  _p.x += rnd(-spread, spread); _p.y = Math.max(0.06, _p.y + rnd(-spread, spread)); _p.z += rnd(-spread, spread);
  return _p;
}

// Where a character casts from: the tip of its staff, else its hand, else just in front of it.
export function castPoint(avatar, out = new THREE.Vector3()) {
  if (avatar._castOf !== avatar.body) {
    avatar._castOf = avatar.body; avatar._cast = null;
    let staff = null, hand = null;
    avatar.body?.traverse((o) => {
      if (!staff && o.userData?.trail) staff = o;
      if (!hand && /^RightHand$/i.test(o.name)) hand = o;
    });
    avatar._cast = staff || hand;
  }
  const n = avatar._cast;
  if (n) {
    out.set(0, n.userData.trail ? n.userData.tip || 0.85 : 0, 0);
    n.updateWorldMatrix(true, false);
    return n.localToWorld(out);
  }
  const r = avatar.root, a = r.rotation.y, d = avatar.height * 0.35;
  return out.set(r.position.x + Math.sin(a) * d, r.position.y + avatar.height * 0.55, r.position.z + Math.cos(a) * d);
}

// ---------- burning a body away ----------
// Patches a finished-with body's materials so they char, then get eaten by a glowing edge.
// Returns the shared uniforms: burn (0 whole, 1 gone).
const KEEP = new Map(); // one material per shader variant is kept, so its program is only built once
export function burnMaterials(materials, el, keep) {
  const E = ELEMENTS[el] || ELEMENTS.fire;
  const uniforms = { uBurn: { value: 0 }, uHot: { value: new THREE.Color(E.hot) }, uMid: { value: new THREE.Color(E.mid) } };
  for (const m of materials) {
    m.onBeforeCompile = (s) => {
      Object.assign(s.uniforms, uniforms);
      s.vertexShader = "varying vec3 vBurn;\n" + s.vertexShader.replace("#include <project_vertex>", "#include <project_vertex>\n vBurn = (modelMatrix * vec4(transformed, 1.0)).xyz;");
      s.fragmentShader = `varying vec3 vBurn; uniform float uBurn; uniform vec3 uHot; uniform vec3 uMid;
        float bH(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
        float bN(vec3 x) { vec3 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
          return mix(mix(mix(bH(i), bH(i + vec3(1,0,0)), f.x), mix(bH(i + vec3(0,1,0)), bH(i + vec3(1,1,0)), f.x), f.y),
                     mix(mix(bH(i + vec3(0,0,1)), bH(i + vec3(1,0,1)), f.x), mix(bH(i + vec3(0,1,1)), bH(i + vec3(1,1,1)), f.x), f.y), f.z); }
        ` + s.fragmentShader
        .replace("void main() {", "void main() {\n float bK = bN(vBurn * 4.5) * 0.68 + bN(vBurn * 13.0) * 0.32 - (uBurn * 1.3 - 0.15);\n if (bK < 0.0) discard;")
        .replace("#include <opaque_fragment>", `outgoingLight *= mix(1.0, 0.1, smoothstep(0.0, 0.35, uBurn));
          outgoingLight += (uMid * 1.1 * (1.0 - smoothstep(0.0, 0.14, bK)) + uHot * 1.3 * (1.0 - smoothstep(0.0, 0.045, bK))) * smoothstep(0.0, 0.08, uBurn);
          #include <opaque_fragment>`);
    };
    m.customProgramCacheKey = () => "burn";
    m.needsUpdate = true;
    const variant = [m.type, !!m.map, !!m.normalMap, !!m.roughnessMap, !!m.metalnessMap, !!m.emissiveMap, !!m.envMap, m.vertexColors, m.side, m.transparent].join();
    if (!KEEP.has(variant)) { KEEP.set(variant, m); keep(m); }
  }
  return uniforms;
}
