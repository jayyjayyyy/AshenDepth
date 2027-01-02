// Makes the files Unity imports, from the web game's own art and sound code: models with their weapons and
// trimmed animations, wall and floor textures, icons, and every synthesized sound and music loop as a WAV.
// Unity can't read WebP or run the web's code, so a browser does the work once. Nothing it writes goes in git.
//
//   npm run unity:assets [only some models, e.g. player_mage goblin]
import { existsSync } from "node:fs";
import { mkdir, readFile, readdir, writeFile, cp, rm } from "node:fs/promises";
import path from "node:path";
import { chromium } from "@playwright/test";
import sharp from "sharp";
import { createServer } from "vite";

const out = "unity/Assets/Resources/web", only = process.argv.slice(2);
const put = async (file, data) => { const f = path.join(out, file); await mkdir(path.dirname(f), { recursive: true }); await writeFile(f, data); };
// Unity compresses a picture only when it's a file of its own, not when it sits inside the model.
// "_data" marks the ones that hold numbers, not colors, and "_rough" the shine maps among them (see Setup.cs).
const putModel = async (file, gltf) => {
  const used = (pick) => new Set(gltf.materials.flatMap(pick).filter(Boolean).map((t) => gltf.textures[t.index].source));
  const rough = used((m) => m.pbrMetallicRoughness?.metallicRoughnessTexture), data = used((m) => [m.normalTexture, m.occlusionTexture]);
  for (const [i, img] of (gltf.images ?? []).entries()) {
    const [head, body] = img.uri.split(","), name = `${path.basename(file, ".gltf")}_${i}${rough.has(i) ? "_rough_data" : data.has(i) ? "_data" : ""}.${head.includes("png") ? "png" : "jpg"}`;
    await put(`pictures/${name}`, Buffer.from(body, "base64")); gltf.images[i] = { uri: `../pictures/${name}` };
  }
  await put(file, JSON.stringify(gltf));
};
if (!only.length) await rm(out, { recursive: true, force: true });

const server = await createServer({ server: { port: 5199, strictPort: true }, logLevel: "error" });
await server.listen();
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH, args: ["--use-gl=angle", "--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
try {
  const page = await browser.newPage();
  page.on("pageerror", (e) => console.error("page:", e.message));
  await page.route("**/unity-assets.html", (r) => r.fulfill({ contentType: "text/html", body: "<!doctype html><title>x</title>" }));
  await page.goto("http://localhost:5199/unity-assets.html");
  const run = (fn, arg) => page.evaluate(`import("/tools/unity-assets.page.js").then((m) => m.${fn}(${JSON.stringify(arg) ?? ""}))`);

  const { models } = JSON.parse(await readFile("public/models/manifest.json"));
  const props = (await readdir("public/models/props")).filter((f) => f.endsWith(".glb")).map((f) => f.slice(0, -4));
  for (const key of Object.keys(models)) if (!only.length || only.includes(key)) await putModel(`models/${key}.gltf`, await run("model", key));
  if (!only.length) {
    for (const key of props) await putModel(`props/${key}.gltf`, await run("prop", key));
    for (const [name, png] of Object.entries({ ...await run("stone"), ...await run("moss") })) await put(`textures/${name}.png`, Buffer.from(png, "base64"));
    for (const name of await run("soundNames")) await put(`sounds/${name}.wav`, Buffer.from(await run("sound", name), "base64"));
    for (const mood of ["calm", "boss", "enraged"]) await put(`music/${mood}.wav`, Buffer.from(await run("music", mood), "base64"));
    await cp("public/audio/sfx", `${out}/sounds`, { recursive: true });
    for (const [from, to] of [["public/icons", "icons"], ["public/heroes", "heroes"], ["public/fx", "fx"]])
      for (const f of (await readdir(from)).filter((n) => n.endsWith(".webp"))) await put(`${to}/${f.slice(0, -5)}.png`, await sharp(path.join(from, f)).png().toBuffer());
    await cp("public/icon-512.png", `${out}/icon.png`);
    if (!existsSync("public/title-art.webp")) await import("./generate-key-art.mjs"); // made by the web build, not kept in git
    await put("title.png", await sharp("public/title-art.webp").png().toBuffer());
  }
  console.log(`unity-assets: ${(await readdir(out, { recursive: true })).filter((f) => path.extname(f)).length} files in ${out}`);
} finally { await browser.close(); await server.close(); }
