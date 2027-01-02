// Fixed-size simulation steps keep cloth and falling bodies consistent across displays.
export const PHYSICS_STEP = 1 / 60;
export function advancePhysics(remainder, dt, step) {
  if (!Number.isFinite(dt) || dt <= 0) return remainder;
  // Bound catch-up after a stall so physics cannot monopolize a frame.
  let time = remainder + Math.min(dt, 0.1);
  while (time + 1e-9 >= PHYSICS_STEP) {
    step(PHYSICS_STEP);
    time = Math.max(0, time - PHYSICS_STEP);
  }
  return time;
}

// Sweep a point in small increments and slide along walls. Return the blocked axes.
export function slideXZ(out, x, z, toX, toZ, isWall) {
  if (!Number.isFinite(x) || !Number.isFinite(z) || !Number.isFinite(toX) || !Number.isFinite(toZ)) { out.x = x; out.z = z; return 3; }
  if (!isWall) { out.x = toX; out.z = toZ; return 0; }
  let dx = toX - x, dz = toZ - z;
  const span = Math.max(Math.abs(dx), Math.abs(dz)), scale = span > 12.8 ? 12.8 / span : 1;
  dx *= scale; dz *= scale;
  const steps = Math.max(1, Math.ceil(Math.max(Math.abs(dx), Math.abs(dz)) / 0.2));
  const sx = dx / steps, sz = dz / steps;
  let blocked = 0;
  for (let i = 0; i < steps; i++) {
    if (sx && !(blocked & 1)) {
      if (!isWall(x + sx, z)) x += sx;
      else blocked |= 1;
    }
    if (sz && !(blocked & 2)) {
      if (!isWall(x, z + sz)) z += sz;
      else blocked |= 2;
    }
  }
  if (scale < 1) blocked |= (dx ? 1 : 0) | (dz ? 2 : 0);
  out.x = x; out.z = z;
  return blocked;
}
