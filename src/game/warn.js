// Danger zones on the floor: circles, strips and cones that fill up until the blow lands, plus
// pools that stay. One shader draws them all, measured in metres so every rim is equally thick.
// An enemy's zone has a hard rim and arrowheads pointing the way the blow travels; the player's has a
// rune circle instead. So the two never depend on color alone.
import * as THREE from "three";
import { share } from "./dispose.js";
import { lookTime, NOISE } from "./look.js";

const MODE = { circle: 0, line: 1, cone: 2, pool: 3, wall: 4 };
let flat, tube;

// Dull or pale colors (dust, stone) turn into a clear, bright version of themselves.
export function vivid(color) {
  const c = new THREE.Color(color), h = c.getHSL({}, THREE.SRGBColorSpace);
  if (h.s > 0.12) c.setHSL(h.h, 1, Math.min(0.6, Math.max(0.5, h.l)), THREE.SRGBColorSpace);
  return c;
}

const calm = globalThis.matchMedia?.("(prefers-reduced-motion: reduce)").matches ? 0 : 1;

// w, l: half width and length (or the radius for both). arc: half angle of a cone.
export function warnMesh(shape, color, { w, l = w, arc = 0, foe = true, rune = null }) {
  flat ||= share(new THREE.PlaneGeometry(2, 2).rotateX(-Math.PI / 2));
  tube ||= share(new THREE.CylinderGeometry(1, 1, 1, 48, 1, true).translate(0, 0.5, 0));
  const wall = shape === "wall";
  const mat = new THREE.ShaderMaterial({
    uniforms: { uTime: lookTime, uK: { value: 0 }, uA: { value: 1 }, uCol: { value: vivid(color) }, uDim: { value: new THREE.Vector3(w, l, arc) }, uFoe: { value: foe ? 1 : 0 }, uRune: { value: rune } },
    defines: { MODE: MODE[shape], CALM: calm, ...(rune ? { RUNE: 1 } : {}) },
    transparent: true, depthWrite: false, side: wall ? THREE.DoubleSide : THREE.FrontSide,
    // Premultiplied: part glow, part paint, so it shows on bright and dark floors alike.
    blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor,
    vertexShader: `varying vec2 vP; uniform vec3 uDim;
      void main() {
        vP = ${wall ? "uv" : "position.xz * vec2(uDim.x, uDim.y)"};
        gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
      }`,
    fragmentShader: `varying vec2 vP; uniform vec3 uCol, uDim; uniform float uTime, uK, uA, uFoe; uniform sampler2D uRune; ${NOISE}
      const float TAU = 6.28318;
      // A line of half width w around 0, as sharp as the screen allows and never thinner than a pixel.
      float line(float x, float w) { float p = fwidth(x) + 1e-4; return 1.0 - smoothstep(w, w + p * 1.5, abs(x)); }
      // An arrowhead: tip at the origin pointing up v, w to each side, fading toward its tail.
      float arrow(float u, float v, float w) {
        float b = v + abs(u) * 0.75, p = fwidth(b) + 1e-4;
        return smoothstep(-w * 0.62 - p, -w * 0.62 + p, b) * (1.0 - smoothstep(-p, p, b)) * (1.0 - smoothstep(w - p, w + p, abs(u))) * smoothstep(-w * 1.3, -w * 0.1, v);
      }
      void main() {
        float t = uTime * float(CALM), late = smoothstep(0.7, 1.0, uK); // brightens once, just before it lands
        vec3 deep = uCol * uCol * 0.55, hot = mix(uCol, vec3(1.0), 0.3);
        #if MODE == 4
          float lick = lkN(vec2(vP.x * 26.0, vP.y * 2.2 - t * 1.8));
          float a = pow(1.0 - vP.y, 2.0) * (0.25 + 0.55 * lick) * (0.55 + 0.6 * late) * uA;
          vec3 c = mix(uCol, hot, 1.0 - vP.y) * 0.9;
          float cover = 0.0;
        #else
          float d, f, reach, marks = 0.0; vec2 flow; // d: metres inside the rim. f: 0..1 along the blow
          #if MODE == 1
            float z = vP.y + uDim.y, W = uDim.x; reach = uDim.y * 2.0;
            d = min(W - abs(vP.x), min(z, reach - z)); f = z / reach; flow = vec2(vP.x * 2.2, z * 0.8 - t * 2.6);
            float gap = max(1.3, W * 1.7), v = mod(z - t * 2.4, gap) - gap * 0.7;
            marks = arrow(vP.x, v, W * 0.52) * smoothstep(0.0, 0.8, z) * smoothstep(0.0, 0.8, reach - z);
          #elif MODE == 2
            float r = length(vP), g = atan(vP.x, vP.y); reach = uDim.x;
            d = min(min(reach - r, r - 0.6), (uDim.z - abs(g)) * r); f = r / reach; flow = vec2(g * 5.0, r * 0.8 - t * 2.6);
            float gap = 2.2, row = floor((r - t * 2.4) / gap), at = (row + 0.7) * gap + t * 2.4;
            float n = max(1.0, floor(uDim.z * 2.0 * at / 1.7)), cell = uDim.z * 2.0 / n;
            marks = arrow((mod(g + uDim.z, cell) - cell * 0.5) * r, r - at, 0.42) * smoothstep(0.1, 0.4, d) * smoothstep(1.2, 2.4, r);
          #else
            float r = length(vP), g = atan(vP.x, vP.y); reach = uDim.x;
            d = reach - r; f = r / reach; flow = vec2(sin(g * 3.0) * 1.4 + cos(g * 2.0), r * 1.1 - t * 1.6);
            float n = floor(TAU * reach / 1.5), cell = TAU / n, turn = g + t * 0.12;
            float push = 0.12 * sin(t * 5.0); // the ring of arrows nudges outward
            marks = uFoe * arrow((mod(turn, cell) - cell * 0.5) * r, r - (reach - 0.42 + push), min(0.36, reach * 0.16));
            if (reach > 3.4) marks += uFoe * 0.6 * arrow((mod(turn + cell, cell * 2.0) - cell) * r, r - (reach * 0.6 + push), 0.42);
          #endif
          if (d < 0.0) discard;
          float px = fwidth(d) + 1e-4, soft = smoothstep(0.0, px * 1.5, d);
          float rim = soft * (1.0 - smoothstep(0.055, 0.055 + px * 1.5, d)), rim2 = line(d - 0.17, 0.012);
          float edge = exp(-d * 1.9), haze = lkN(flow * 1.3) * 0.62 + lkN(flow * 3.1 + 7.0) * 0.38;
          float wisp = smoothstep(0.42, 0.85, haze);
          #if MODE == 3
            // A pool: steady, with slow ripples. It hurts as long as you see it.
            float rip = line(mod(r - t * 0.55, 0.9) - 0.45, 0.02) * smoothstep(0.0, 0.5, d);
            float a = 0.16 + wisp * 0.26 + edge * 0.45 + rip * 0.3 + rim;
            vec3 c = mix(deep, uCol, clamp(0.25 + wisp * 0.7 + edge * 0.6, 0.0, 1.0));
            c = mix(c, hot * 1.25, clamp(rim + rip * 0.5 + rim2 * 0.5, 0.0, 1.0));
          #else
            float ahead = (f - uK) * reach, full = 1.0 - smoothstep(0.0, px * 1.5, ahead);
            float lead = full * exp(ahead * 1.5), front = line(ahead, 0.03) * smoothstep(0.02, 0.1, uK);
            float body = full * (0.34 + wisp * 0.34 + late * 0.15);
            float a = 0.2 + body + lead * 0.35 + edge * 0.28 + marks * 0.75 + front * 0.8 + rim2 * 0.4 + rim;
            vec3 c = mix(deep, uCol, clamp(edge * 0.8 + full * (0.12 + wisp * 0.88) + lead * 0.6 + late * 0.4, 0.0, 1.0));
            c = mix(c, hot * (1.2 + late * 0.35), clamp(rim + front * 0.9 + marks * (0.65 + full * 0.35) + rim2 * 0.6, 0.0, 1.0));
            #ifdef RUNE
              float q0 = sin(t * 0.5), q1 = cos(t * 0.5);
              float mark = texture2D(uRune, mat2(q1, -q0, q0, q1) * vP / (reach * 2.0) + 0.5).a;
              a += mark * 0.7; c = mix(c, hot * 1.2, mark * 0.9);
            #endif
          #endif
          a = clamp(a, 0.0, 1.0) * soft * uA;
          float cover = 0.88;
        #endif
        gl_FragColor = vec4(c, 1.0);
        #include <tonemapping_fragment>
        #include <colorspace_fragment>
        gl_FragColor = vec4(gl_FragColor.rgb * a, a * cover);
      }`,
  });
  const m = new THREE.Mesh(wall ? tube : flat, mat);
  m.scale.set(w, wall ? 0.6 : 1, l); m.renderOrder = 2;
  return m;
}
