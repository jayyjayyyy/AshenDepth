// Shrinks the 3D models in a finished build, so the app and web version download faster.
// Runs by itself after `npm run build`, on dist/models only: the originals in public/models are never touched.
// Geometry and animation are packed with meshopt, which the game unpacks as it loads. Textures aren't changed.
//
//   node tools/compress-models.mjs dist/models
import { readdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { Logger, NodeIO } from "@gltf-transform/core";
import { ALL_EXTENSIONS } from "@gltf-transform/extensions";
import { meshopt } from "@gltf-transform/functions";
import { MeshoptDecoder, MeshoptEncoder } from "meshoptimizer";

const dir = process.argv[2];
if (!dir) { console.error("Usage: node tools/compress-models.mjs FOLDER"); process.exit(2); }
await Promise.all([MeshoptDecoder.ready, MeshoptEncoder.ready]);
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS)
  .registerDependencies({ "meshopt.decoder": MeshoptDecoder, "meshopt.encoder": MeshoptEncoder });

let before = 0, after = 0, count = 0;
for (const f of (await readdir(dir, { recursive: true })).filter((n) => n.endsWith(".glb")).sort()) {
  const file = path.join(dir, f), src = await readFile(file);
  const doc = (await io.readBinary(src)).setLogger(new Logger(Logger.Verbosity.WARN));
  const packed = doc.getRoot().listExtensionsUsed().some((e) => e.extensionName === "EXT_meshopt_compression");
  let out = src;
  if (!packed) {
    await doc.transform(meshopt({ encoder: MeshoptEncoder, level: "medium" }));
    const bin = await io.writeBinary(doc);
    if (bin.length < src.length) { out = bin; await writeFile(file, bin); }
  }
  before += src.length; after += out.length; count++;
}
const mb = (n) => (n / 1048576).toFixed(1);
console.log(`compress-models: ${count} models, ${mb(before)} MB -> ${mb(after)} MB`);
