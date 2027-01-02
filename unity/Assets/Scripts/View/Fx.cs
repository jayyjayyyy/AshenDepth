using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Short-lived shapes: rings, blows, warnings on the floor, beams, sparks, and things in flight.
public partial class Fx {
  class Shape { public GameObject go; public MeshRenderer skin; public Color color; public float t, life, from, to; public bool warn; public Transform fill; }
  static Material glow, cover, ghost, shade; static Texture2D soft;
  public static Material Glow => glow ? glow : glow = Make(1, null);
  static Material Cover => cover ? cover : cover = Make(10, null);
  public static Material Ghost { get { if (!ghost) { ghost = Make(10, null); ghost.color = new Color(.55f, .4f, .8f, .22f); } return ghost; } }
  static Material Make(int dst, Texture tex) { var m = new Material(Resources.Load<Shader>("Fx")); m.SetFloat("_Dst", dst); if (tex) m.mainTexture = tex; return m; }
  static Texture2D Soft { get { if (soft) return soft; soft = new Texture2D(64, 64); for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) { float k = Mathf.Clamp01(1 - new Vector2(x - 31.5f, y - 31.5f).magnitude / 32); soft.SetPixel(x, y, new Color(1, 1, 1, k * k)); } soft.Apply(); return soft; } }

  readonly Transform root = new GameObject("Effects").transform; readonly List<Shape> shapes = new(); readonly Dictionary<object, GameObject> held = new();
  readonly Dictionary<(float, float), Mesh> meshes = new(); readonly MaterialPropertyBlock block = new(); readonly ParticleSystem sparks, fire, ash, mist; static readonly int ColorId = Shader.PropertyToID("_Color");
  public float shake;

  public Fx() {
    sparks = new GameObject("Sparks").AddComponent<ParticleSystem>(); sparks.transform.SetParent(root, false); sparks.Stop();
    var main = sparks.main; main.loop = true; main.maxParticles = 600; main.gravityModifier = 0.9f; main.simulationSpace = ParticleSystemSimulationSpace.World;
    var emission = sparks.emission; emission.enabled = false; var fade = sparks.sizeOverLifetime; fade.enabled = true; fade.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0));
    sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial = Make(1, Soft); sparks.Play();
    fire = Cloud("Fire", 500, sparks, new(0, 1), new(0.25f, 0.8f), new(1, 0)); var hotter = Make(1, Soft); hotter.color = new Color(3, 1.1f, 0.8f); fire.GetComponent<ParticleSystemRenderer>().sharedMaterial = hotter; /* bright enough to bloom, or the lamp beside it washes it out */ ash = Cloud("Ash", 160, sparks, new(0, 0), new(0.3f, 1), new(1, 0)); mist = Cloud("Mist", 400, sparks, new(0, 0.7f), new(0.2f, 1), new(1, 0));
  }
  // Soft glowing specks that grow and fade: curve points over their life.
  ParticleSystem Cloud(string name, int most, ParticleSystem like, Keyframe a, Keyframe b, Keyframe c) {
    var s = new GameObject(name).AddComponent<ParticleSystem>(); s.transform.SetParent(root, false); s.Stop(); var main = s.main; main.loop = true; main.maxParticles = most; main.simulationSpace = ParticleSystemSimulationSpace.World; var emission = s.emission; emission.enabled = false;
    var size = s.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(a, b, c)); s.GetComponent<ParticleSystemRenderer>().sharedMaterial = like.GetComponent<ParticleSystemRenderer>().sharedMaterial; s.Play(); return s;
  }
  float burn, drift;
  // Flames on everything that burns, and ash hanging in the air around you: glowing in a forge, pale on a frozen floor.
  void Air(Game g, float dt, List<(Vector3 at, float size, Color color)> fires) {
    for (burn += dt * 30; burn >= 1; burn--) foreach (var (at, size, color) in fires) {
      var off = Random.insideUnitSphere * (0.13f * size); off.y = 0; fire.Emit(new ParticleSystem.EmitParams { position = at + off, velocity = -off * 1.6f + Vector3.up * (Random.Range(1, 1.9f) * Mathf.Sqrt(size)), startColor = Color.Lerp(color, new Color(1, .82f, .45f), Random.value * 0.45f) * 0.9f, startSize = Random.Range(0.35f, 0.75f) * size, startLifetime = Random.Range(0.28f, 0.6f) }, 1);
      if (Random.value < 0.03f) sparks.Emit(new ParticleSystem.EmitParams { position = at, velocity = Random.insideUnitSphere + Vector3.up * 3.4f, startColor = color, startSize = 0.07f, startLifetime = 1.1f }, 1);
    }
    var you = Space3.At(g.p.pos); bool hot = g.theme == "forge" || g.bossLocked && !g.bossDead;
    for (drift += dt * 22; drift >= 1; drift--) { bool ember = Random.value < (hot ? 0.75f : 0.15f); ash.Emit(new ParticleSystem.EmitParams { position = you + new Vector3(Random.Range(-13f, 13f), Random.Range(0.2f, 5), Random.Range(-7f, 10f)), velocity = new Vector3(Random.Range(-.35f, .35f), ember ? Random.Range(.3f, .9f) : Random.Range(-.3f, .1f), Random.Range(-.3f, .3f)), startColor = ember ? new Color(1, .42f, .12f) : g.theme == "frozen" ? new Color(.5f, .65f, .8f, .7f) : new Color(.4f, .38f, .38f, .5f), startSize = Random.Range(0.05f, ember ? 0.11f : 0.14f), startLifetime = Random.Range(3f, 6f) }, 1); }
  }

  // A flat slice of a ring, one metre in radius, centred on +Z. inner is the hole (0 = a full disc).
  Mesh Slice(float degrees, float inner) {
    if (meshes.TryGetValue((degrees, inner), out var m)) return m;
    int n = Mathf.Max(6, (int)(degrees / 7)); var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
    for (int i = 0; i <= n; i++) {
      float a = (i / (float)n - 0.5f) * degrees * Mathf.Deg2Rad; var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); v.Add(d * inner); v.Add(d); c.Add(new Color(1, 1, 1, inner > 0 ? 0 : 0.35f)); c.Add(Color.white);
      if (i > 0) { int k = i * 2; tri.AddRange(new[] { k - 2, k - 1, k, k, k - 1, k + 1 }); }
    }
    m = new Mesh(); m.SetVertices(v); m.SetColors(c); m.SetUVs(0, v.Select(p => new Vector2(p.x, p.z)).ToList()); m.SetTriangles(tri, 0); return meshes[(degrees, inner)] = m;
  }
  static Mesh bar; static Mesh Bar { get { if (bar) return bar; bar = new Mesh { vertices = new Vector3[] { new(-.5f, 0, 0), new(.5f, 0, 0), new(-.5f, 0, 1), new(.5f, 0, 1) }, colors = Enumerable.Repeat(Color.white, 4).ToArray(), uv = new Vector2[4], triangles = new[] { 0, 2, 1, 1, 2, 3 } }; return bar; } }
  static Mesh ball; static Mesh Ball { get { if (ball) return ball; var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); ball = Object.Instantiate(g.GetComponent<MeshFilter>().sharedMesh); ball.colors = Enumerable.Repeat(Color.white, ball.vertexCount).ToArray(); Object.Destroy(g); return ball; } }

  static Material Stone => Resources.Load<Material>("Stone/rock");
  static Mesh rock; static Mesh Rock { get { // a ball with its corners knocked in, flat shaded
    if (rock) return rock; var b = Ball; var from = b.vertices; var v = new List<Vector3>(); var t = b.triangles; for (int i = 0; i < t.Length; i++) { var q = from[t[i]] * 2; v.Add(new Vector3(Mathf.Round(q.x * 1.6f), Mathf.Round(q.y * 1.6f), Mathf.Round(q.z * 1.6f)) * 0.17f + from[t[i]] * 0.55f); }
    rock = new Mesh(); rock.SetVertices(v); rock.SetUVs(0, v.Select(q => new Vector2(q.x + q.z, q.y + q.z)).ToList()); rock.SetTriangles(Enumerable.Range(0, v.Count).ToArray(), 0); rock.RecalculateNormals(); rock.RecalculateTangents(); return rock;
  } }

  MeshRenderer Piece(Mesh mesh, Vector3 at, Quaternion turn, Vector3 scale, Color color, Material mat, Transform parent = null) {
    var go = new GameObject("fx"); go.transform.SetParent(parent ? parent : root, false); go.transform.localPosition = at; go.transform.localRotation = turn; go.transform.localScale = scale;
    go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; Paint(r, color); return r;
  }
  // A small glowing ball on something, to give it a colour you can read from above.
  public static void Orb(Transform on, float high, float size, Color color) { var go = new GameObject("orb"); go.transform.SetParent(on, false); go.transform.localPosition = Vector3.up * high; go.transform.localScale = Vector3.one * size; go.AddComponent<MeshFilter>().sharedMesh = Ball; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = Glow; var b = new MaterialPropertyBlock(); b.SetColor(ColorId, color); r.SetPropertyBlock(b); }
  // A soft dark patch on the floor, one metre across. It stays down when its owner leaps, so you see where they'll land.
  static Mesh patch;
  public static Transform Shadow() {
    if (!shade) { shade = Make(10, Soft); shade.color = new Color(0, 0, 0, .8f); shade.renderQueue--; } // under the rings and warnings
    if (!patch) patch = new Mesh { vertices = new Vector3[] { new(-.5f, 0, -.5f), new(.5f, 0, -.5f), new(-.5f, 0, .5f), new(.5f, 0, .5f) }, colors = Enumerable.Repeat(Color.white, 4).ToArray(), uv = new Vector2[] { new(0, 0), new(1, 0), new(0, 1), new(1, 1) }, triangles = new[] { 0, 2, 1, 1, 2, 3 } };
    var go = new GameObject("shadow"); go.AddComponent<MeshFilter>().sharedMesh = patch; go.AddComponent<MeshRenderer>().sharedMaterial = shade; return go.transform;
  }
  void Paint(Renderer r, Color c) { block.SetColor(ColorId, c); r.SetPropertyBlock(block); }
  Shape Add(MeshRenderer r, Color color, double life, float from, float to) { var s = new Shape { go = r.gameObject, skin = r, color = color, life = Mathf.Max(0.05f, (float)life), from = from, to = to }; shapes.Add(s); return s; }

  public void Cue(Cue c) {
    var color = Space3.Rgb(c.color, 0.85f); float r = (float)c.r, time = (float)c.time; var at = Space3.At(c.a, 0.06); var turn = c.b.Length > 0 ? Quaternion.LookRotation(Space3.At(c.b)) : Quaternion.identity;
    switch (c.kind) {
      case "ring": Add(Piece(Slice(360, 0.72f), at + Vector3.up * 0.05f, Quaternion.identity, Vector3.one, color, Glow), color, time, r * 0.25f, r); break;
      case "arc": Add(Piece(Slice((float)System.Math.Min(360, c.w > 0 ? c.w : 360), c.style == "fire" ? 0.05f : 0.45f), at + Vector3.up * 0.9f, turn, Vector3.one, color, Glow), color, time, r * 0.7f, r); if (c.style == "fire") Burst(Space3.At(c.a, 1), Space3.Rgb(0xff8a2a), 40, Space3.At(c.b).normalized * r * 1.6f); break;
      case "pool": Add(Piece(Slice(360, 0), at, Quaternion.identity, Vector3.one, Dim(color, .45f), Cover), Dim(color, .45f), time, r, r); break;
      case "warn": Warn(Slice(360, 0), at, Quaternion.identity, new Vector3(r, 1, r), color, time); break;
      case "warncone": Warn(Slice((float)c.w, 0), at, turn, new Vector3(r, 1, r), color, time); break;
      case "warnline": { var d = Space3.At(c.b) - Space3.At(c.a); Warn(Bar, at, Quaternion.LookRotation(d), new Vector3((float)c.w, 1, d.magnitude), color, time); break; }
      case "beam": Line(c.a, c.b, color, time); break;
      case "bolt": for (int i = 1; i < c.path.Count; i++) Line(c.path[i - 1], c.path[i], color, time); break;
      case "sparks": Burst(Space3.At(c.a, 0.9), color, (int)r, Vector3.zero); break;
      case "shake": shake = Mathf.Max(shake, r); break;
    }
  }
  static Color Dim(Color c, float a) { c.a = a; return c; }
  void Line(V a, V b, Color color, float time) { var d = Space3.At(b) - Space3.At(a); if (d.sqrMagnitude < 0.01f) return; var s = Add(Piece(Bar, Space3.At(a, 1), Quaternion.LookRotation(d), new Vector3(0.28f, 1, d.magnitude), color, Glow), color, time, 0, 0); }
  // Fills up from the middle: it goes off when the fill reaches the edge.
  void Warn(Mesh mesh, Vector3 at, Quaternion turn, Vector3 size, Color color, float time) {
    var back = Piece(mesh, at, turn, size, Dim(color, .28f), Cover); var s = Add(back, Dim(color, .28f), time, 0, 0); s.warn = true; s.fill = Piece(mesh, Vector3.up * 0.02f, Quaternion.identity, Vector3.zero, Dim(color, .4f), Cover, back.transform).transform;
  }
  void Burst(Vector3 at, Color color, int n, Vector3 push) {
    for (int i = 0; i < n; i++) { var p = new ParticleSystem.EmitParams { position = at, velocity = push * Random.Range(0.4f, 1f) + Random.insideUnitSphere * 4 + Vector3.up * 2.5f, startColor = color, startSize = Random.Range(0.12f, 0.34f), startLifetime = Random.Range(0.3f, 0.75f) }; sparks.Emit(p, 1); }
  }

  public void Update(Game g, float dt, List<(Vector3 at, float size, Color color)> fires) {
    Air(g, dt, fires);
    for (int i = shapes.Count - 1; i >= 0; i--) {
      var s = shapes[i]; s.t += dt; float k = s.t / s.life; if (k >= 1) { Object.Destroy(s.go); shapes.RemoveAt(i); continue; }
      if (s.warn) { bool bar = s.skin.GetComponent<MeshFilter>().sharedMesh == Bar; s.fill.localScale = bar ? new Vector3(1, 1, k) : new Vector3(k, 1, k); continue; }
      if (s.to > 0) { float r = Mathf.Lerp(s.from, s.to, 1 - (1 - k) * (1 - k)); s.go.transform.localScale = new Vector3(r, 1, r); }
      Paint(s.skin, Dim(s.color, s.color.a * (1 - k * k)));
    }
    var now = new HashSet<object>();
    foreach (var s in g.shots) {
      now.Add(s); if (!held.TryGetValue(s, out var go)) held[s] = go = Launch(s); Fly(s, go, dt);
    }
    foreach (var s in g.souls) { now.Add(s); if (!held.TryGetValue(s, out var go)) held[s] = go = Piece(Ball, default, default, Vector3.one * 0.45f, Space3.Rgb(0x6ad8ff), Glow).gameObject; go.transform.position = Space3.At(s.pos, 0.9 + Mathf.Sin(Time.time * 3) * 0.15); }
    foreach (var t in g.traps) { now.Add(t); if (!held.ContainsKey(t)) held[t] = Piece(Slice(360, 0.6f), Space3.At(t.pos, 0.07), default, new Vector3((float)t.r, 1, (float)t.r) * 0.6f, Space3.Rgb(0xffb060, 0.7f), Glow).gameObject; }
    foreach (var d in g.drops) {
      now.Add(d); if (!held.TryGetValue(d, out var go)) { ColorUtility.TryParseHtmlString(Data.Rarities[d.item.rarity].color, out var c); held[d] = go = Stage.Prop("lootbag", Space3.At(d.pos)); Piece(Bar, new Vector3(0, 0.2f, 0), Quaternion.Euler(-90, 0, 0), new Vector3(0.35f, 1, 3), Dim(c, .5f), Glow, go.transform); Piece(Slice(360, 0.5f), Vector3.up * 0.06f, default, Vector3.one * 0.9f, c, Glow, go.transform); }
    }
    foreach (var key in held.Keys.Where(k => !now.Contains(k)).ToList()) { if (key is Shot hit) Burst(held[key].transform.position, hit.look == "rock" ? new Color(.45f, .38f, .3f) : Space3.Rgb(hit.color), 9, Vector3.zero); Object.Destroy(held[key]); held.Remove(key); }
    shake = Mathf.MoveTowards(shake, 0, dt * 0.9f);
  }
  public void Clear() { foreach (var s in shapes) Object.Destroy(s.go); foreach (var h in held.Values) Object.Destroy(h); shapes.Clear(); held.Clear(); sparks.Clear(); fire.Clear(); ash.Clear(); mist.Clear(); }
}
