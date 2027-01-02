import * as THREE from "three";
import { mergeGeometries } from "three/addons/utils/BufferGeometryUtils.js";

// All detail is baked into three meshes. The face points toward local +Z.
export function secretDoorFace({ width, height = 3.2, color = 0xb070ff, kind = "vault", wall = null, glow = 1 }) {
  const group = new THREE.Group();
  const pieces = [[], [], []];
  const materials = [
    new THREE.MeshStandardMaterial({ color: 0xc9bcb0, map: wall?.map || null, normalMap: wall?.normalMap || null, roughness: 0.92 }),
    new THREE.MeshStandardMaterial({ color: 0x29252b, roughness: 0.97 }),
    new THREE.MeshStandardMaterial({ color, emissive: color, emissiveIntensity: kind === "crack" ? 0.32 * glow : 0.7, roughness: 0.55 }),
  ];
  function add(geometry, bucket, x, y, z, angle = 0) {
    const g = geometry.index ? geometry.toNonIndexed() : geometry;
    if (g !== geometry) geometry.dispose();
    g.rotateZ(angle);
    g.translate(x, y, z);
    if (bucket === 0) {
      // Keep the stone courses continuous across the separate carved blocks.
      const pos = g.getAttribute("position"), uv = g.getAttribute("uv");
      for (let i = 0; i < pos.count; i++) uv.setXY(i, (pos.getX(i) + width / 2) / 6, (pos.getY(i) + height / 2) / 3.2);
    }
    pieces[bucket].push(g);
  }
  function box(bucket, x, y, z, w, h, depth, angle = 0, bevel = false) {
    let g;
    if (bevel) {
      const b = Math.min(0.045, w / 4, h / 4, depth / 3);
      const a = w / 2 - b, c = h / 2 - b, shape = new THREE.Shape();
      shape.moveTo(-a, -c); shape.lineTo(a, -c); shape.lineTo(a, c); shape.lineTo(-a, c); shape.closePath();
      g = new THREE.ExtrudeGeometry(shape, { depth: depth - 2 * b, bevelEnabled: true, bevelThickness: b, bevelSize: b, bevelSegments: 1, steps: 1 });
      g.translate(0, 0, -(depth - 2 * b) / 2);
    } else g = new THREE.BoxGeometry(w, h, depth);
    add(g, bucket, x, y, z, angle);
  }
  if (kind === "crack") {
    // Irregular fissures follow the rock, with a dim glow deep inside.
    const paths = [
      [[-0.45, 0.46], [-0.28, 0.19], [-0.17, 0.23], [-0.02, -0.04], [0.12, -0.13], [0.23, -0.44]],
      [[-0.02, -0.04], [0.14, 0.13], [0.23, 0.08], [0.43, 0.35]],
      [[-0.17, 0.23], [-0.26, -0.03], [-0.39, -0.18]],
    ];
    function fissure(bucket, ax, ay, bx, by, start, end, z) {
      const dx = bx - ax, dy = by - ay, l = Math.hypot(dx, dy), nx = -dy / l, ny = dx / l;
      const shape = new THREE.Shape();
      shape.moveTo(ax + nx * start, ay + ny * start);
      shape.lineTo(bx + nx * end, by + ny * end);
      shape.lineTo(bx - nx * end, by - ny * end);
      shape.lineTo(ax - nx * start, ay - ny * start);
      shape.closePath();
      add(new THREE.ShapeGeometry(shape), bucket, 0, 0, z);
    }
    for (const path of paths) for (let i = 1; i < path.length; i++) {
      const [a, b] = [path[i - 1], path[i]];
      const ax = a[0] * width, ay = a[1] * height, bx = b[0] * width, by = b[1] * height;
      const w = 0.055 * (1 - (i - 1) / path.length), end = i === path.length - 1 ? 0.002 : w * 0.8;
      fissure(1, ax, ay, bx, by, w, end, 0.028);
      if (i < path.length - 1) fissure(2, ax, ay, bx, by, w * 0.25 * Math.sqrt(glow), end * 0.18 * Math.sqrt(glow), 0.035);
    }
  } else {
    const edge = Math.min(0.28, width * 0.08);
    const inner = width - edge * 2;
    // Recessed joints and individually bevelled stone panels.
    box(1, 0, 0, 0.012, width - 0.06, height - 0.04, 0.024);
    for (let row = 0; row < 3; row++) for (let col = 0; col < 3; col++) {
      const w = inner / 3, h = (height - 0.36) / 3;
      box(0, -inner / 2 + w * (col + 0.5), -height / 2 + 0.18 + h * (row + 0.5), 0.052, w - 0.035, h - 0.035, 0.085, 0, true);
    }
    for (const side of [-1, 1]) {
      for (let row = 0; row < 4; row++) {
        const h = height / 4;
        box(0, side * (width - edge) / 2, -height / 2 + h * (row + 0.5), 0.09, edge - 0.025, h - 0.028, 0.18, 0, true);
      }
      box(0, 0, side * (height / 2 - 0.08), 0.085, inner, 0.14, 0.16, 0, true);
    }
    // A shallow stone arch frames the central carved seal.
    const rx = width * 0.36, ry = height * 0.34, base = height * 0.015;
    for (let i = 0; i < 13; i++) {
      const a = (i / 13) * Math.PI, b = ((i + 1) / 13) * Math.PI;
      const x1 = rx * Math.cos(a), y1 = base + ry * Math.sin(a);
      const x2 = rx * Math.cos(b), y2 = base + ry * Math.sin(b);
      const angle = Math.atan2(y2 - y1, x2 - x1), length = Math.hypot(x2 - x1, y2 - y1);
      box(1, (x1 + x2) / 2, (y1 + y2) / 2, 0.11, length, 0.21, 0.07, angle);
      box(0, (x1 + x2) / 2, (y1 + y2) / 2, 0.15, length - 0.028, i === 6 ? 0.25 : 0.17, 0.11, angle, true);
    }
    for (const side of [-1, 1]) for (let i = 0; i < 3; i++) {
      box(0, side * rx, -height * 0.4 + i * height * 0.15, 0.14, 0.2, height * 0.14, 0.14, 0, true);
    }
    // Carved concentric seal and a small illuminated center.
    const r = Math.min(height * 0.23, width * 0.17);
    add(new THREE.TorusGeometry(r, 0.065, 5, 8), 1, 0, 0, 0.115);
    add(new THREE.TorusGeometry(r * 0.9, 0.022, 5, 8), 2, 0, 0, 0.15);
    box(1, 0, 0, 0.14, r * 0.82, r * 0.82, 0.055, Math.PI / 4);
    box(2, 0, 0, 0.18, r * 0.32, r * 0.32, 0.04, Math.PI / 4);
  }
  pieces.forEach((list, i) => {
    if (!list.length) return;
    const geometry = mergeGeometries(list);
    list.forEach(g => g.dispose());
    const mesh = new THREE.Mesh(geometry, materials[i]);
    mesh.receiveShadow = i === 0;
    group.add(mesh);
  });
  return group;
}
