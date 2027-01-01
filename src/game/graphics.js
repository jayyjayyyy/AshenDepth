// Rendering budgets are independent of the simulation and CSS viewport.
export const GRAPHICS = {
  ultra: { dpr: 2, pixels: 4_500_000, bloom: 0.75, shadow: 512 },
  high: { dpr: 1.5, pixels: 3_000_000, bloom: 0.65, shadow: 0 },
  low: { dpr: 1, pixels: 1_800_000, bloom: 0, shadow: 0 },
};

export function renderPixelRatio(width, height, deviceRatio, quality, scale = 1) {
  const profile = GRAPHICS[quality] || GRAPHICS.high;
  const budgetRatio = Math.sqrt(profile.pixels / Math.max(1, width * height));
  return Math.min(Math.max(0.1, deviceRatio || 1), profile.dpr, budgetRatio) * scale;
}

// Keep only the closest lights, comparing squared distances once per candidate.
export function nearestXZ(items, point, limit) {
  const nearest = [], distances = [];
  if (limit <= 0) return nearest;
  for (const item of items) {
    const dx = item.x - point.x, dz = item.z - point.z, d = dx * dx + dz * dz;
    let i = distances.length;
    while (i > 0 && d < distances[i - 1]) i--;
    if (i >= limit) continue;
    nearest.splice(i, 0, item); distances.splice(i, 0, d);
    if (nearest.length > limit) { nearest.pop(); distances.pop(); }
  }
  return nearest;
}

// Measure over time rather than a fixed number of frames. Ignore background-tab gaps.
export class ResolutionGovernor {
  constructor() { this.cap = 0; this.full = 0; this.reset(); }
  reset() { this.scale = 1; this.clearSamples(); }
  clearSamples() { this.elapsed = 0; this.frames = 0; this.slow = 0; this.fast = 0; this.times = []; }
  sample(dt) {
    if (!Number.isFinite(dt) || dt <= 0 || dt > 1) { this.clearSamples(); return null; }
    this.elapsed += Math.min(dt, 0.25);
    this.frames++; this.times.push(dt);
    if (this.elapsed < 3) return null;
    const average = this.elapsed / this.frames;
    const steady = this.times.filter((t) => Math.abs(t - average) < average * 0.15).length / this.times.length > 0.8;
    this.elapsed = 0; this.frames = 0; this.times = [];
    if (average < 1 / 50) this.cap = 0; // the limit is gone (power saving turned off)
    this.slow = average > (this.cap ? this.cap * 1.2 : 1 / 42) ? this.slow + 1 : 0;
    this.fast = average < (this.cap ? this.cap * 1.06 : 1 / 57) ? this.fast + 1 : 0;
    if (this.slow >= 2) {
      this.slow = 0;
      if (this.scale > 0.71) {
        if (this.scale === 1) this.full = average;
        this.scale = this.scale > 0.86 ? 0.85 : 0.7;
        return { scale: this.scale };
      }
      // Half the pixels and no faster, at an even pace: the device is holding the frame rate down
      // (power saving), so a worse picture buys nothing. Put it back and accept that rate.
      if (steady && average < 1 / 28 && average > this.full * 0.92) {
        this.cap = average; this.scale = 1;
        return { scale: 1 };
      }
      return { lowerQuality: true };
    }
    if (this.fast >= 5 && this.scale < 1) {
      this.fast = 0;
      this.scale = this.scale < 0.8 ? 0.85 : 1;
      return { scale: this.scale };
    }
    return null;
  }
}

// BoxGeometry normally issues six draws when given six face groups. Reorder its
// indices into two groups while retaining the original UVs and face normals.
export function groupStoneBox(geometry) {
  const index = geometry.index;
  const source = index.array.slice();
  const groups = geometry.groups.slice();
  const order = [0, 1, 4, 5, 2, 3];
  let offset = 0;
  for (const n of order) {
    const g = groups[n];
    index.array.set(source.subarray(g.start, g.start + g.count), offset);
    offset += g.count;
  }
  index.needsUpdate = true;
  geometry.clearGroups();
  const sides = order.slice(0, 4).reduce((n, i) => n + groups[i].count, 0);
  geometry.addGroup(0, sides, 0);
  geometry.addGroup(sides, offset - sides, 1);
  return geometry;
}
