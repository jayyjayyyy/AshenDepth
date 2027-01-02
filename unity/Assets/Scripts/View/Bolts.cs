using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// What flies through the air: every spell and weapon has a shape of its own, pointing along +Z, built from turned profiles.
public partial class Fx {
  static Material solid; static Material Solid { get { if (!solid) { solid = Make(10, null); solid.SetFloat("_ZWrite", 1); } return solid; } }
  static readonly Dictionary<string, Mesh> turned = new();
  // A profile spun around Z: pairs of (how far along, how wide). Light from above is painted in, so it reads in a dark room.
  static Mesh Spun(string key, int sides, params (float z, float r)[] line) {
    if (turned.TryGetValue(key, out var m)) return m; var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
    for (int i = 0; i + 1 < line.Length; i++) for (int k = 0; k < sides; k++) {
      Vector3 At((float z, float r) p, int n) { float a = n * Mathf.PI * 2 / sides; return new Vector3(Mathf.Cos(a) * p.r, Mathf.Sin(a) * p.r, p.z); }
      var q = new[] { At(line[i], k), At(line[i], k + 1), At(line[i + 1], k + 1), At(line[i + 1], k) }; float up = Mathf.Sin((k + .5f) * Mathf.PI * 2 / sides), lit = Mathf.Lerp(.38f, 1, up * .5f + .5f); int from = v.Count;
      v.AddRange(q); c.AddRange(Enumerable.Repeat(new Color(lit, lit, lit, 1), 4)); t.AddRange(new[] { from, from + 1, from + 2, from, from + 2, from + 3 });
    }
    m = new Mesh(); m.SetVertices(v); m.SetColors(c); m.SetUVs(0, v.Select(p => (Vector2)p).ToList()); m.SetTriangles(t, 0); return turned[key] = m;
  }
  static Mesh Round => Spun("round", 10, (-.5f, 0), (-.43f, .25f), (-.25f, .43f), (0, .5f), (.25f, .43f), (.43f, .25f), (.5f, 0));
  static Mesh Tail => Spun("tail", 8, (.5f, 0), (.38f, .3f), (.1f, .46f), (-.35f, .36f), (-1, .16f), (-1.9f, 0)); // a comet's
  static Mesh Spear => Spun("spear", 7, (1.25f, 0), (.8f, .1f), (.72f, .045f), (.42f, .055f), (.36f, .105f), (.28f, .055f), (-.12f, .05f), (-.18f, .1f), (-.26f, .05f), (-.7f, .045f), (-.76f, .09f), (-.84f, .045f), (-1.1f, .03f), (-1.18f, .085f), (-1.28f, 0)); // knuckles along a long bone
  static Mesh Spike => Spun("spike", 5, (.34f, 0), (0, .045f), (-.05f, 0));
  static Mesh Shard => Spun("shard", 6, (.95f, 0), (.35f, .17f), (-.15f, .2f), (-.6f, 0));
  static Mesh Shaft => Spun("shaft", 5, (.5f, .018f), (-.55f, .018f));
  static Mesh Head => Spun("head", 4, (.78f, 0), (.48f, .07f), (.52f, 0));
  static Mesh Blade => Spun("blade", 4, (.5f, 0), (.34f, .06f), (-.06f, .07f), (-.08f, .17f), (-.13f, .17f), (-.15f, .035f), (-.38f, .045f), (-.42f, 0));

  static string Kind(string look) => look switch {
    "rock" => "rock", "web" => "web", "bone_spear" => "spear", "soul_bolt" or "death_coil" or "wailing_spirits" or "death" => "soul", "life_siphon" => "blood", "fireball" or "fire" => "fire", "ice_lance" => "ice", "wind_blade" => "wind", "juggled_dagger" or "knife_fan" => "knife",
    "arrow" or "arrow_shot" or "multishot" or "piercing_shot" or "explosive_arrow" or "frost_arrow" or "grapple_arrow" or "hunters_volley" or "starfall_barrage" => "arrow", _ => "orb" };

  GameObject Launch(Shot s) {
    var go = new GameObject("shot"); go.transform.SetParent(root, false); var c = Space3.Rgb(s.color); float r = (float)s.r; var hot = Color.Lerp(c, Color.white, .55f); var bone = new Color(.93f, .88f, .74f);
    MeshRenderer Add(Mesh m, Vector3 at, Quaternion turn, Vector3 size, Color color, Material mat) => Piece(m, at, turn, size, color, mat, go.transform);
    void Glowing(float wide, float strong) { Add(Tail, Vector3.zero, Quaternion.identity, Vector3.one * wide, Dim(c, .4f * strong), Glow); Add(Tail, Vector3.zero, Quaternion.identity, new Vector3(.55f, .55f, .7f) * wide, Dim(hot, .6f * strong), Glow); }
    switch (Kind(s.look)) {
      case "rock": Add(Rock, Vector3.zero, Random.rotation, Vector3.one * r * Random.Range(1.5f, 2.3f), Color.white, Stone); break;
      case "soul": { // a skull in flames, its face turned up to you
        float big = Mathf.Max(.55f, r * 1.8f); var face = Quaternion.Euler(-38, 0, 0); Vector3 On(float x, float y, float z) => face * new Vector3(x, y, z) * big; Glowing(big * 1.5f, 1); var skull = s.look == "wailing_spirits" ? Color.Lerp(c, Color.white, .5f) : bone;
        Add(Round, Vector3.zero, face, new Vector3(.86f, .9f, 1) * big, skull, Solid); Add(Round, On(0, -.34f, .2f), face, new Vector3(.56f, .36f, .5f) * big, skull * new Color(.8f, .8f, .8f, 1), Solid);
        foreach (int side in new[] { -1, 1 }) { Add(Round, On(.19f * side, -.02f, .4f), face, Vector3.one * .25f * big, new Color(.03f, .05f, .04f), Solid); Add(Round, On(.19f * side, -.02f, .48f), face, Vector3.one * .14f * big, hot, Glow); } break;
      }
      case "spear": // a spear of bone, barbed, with the grave's light around it
        Add(Spear, Vector3.zero, Quaternion.identity, new Vector3(1.5f, 1.5f, 1.15f), bone, Solid); for (int i = 0; i < 6; i++) { var around = Quaternion.Euler(0, 0, i * 120 + (i > 2 ? 60 : 0)); Add(Spike, around * new Vector3(0, .09f, i > 2 ? .38f : .84f), around * Quaternion.Euler(-148, 0, 0), new Vector3(1.3f, 1.3f, .95f), bone * new Color(.9f, .88f, .82f, 1), Solid); }
        Add(Tail, Vector3.forward * .5f, Quaternion.identity, new Vector3(.62f, .62f, 1.25f), new Color(.35f, 1, .6f, .3f), Glow); break;
      case "blood": Glowing(.7f, 1.2f); for (int i = 0; i < 3; i++) Add(Round, Quaternion.Euler(0, 0, i * 120) * Vector3.up * .34f, Quaternion.identity, Vector3.one * .17f, c, Solid); break;
      case "fire": Add(Round, Vector3.zero, Quaternion.identity, Vector3.one * r * 1.3f, new Color(1, .86f, .5f), Solid); Glowing(r * 2.6f, 1.1f); break;
      case "ice": Add(Shard, Vector3.zero, Quaternion.identity, Vector3.one * 1.1f, Color.Lerp(c, Color.white, .35f), Solid); Add(Shard, new Vector3(.12f, 0, -.3f), Quaternion.Euler(0, 16, 0), Vector3.one * .55f, c, Solid); Add(Shard, new Vector3(-.12f, 0, -.3f), Quaternion.Euler(0, -16, 0), Vector3.one * .55f, c, Solid); Glowing(.5f, .7f); break;
      case "wind": Add(Slice(150, .72f), Vector3.back * .5f, Quaternion.identity, Vector3.one * 1.5f, hot, Glow); Add(Slice(120, .5f), Vector3.back * .75f, Quaternion.identity, Vector3.one * 1.35f, Dim(c, .5f), Glow); break;
      case "knife": Add(Blade, Vector3.zero, Quaternion.identity, Vector3.one * 1.25f, new Color(.86f, .88f, .94f), Solid); Add(Round, Vector3.back * .42f, Quaternion.identity, Vector3.one * .13f, c, Solid); break;
      case "arrow": {
        bool plain = s.look is "arrow" or "arrow_shot" or "multishot"; Add(Shaft, Vector3.zero, Quaternion.identity, new Vector3(1.5f, 1.5f, 1), new Color(.62f, .44f, .26f), Solid); Add(Head, Vector3.zero, Quaternion.identity, Vector3.one, plain ? new Color(.8f, .82f, .88f) : hot, Solid);
        foreach (int turn in new[] { 0, 90 }) Add(Bar, Vector3.back * .56f, Quaternion.Euler(0, 0, turn), new Vector3(.15f, 1, .2f), plain ? new Color(.86f, .8f, .66f) : c, Solid); if (!plain) Add(Tail, Vector3.forward * .35f, Quaternion.identity, new Vector3(.42f, .42f, .62f), Dim(c, .65f), Glow); break;
      }
      case "web": Add(Round, Vector3.zero, Quaternion.identity, Vector3.one * r, new Color(.9f, .9f, .95f, .9f), Solid); for (int i = 0; i < 4; i++) Add(Shaft, Vector3.back * .2f, Quaternion.Euler(0, 0, i * 90) * Quaternion.Euler(-50, 0, 0), new Vector3(1.4f, 1.4f, .8f), new Color(.85f, .85f, .92f, .8f), Solid); break;
      default: Add(Round, Vector3.zero, Quaternion.identity, Vector3.one * r * 1.2f, hot, Glow); Glowing(r * 2.2f, 1); for (int i = 0; i < 2; i++) Add(Slice(300, .86f), Vector3.zero, Quaternion.Euler(70 * i + 20, 0, 90 * i), Vector3.one * r * 1.9f, Dim(c, .7f), Glow); break;
    }
    return go;
  }

  void Fly(Shot s, GameObject go, float dt) {
    string kind = Kind(s.look); float gone = 1 - (float)(s.left / s.far), age = Time.time; var at = Space3.At(s.pos, kind == "rock" ? 0.3f + Mathf.Sin(gone * Mathf.PI) * 1.1f : 1); var c = Space3.Rgb(s.color); var along = Quaternion.LookRotation(Space3.At(s.dir));
    if (kind == "soul") at += along * Vector3.right * (Mathf.Sin(age * 11 + go.GetHashCode() % 100) * .1f) + Vector3.up * (Mathf.Sin(age * 8) * .07f);
    go.transform.SetPositionAndRotation(at, kind switch { "rock" => Quaternion.Euler(age * 540, age * 320, 0), "knife" => along * Quaternion.Euler(age * 1100, 0, 0), "spear" or "ice" or "blood" => along * Quaternion.Euler(0, 0, age * (kind == "blood" ? 420 : 200)), "orb" => along * Quaternion.Euler(0, 0, age * 300), _ => along });
    void Puff(float a_second, Color color, float size, float life, float spread, float rise) { if (Random.value < dt * a_second) mist.Emit(new ParticleSystem.EmitParams { position = at - Space3.At(s.dir) * .25f + Random.insideUnitSphere * .12f, velocity = Random.insideUnitSphere * spread + Vector3.up * rise, startColor = color, startSize = size * Random.Range(.7f, 1.3f), startLifetime = life * Random.Range(.7f, 1.3f) }, 1); }
    switch (kind) {
      case "rock": Puff(14, new Color(.3f, .25f, .2f), .25f, .4f, .4f, 0); break;
      case "soul": Puff(60, Dim(c, .7f), .42f, .5f, .5f, .6f); break;
      case "spear": Puff(45, new Color(.25f, .9f, .5f, .5f), .26f, .45f, .5f, .2f); break;
      case "fire": Puff(70, new Color(1, .42f, .1f), .5f, .4f, .6f, 1); break;
      case "ice": Puff(35, Dim(c, .6f), .2f, .5f, .5f, -.3f); break;
      case "blood": Puff(40, c, .22f, .45f, .3f, -.6f); break;
      case "orb": Puff(40, Dim(c, .7f), .28f, .4f, .4f, .2f); break;
      case "arrow": if (s.look is not ("arrow" or "arrow_shot" or "multishot")) Puff(26, Dim(c, .6f), .16f, .3f, .2f, 0); break;
    }
  }
}
