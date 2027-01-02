// Frees GPU memory for meshes that are thrown away (enemies, projectiles, old floors).
// Geometries, materials and textures used by many objects are marked shared and kept.
export const SHARED = new WeakSet();

export function share(...things) { for (const t of things) if (t) SHARED.add(t); return things[0]; }

export function disposeObject(root) {
  if (!root) return;
  root.removeFromParent();
  const geometries = new Set(), materials = new Set(), skeletons = new Set();
  root.traverse((n) => {
    if (n.isInstancedMesh) n.dispose(); // its own per-copy buffers, even when the shape is shared
    if (n.skeleton && !skeletons.has(n.skeleton)) {
      skeletons.add(n.skeleton); n.skeleton.dispose();
    }
    if (n.geometry && !SHARED.has(n.geometry) && !geometries.has(n.geometry)) {
      geometries.add(n.geometry); n.geometry.dispose();
    }
    const mats = n.material ? (Array.isArray(n.material) ? n.material : [n.material]) : [];
    for (const m of mats) if (m && !SHARED.has(m) && !materials.has(m)) {
      materials.add(m); m.dispose();
    }
  });
}
