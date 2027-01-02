using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// The dungeon itself: floor, walls, gates, torches, and the things standing in the rooms.
public class Stage {
  const float High = 3.2f; const int Lights = 6; // phones manage a handful of lamps, so they follow the torches nearest to you
  Transform root; Game g; GameObject gates, challengeGates; readonly Dictionary<int, GameObject> secret = new(); // by Floor.Secret
  readonly List<Vector3> torches = new(); readonly List<Light> lamps = new(); readonly Dictionary<Prop, (GameObject go, Light lamp)> shown = new(); readonly Light lantern, moon; public readonly List<(Vector3 at, float size, Color color)> fires = new(); // burning near you right now
  static readonly Dictionary<string, GameObject> files = new(); static readonly (int x, int y)[] Four = { (1, 0), (-1, 0), (0, 1), (0, -1) };

  public Stage() {
    Light Lamp(string name, Color c, float power, float range) { var l = new GameObject(name).AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.intensity = power; l.range = range; return l; }
    lantern = Lamp("Lantern", new Color(1, .74f, .5f), 15, 9.5f);
    // Cold light from high up behind everyone: it rims heads and shoulders, and throws their shadows toward you.
    moon = Lamp("Moonlight", new Color(.55f, .65f, .95f), 0.13f, 1); moon.type = LightType.Directional; moon.transform.rotation = Quaternion.LookRotation(new Vector3(.35f, -1, -.62f)); moon.shadowStrength = 0.85f; moon.shadowBias = 0.6f; moon.shadowNormalBias = 0.5f; Shadows(); for (int i = 0; i < Lights; i++) lamps.Add(Lamp("Torchlight", new Color(1, .55f, .24f), 16, 9));
    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogStartDistance = 15.5f; RenderSettings.fogEndDistance = 30; // on in the scene too (Setup.cs), or the build leaves it out
    // Something for metal to reflect: warm light from above, dark below. Without it armor is nearly black.
    var glow = new Cubemap(8, TextureFormat.RGBA32, false); foreach (var side in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ }) for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) glow.SetPixel(side, x, y, Color.Lerp(new Color(.12f, .11f, .14f), new Color(.62f, .52f, .44f), side == CubemapFace.PositiveY ? 1 : side == CubemapFace.NegativeY ? 0 : 1 - y / 7f));
    glow.Apply(); RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = glow;
  }
  public void Shadows() => moon.shadows = Saves.Kept.shadows ? LightShadows.Hard : LightShadows.None;
  public static GameObject Prop(string name, Vector3 at, float size = 1, Transform parent = null) {
    if (!files.TryGetValue(name, out var f)) files[name] = f = Resources.Load<GameObject>($"web/props/{name}");
    var go = f ? Object.Instantiate(f, parent) : new GameObject(name); go.transform.position = at; go.transform.localScale = Vector3.one * size; return go;
  }

  public void Build(Game game) {
    g = game; if (root) { Object.Destroy(root.gameObject); Resources.UnloadUnusedAssets(); } root = new GameObject("Floor").transform; torches.Clear(); shown.Clear(); secret.Clear(); gates = challengeGates = null;
    var m = g.map; var rng = new System.Random((int)(g.seed % 1000000) + m.number); var theme = g.theme != null ? Data.Themes[g.theme] : null; var stone = theme != null ? Space3.Rgb((uint)theme.stone) : Color.white;
    RenderSettings.ambientLight = m.rest ? new Color(.13f, .1f, .085f) : new Color(.04f, .039f, .05f); RenderSettings.fogColor = m.rest ? new Color(.05f, .03f, .02f) : g.theme == "frozen" ? new Color(.03f, .05f, .08f) : g.theme == "forge" ? new Color(.07f, .025f, .01f) : new Color(.01f, .008f, .014f);
    Material Mat(string name, Color c) { var mat = new Material(Resources.Load<Material>("Stone/" + name)); mat.SetColor("_BaseColor", c * stone); return mat; }
    var red = new Color(1, .74f, .68f); var warm = m.rest ? new Color(1, .88f, .74f) : Color.white;
    var parts = new Dictionary<string, Quads>(); Quads Part(string k) => parts.TryGetValue(k, out var q) ? q : parts[k] = new Quads();
    bool Boss(int x, int y) => m.boss != null && x >= m.boss.x - 1 && x <= m.boss.x + m.boss.w && y >= m.boss.y - 1 && y <= m.boss.y + m.boss.h;
    int Hid(int x, int y) => m.Open(x, y) ? m.Secret(y * m.size + x) : 0;
    var faces = new List<(Vector3 at, Vector3 way)>(); var tops = new List<Vector3>();
    for (int y = -1; y <= m.size; y++) for (int x = -1; x <= m.size; x++) {
      var c = Space3.At(Level.Center(x, y));
      if (m.Open(x, y)) { Part(Hid(x, y) > 0 ? "floor " + Hid(x, y) : Boss(x, y) ? "floor boss" : "floor").Flat(c, rng.Next(4)); continue; }
      bool top = false; int hidden = 99; string zone = Boss(x, y) ? " boss" : "";
      for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++) if (m.Open(x + ox, y + oy)) { top = true; hidden = Mathf.Min(hidden, Hid(x + ox, y + oy)); }
      if (!top) continue; if (hidden > 0) zone = " " + hidden;
      Part("cap" + zone).Flat(c + Vector3.up * High, rng.Next(4)); if (hidden == 0) tops.Add(c);
      foreach (var (ox, oy) in Four) {
        if (!m.Open(x + ox, y + oy)) continue;
        Part("wall" + zone).Side(c, new Vector3(ox, 0, -oy), High); if (hidden == 0 && oy >= 0) faces.Add((c + new Vector3(ox, 0, -oy), new Vector3(ox, 0, -oy))); // you never see the far side
        if (hidden == 0 && !m.Open(x + oy, y + ox) && !m.Open(x - oy, y - ox) && (x * 7 + y * 13) % 4 == 0 && !m.rooms.Any(r => x == r.cx || y == r.cy)) Prop("carved_pillar", c + new Vector3(ox, 0, -oy), 1, root);
      }
    }
    Transform Group(string zone) { if (!int.TryParse(zone, out int k)) return root; if (!secret.TryGetValue(k, out var go)) { secret[k] = go = new GameObject("Secret " + k); go.transform.SetParent(root, false); } return go.transform; }
    foreach (var (name, q) in parts) {
      var go = new GameObject(name); go.transform.SetParent(Group(name.Split(' ').Last()), false);
      go.AddComponent<MeshFilter>().sharedMesh = q.Mesh(); var skin = go.AddComponent<MeshRenderer>(); skin.sharedMaterial = Mat(name.Split(' ')[0], (name.EndsWith("boss") ? red : warm) * (name.StartsWith("cap") ? 0.3f : 1)); skin.shadowCastingMode = name.StartsWith("floor") ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.TwoSided;
    }
    foreach (var r in m.rooms) foreach (var (x, y, nx, ny) in new[] { (r.cx, r.y - 1, 0, 1), (r.cx, r.y + r.h, 0, -1), (r.x - 1, r.cy, 1, 0), (r.x + r.w, r.cy, -1, 0) }) {
      if (m.Open(x, y) || r.kind == "crack" || (r != m.boss && !m.rest && rng.NextDouble() < 0.35)) continue;
      var at = Space3.At(Level.Center(x, y)) + new Vector3(nx * 1.05f, 1.15f, -ny * 1.05f); Prop("torch", at, 1, root).transform.rotation = Quaternion.LookRotation(new Vector3(nx, 0, -ny)); torches.Add(at + new Vector3(nx, 0, -ny) * 0.55f + Vector3.up * 1.25f);
    }
    for (int i = m.open.Count(o => o) / 30; i > 0; i--) { int k = rng.Next(m.open.Length); if (m.open[k] && m.Secret(k) == 0) Prop(rng.Next(3) switch { 0 => "bone_scatter", 1 => "cave_fungi", _ => "mineral_outcrop" }, Space3.At(Level.Center(k % m.size, k / m.size)) + new Vector3((float)rng.NextDouble() - .5f, 0, (float)rng.NextDouble() - .5f) * 1.4f, 0.65f, root).transform.Rotate(0, rng.Next(360), 0); }
    Grow(faces, tops, rng); gates = Gates(m.gates); challengeGates = Gates(m.challengeGates);
  }
  // Moss, hanging moss and ivy, scattered over the walls as the web version does it (walldecor.js). One mesh for each kind.
  void Grow(List<(Vector3 at, Vector3 way)> faces, List<Vector3> tops, System.Random rng) {
    var kinds = new Dictionary<string, Quads>(); float R() => (float)rng.NextDouble(); void Put(string kind, Vector3 mid, Vector3 right, Vector3 up) { if (!kinds.TryGetValue(kind, out var q)) kinds[kind] = q = new Quads(); q.Patch(mid, right, up); }
    string Moss() => R() < 0.5f ? "moss" : "moss2"; void Carpet(Vector3 at, float wide, float deep) { var turn = Quaternion.Euler(0, R() * 360, 0); Put(Moss(), at, turn * Vector3.right * wide / 2, turn * Vector3.forward * deep / 2); }
    foreach (var c in tops) if (R() < 0.42f) for (int i = R() < 0.4f ? 2 : 1; i > 0; i--) { float s = 1.1f + R() * 1.3f; Carpet(c + new Vector3((R() - .5f) * 1.6f, High + 0.01f + i * 0.005f, (R() - .5f) * 1.6f), s, s * (0.75f + R() * 0.5f)); }
    foreach (var (foot, way) in faces) {
      if (torches.Any(t => Mathf.Abs(t.x - foot.x) < 1.3f && Mathf.Abs(t.z - foot.z) < 1.3f)) continue; // it would have burnt
      var right = Vector3.Cross(way, Vector3.up); float w = way.z < 0 ? 1 : 0.6f; Vector3 On(float wide, float high, float off) => foot + right * ((R() - .5f) * wide) + Vector3.up * high + way * off; // the walls facing you carry the most
      if (R() < 0.45f * w) { float tall = 0.9f + R() * 1.7f; Put("hang", On(1.2f, High + 0.05f - tall / 2, 0.03f + R() * 0.02f), right * (0.45f + R() * 0.5f), Vector3.up * tall / 2); }
      if (R() < 0.16f * w) { float tall = 1.6f + R() * 1.5f; Put("ivy", On(0.9f, tall / 2, 0.055f), right * (0.6f + R() * 0.45f), Vector3.up * tall / 2); }
      if (R() < 0.45f * w) { float s = 0.4f + R() * 0.5f; var spin = Quaternion.AngleAxis(R() * 360, way); Put(Moss(), On(1.2f, 0.3f + R() * R() * 2, 0.025f), spin * right * s, spin * Vector3.up * s * 0.75f); }
      if (R() < 0.36f) Carpet(On(1.4f, 0.012f + R() * 0.004f, 0.3f + R() * 0.3f), 1.2f + R() * 1.2f, 0.9f + R() * 0.9f);
    }
    foreach (var (kind, q) in kinds) { var go = new GameObject(kind); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = q.Mesh(); var skin = go.AddComponent<MeshRenderer>(); skin.sharedMaterial = Resources.Load<Material>("Stone/" + kind); skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
  }
  GameObject Gates(List<Tile> tiles) {
    var all = new GameObject("Gates"); all.transform.SetParent(root, false);
    foreach (var t in tiles) { bool across = !(Solid(t.x - 1, t.y) && Solid(t.x + 1, t.y)); var bar = Prop("gate", Space3.At(Level.Center(t)), 1, all.transform); bar.transform.localScale = new Vector3(2 / 2.92f, 1, 1); if (across) bar.transform.rotation = Quaternion.Euler(0, 90, 0); }
    bool Solid(int x, int y) => !g.map.Open(x, y) || tiles.Any(t => t.x == x && t.y == y);
    all.transform.position = Vector3.down * 3.4f; return all;
  }

  public void Update(float dt) {
    var you = Space3.At(g.p.pos); lantern.transform.position = you + new Vector3(0, 3.4f, -1); int n = 0; fires.Clear();
    foreach (var at in torches.OrderBy(t => (t - you).sqrMagnitude).Take(Lights)) { lamps[n].enabled = true; lamps[n].transform.position = at; fires.Add((Vector3.MoveTowards(at, new Vector3(at.x, 1.1f, at.z), 0.2f), 1, Flame)); lamps[n++].intensity = 10 + Mathf.PerlinNoise(Time.time * 5, n * 9) * 6; }
    for (; n < Lights; n++) lamps[n].enabled = false;
    void Slide(GameObject door, List<Tile> tiles) { if (tiles.Count > 0) door.transform.position = Vector3.MoveTowards(door.transform.position, g.level.IsWall(Level.Center(tiles[0])) ? Vector3.zero : Vector3.down * 3.4f, dt * 9); }
    Slide(gates, g.map.gates); Slide(challengeGates, g.map.challengeGates); foreach (var (k, go) in secret) go.SetActive(g.level.Shown(k));
    foreach (var p in g.props) { if (!shown.TryGetValue(p, out var s)) { var go = Place(p); shown[p] = s = (go, go.GetComponentInChildren<Light>()); } Move(p, s.go, s.lamp, dt); }
    if (shown.Count > g.props.Count) foreach (var p in shown.Keys.Where(k => !g.props.Contains(k)).ToList()) { Object.Destroy(shown[p].go); shown.Remove(p); }
  }
  GameObject Place(Prop p) {
    var at = Space3.At(p.pos);
    if (p.kind is "crack" or "seal") { var box = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(box.GetComponent<Collider>()); box.transform.SetParent(root, false); box.transform.position = at + Vector3.up * High / 2; box.transform.localScale = new Vector3(2, High, 2); var m = new Material(Resources.Load<Material>("Stone/wall")); m.SetColor("_BaseColor", new Color(1.1f, .8f, .6f)); box.GetComponent<MeshRenderer>().sharedMaterial = m; if (p.kind == "seal") Fx.Orb(box.transform, 0.53f, 0.22f, Space3.Rgb(p.color)); return box; }
    if (p.kind is "trader" or "shady") { var a = new Actor(new Body { model = "trader", tint = p.kind == "shady" ? "shady" : null }); var body = new Body { model = "trader", pos = p.pos }; var holder = new GameObject(p.kind); holder.transform.SetParent(root, false); holder.AddComponent<Standing>().Set(a, body); return holder; }
    string file = p.kind switch { "stairs" => "teleporter", "vent" => "ventgrate", "pool" => null, "saw" => "sawblade", "plate" => "arrowplate", "cursed" => "chest", "rune" => "runeplate", "trial" or "pillar" => "brazier", "dial" or "tablet" => "pedestal", "portal" => "teleporter", "note" => "scroll", "embers" => null, _ => p.kind };
    var go = file != null ? Prop(file, at, 1, root) : new GameObject("pool"); go.transform.SetParent(root, true); go.transform.position = at;
    if (p.kind is "dial" or "tablet" or "pillar") Fx.Orb(go.transform, 1.9f, 0.45f, Space3.Rgb(p.color)); if (p.kind == "tablet") Prop("scroll", at + Vector3.up * 1.1f, 1, go.transform); if (p.kind == "embers") Fx.Orb(go.transform, 0.8f, 0.7f, Space3.Rgb(p.color)); if (p.kind == "note") { go.transform.position = at + Vector3.up * 0.9f; Fx.Orb(go.transform, 0, 0.8f, new Color(1, .85f, .55f, .18f)); }
    if (p.kind == "pool") { var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.Destroy(disc.GetComponent<Collider>()); disc.transform.SetParent(go.transform, false); disc.transform.localScale = new Vector3((float)p.t * 2, 0.02f, (float)p.t * 2); var m = new Material(Resources.Load<Material>("Stone/cap")); m.SetColor("_BaseColor", g.theme == "frozen" ? new Color(.5f, .8f, 1) : new Color(.35f, .5f, .25f)); m.SetFloat("_Smoothness", 0.85f); disc.GetComponent<MeshRenderer>().sharedMaterial = m; }
    if (p.kind is "pillar" or "portal" or "embers" or "stairs" or "bonfire" or "brazier" or "trial" or "rune" or "cursed" or "shrine" or "vent") {
      var l = new GameObject("Light").AddComponent<Light>(); l.transform.SetParent(go.transform, false); l.transform.localPosition = Vector3.up * (p.kind == "bonfire" ? 2 : 1.2f); l.type = LightType.Point; l.range = p.kind == "bonfire" ? 12 : 5; l.intensity = 0;
      l.color = p.kind switch { "stairs" => new Color(.5f, .8f, 1), "cursed" => new Color(.7f, .3f, 1), "shrine" => new Color(1, .25f, .35f), _ when p.color != 0 => Space3.Rgb(p.color), _ => new Color(1, .55f, .2f) };
    }
    return go;
  }
  static readonly Color Flame = new(1, .5f, .14f);
  void Move(Prop p, GameObject go, Light l, float dt) {
    bool lit = p.kind switch { "stairs" => p.on || g.bossDead, "bonfire" or "cursed" => true, "shrine" or "trial" => !p.used, _ => p.on };
    if (lit && p.kind is ("bonfire" or "brazier" or "trial" or "pillar") && (go.transform.position - lantern.transform.position).sqrMagnitude < 500) fires.Add(p.kind == "bonfire" ? (go.transform.position + Vector3.up * 0.35f, 2.4f, Flame) : (go.transform.position + Vector3.up * 1.05f, 1.3f, p.kind == "trial" || p.color == 0 ? Flame : Space3.Rgb(p.color)));
    if (l) { l.intensity = Mathf.MoveTowards(l.intensity, lit ? p.kind == "bonfire" ? 24 : 14 : p.kind == "vent" ? (float)p.t * 5 : 0, dt * 60); l.enabled = l.intensity > 0 && (go.transform.position - lantern.transform.position).sqrMagnitude < 500; } // only the lamps you could see
    switch (p.kind) {
      case "seal": go.transform.position = Space3.At(p.pos, Mathf.MoveTowards(go.transform.position.y, p.on ? -High / 2 - 0.3f : High / 2, dt * 2.2f)); break;
      case "note": case "portal": go.transform.Rotate(0, dt * (p.on ? 240 : 40), 0); break;
      case "spikes": go.transform.position = Space3.At(p.pos, Mathf.MoveTowards(go.transform.position.y, p.t == 0 ? -0.75f : p.t < 1 ? -0.5f : 0, dt * 8)); break;
      case "saw": go.transform.position = Space3.At(p.pos); go.transform.Rotate(0, 720 * dt, 0); break;
      case "chest": case "cursed": if (p.on) go.transform.localScale = Vector3.MoveTowards(go.transform.localScale, new Vector3(1, 0.7f, 1), dt); break;
    }
  }

  // Builds one mesh out of many squares.
  class Quads {
    readonly List<Vector3> v = new(), n = new(); readonly List<Vector2> uv = new(); readonly List<int> tri = new();
    void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 up, int turn, float tall) {
      int i = v.Count; v.AddRange(new[] { a, b, c, d }); for (int k = 0; k < 4; k++) n.Add(up);
      var t = new[] { new Vector2(0, 0), new Vector2(0, tall), new Vector2(1, tall), new Vector2(1, 0) }; for (int k = 0; k < 4; k++) uv.Add(t[(k + turn) % 4]);
      tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
    }
    public void Flat(Vector3 c, int turn) => Add(c + new Vector3(-1, 0, -1), c + new Vector3(-1, 0, 1), c + new Vector3(1, 0, 1), c + new Vector3(1, 0, -1), Vector3.up, turn, 1);
    public void Side(Vector3 c, Vector3 way, float high) { var right = Vector3.Cross(way, Vector3.up); var at = c + way; Add(at - right, at - right + Vector3.up * high, at + right + Vector3.up * high, at + right, way, 0, high / 2); }
    public void Patch(Vector3 mid, Vector3 right, Vector3 up) => Add(mid - right - up, mid - right + up, mid + right + up, mid + right - up, Vector3.Cross(up, right).normalized, 0, 1);
    public Mesh Mesh() { var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateTangents(); m.RecalculateBounds(); return m; }
  }
}
// A shopkeeper: a character that only stands there.
public class Standing : MonoBehaviour { Actor actor; Body body; public void Set(Actor a, Body b) { actor = a; body = b; } void Update() => actor.Show(body, Time.deltaTime); void OnDestroy() => actor.Remove(); }
