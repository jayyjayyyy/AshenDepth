// Regenerates every app icon and splash image from the Ashen Depth key art.
//
// Why this exists: the key art is committed as base64 text
// (assets/key-art.webp.b64) because it was added through a text-only push
// path that cannot carry binary PNGs. This script runs automatically as
// `prebuild`, so `npm run build` — which the Android, iOS, and web CI
// workflows all run before packaging — rewrites the native/PWA icon and
// splash PNGs in the checkout from the art before they are bundled.
// Committed PNGs may therefore look stale in the repo; the built app is
// what carries the new art. Run `npm run key-art` manually to refresh the
// PNGs in a local checkout.
//
// Each existing PNG is replaced in place at its current dimensions, so
// new densities/asset-catalog entries are picked up automatically.
import { readFile, writeFile, readdir, mkdir } from 'node:fs/promises';
import { createHash } from 'node:crypto';
import { existsSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

// sharp ships with @capacitor/assets (already a devDependency). It is
// usually hoisted to the top level; fall back to the nested copy.
async function loadSharp() {
  try {
    return (await import('sharp')).default;
  } catch {
    const nested = path.join(
      root, 'node_modules', '@capacitor', 'assets', 'node_modules', 'sharp', 'lib', 'index.js',
    );
    if (existsSync(nested)) return (await import(nested)).default;
    throw new Error(
      'generate-key-art: sharp not found. Run `npm ci` first ' +
      '(sharp comes with @capacitor/assets).',
    );
  }
}

const artB64 = await readFile(path.join(root, 'assets', 'key-art.webp.b64'), 'utf8');
const splashB64 = await readFile(
  path.join(root, 'assets', 'animated-splash.mp4.b64'), 'utf8',
).catch(() => '');

// Skip when nothing changed since the last generation (local rebuilds);
// CI checkouts have no stamp and always generate. `npm run key-art`
// passes --force. Delete node_modules/.cache/key-art.stamp to redo.
const stampPath = path.join(root, 'node_modules', '.cache', 'key-art.stamp');
const artHash = createHash('sha256').update(artB64).update(splashB64).digest('hex');
if (!process.argv.includes('--force') && existsSync(stampPath)) {
  const stamp = await readFile(stampPath, 'utf8').catch(() => '');
  if (stamp.trim() === artHash) {
    console.log('generate-key-art: up to date, skipping (use --force to redo)');
    process.exit(0);
  }
}

const sharp = await loadSharp();
const art = Buffer.from(artB64.replace(/\s+/g, ''), 'base64');
if (art.length < 1000) throw new Error('generate-key-art: key art decode looks wrong');

// Cover-crop the square art to w x h.
const cover = (w, h) => sharp(art).resize(w, h, { fit: 'cover', position: 'centre' });

// Adaptive-icon foreground: art inset into the safe zone on transparency,
// so launcher masks (circle/squircle) never crop the knight.
async function foreground(w, h) {
  const inset = Math.round(Math.min(w, h) * 0.72);
  const inner = await cover(inset, inset).png().toBuffer();
  return sharp({
    create: { width: w, height: h, channels: 4, background: { r: 0, g: 0, b: 0, alpha: 0 } },
  }).composite([{ input: inner, gravity: 'centre' }]);
}

// Adaptive-icon background: the same art, blurred and darkened, so the
// foreground reads against it at any mask shape.
async function background(w, h) {
  return cover(w, h).blur(Math.max(2, Math.round(w / 64))).modulate({ brightness: 0.55 });
}

// Round launcher icon: full art with a circular alpha mask.
async function round(w, h) {
  const mask = Buffer.from(
    `<svg width="${w}" height="${h}"><circle cx="${w / 2}" cy="${h / 2}" ` +
    `r="${Math.min(w, h) / 2}" fill="#fff"/></svg>`,
  );
  return cover(w, h).composite([{ input: mask, blend: 'dest-in' }]);
}

async function render(file, w, h) {
  const name = path.basename(file).toLowerCase();
  if (name.includes('foreground')) return foreground(w, h);
  if (name.includes('background')) return background(w, h);
  if (name.includes('round')) return round(w, h);
  return cover(w, h); // icons and splashes: full-bleed art
}

async function collect(dir, match, out = []) {
  let entries;
  try {
    entries = await readdir(dir, { withFileTypes: true });
  } catch {
    return out; // platform folder absent in this checkout: nothing to do
  }
  for (const e of entries) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) await collect(p, match, out);
    else if (match(p)) out.push(p);
  }
  return out;
}

const targets = [
  // PWA / favicon icons (copied into dist by Vite after prebuild)
  ...await collect(path.join(root, 'public'), (p) => /icon-\d+\.png$/.test(p)),
  // Capacitor asset sources
  ...['icon-only.png', 'icon-foreground.png', 'icon-background.png']
    .map((n) => path.join(root, 'assets', n))
    .filter((p) => existsSync(p)),
  // Android launcher icons + splash drawables, every density/orientation
  ...await collect(
    path.join(root, 'android', 'app', 'src', 'main', 'res'),
    (p) => /(ic_launcher|splash)[^/]*\.png$/.test(p),
  ),
  // iOS app icon + splash image sets
  ...await collect(
    path.join(root, 'ios', 'App', 'App', 'Assets.xcassets'),
    (p) => /\.png$/.test(p),
  ),
];

// Cache by variant+size: asset catalogs repeat the same image many times
// (e.g. nine identical iOS splash entries), and palette quantization of
// photo art is the slow part.
const cache = new Map();
async function renderCached(file, w, h) {
  const name = path.basename(file).toLowerCase();
  const variant = name.includes('foreground') ? 'fg'
    : name.includes('background') ? 'bg'
    : name.includes('round') ? 'round' : 'cover';
  // assets/ sources are not bundled into the app, so skip palette
  // quantization there; bundled icons/splashes get it to stay small.
  const bundled = !file.startsWith(path.join(root, 'assets') + path.sep);
  const key = `${variant}:${w}x${h}:${bundled ? 'pal' : 'raw'}`;
  if (!cache.has(key)) {
    const img = await render(file, w, h);
    cache.set(key, await img.png(
      bundled ? { palette: true, quality: 82, effort: 3 } : {},
    ).toBuffer());
  }
  return cache.get(key);
}

let written = 0;
for (const file of targets) {
  const meta = await sharp(file).metadata();
  if (!meta.width || !meta.height) continue;
  await writeFile(file, await renderCached(file, meta.width, meta.height));
  written++;
}

// Capacitor splash sources (generated, not committed as binary): full art
// on the app's near-black background, square as @capacitor/assets expects.
const splashPng = await cover(2732, 2732).png().toBuffer();
for (const name of ['splash.png', 'splash-dark.png']) {
  await writeFile(path.join(root, 'assets', name), splashPng);
  written++;
}

await mkdir(path.dirname(stampPath), { recursive: true });
await writeFile(stampPath, artHash + '\n');

// Animated loading splash: decode the MP4 into public/ so Vite copies it
// into dist (and Capacitor syncs it into the native apps). The committed
// form is base64 text for the same text-only push reason as the key art;
// public/animated-splash.mp4 itself is gitignored.
if (splashB64) {
  const mp4 = Buffer.from(splashB64.replace(/\s+/g, ''), 'base64');
  // ISO-BMFF box type at offset 4 must be 'ftyp' or the decode is wrong.
  if (mp4.length < 10000 || mp4.toString('ascii', 4, 8) !== 'ftyp') {
    throw new Error('generate-key-art: animated splash decode looks wrong');
  }
  await mkdir(path.join(root, 'public'), { recursive: true });
  await writeFile(path.join(root, 'public', 'animated-splash.mp4'), mp4);
  console.log(`generate-key-art: wrote animated splash (${mp4.length} bytes)`);
}

console.log(`generate-key-art: wrote ${written} icon/splash images from key art`);
