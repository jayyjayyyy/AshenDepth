using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// The simulation's floor is x and z with z toward the camera; Unity's z points away from it.
public static class Space3 {
  public static Vector3 At(V p, double y = 0) => new((float)p.x, (float)y, -(float)p.z);
  public static Quaternion Face(double yaw) => Quaternion.Euler(0, 180 - (float)yaw * Mathf.Rad2Deg, 0);
  public static Color Rgb(uint c, float a = 1) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, a);
}

// One character on screen. Its file is one metre tall with its feet on the floor; attack clips are named "attack@<when the blow lands>".
public class Actor {
  class Move { public AnimationClipPlayable play; public float length, strike, weight; }
  const float Bigger = 1.25f; // drawn a little larger than they are, to read well on a phone
  static readonly int Tint = Shader.PropertyToID("baseColorFactor");
  static readonly Dictionary<string, (GameObject body, AnimationClip[] clips)> files = new();
  readonly GameObject go; readonly Transform shadow = Fx.Shadow(); readonly Renderer[] skins; readonly Material[][] own; readonly Dictionary<string, Move> moves = new();
  PlayableGraph graph; AnimationMixerPlayable mixer; MaterialPropertyBlock block; Color tint; string tinted; readonly float height; readonly Cloth cloth; readonly List<TrailRenderer> trails = new();
  string attack; float attackT, attackAt, attackWait, attackSpeed, attackEnd, attackHit, flashT, deadT = -1, clock = Random.value * 5; int swings, flashes; Color flash; bool ghost, seen = true;

  public Actor(Body b) {
    if (!files.TryGetValue(b.model, out var f)) files[b.model] = f = (Resources.Load<GameObject>($"web/models/{b.model}"), Resources.LoadAll<AnimationClip>($"web/models/{b.model}"));
    go = f.body ? Object.Instantiate(f.body) : GameObject.CreatePrimitive(PrimitiveType.Capsule); go.name = b.model;
    skins = go.GetComponentsInChildren<Renderer>(); own = skins.Select(s => s.sharedMaterials).ToArray(); foreach (var s in skins) if (s is SkinnedMeshRenderer m) m.updateWhenOffscreen = true; // their rest-pose bounds can be off, which would hide them
    height = (float)b.height; swings = b.swings; flashes = b.flashes; block = new MaterialPropertyBlock();
    Dye(b.tint); cloth = new Cloth(go.transform);
    foreach (var w in go.GetComponentsInChildren<Transform>()) if (w.name.StartsWith("held-weapon") && w.GetComponentInChildren<Renderer>() is { } blade && blade && !blade.transform.name.Contains("shield")) {
      var tip = new GameObject("tip").transform; tip.SetParent(blade.transform, false); tip.localPosition = new Vector3(0, blade.localBounds.max.y, 0); var t = tip.gameObject.AddComponent<TrailRenderer>();
      t.sharedMaterial = Fx.Glow; t.time = 0.14f; t.minVertexDistance = 0.08f; t.startWidth = 0.32f; t.endWidth = 0; t.startColor = new Color(1, .88f, .7f, .55f); t.endColor = new Color(1, .6f, .3f, 0); t.emitting = false; trails.Add(t);
    }
    if (f.clips.Length == 0) return;
    var animator = go.GetComponentInChildren<Animator>(true); if (!animator) animator = go.AddComponent<Animator>(); // the importer puts it where the clips' paths start
    animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    graph = PlayableGraph.Create(b.model); graph.SetTimeUpdateMode(DirectorUpdateMode.Manual); mixer = AnimationMixerPlayable.Create(graph, f.clips.Length);
    for (int i = 0; i < f.clips.Length; i++) {
      var c = f.clips[i]; var name = c.name.Split('@'); var m = new Move { play = AnimationClipPlayable.Create(graph, c), length = c.length, strike = name.Length > 1 ? float.Parse(name[1], System.Globalization.CultureInfo.InvariantCulture) : 0 };
      graph.Connect(m.play, 0, mixer, i); moves[name[0]] = m;
    }
    if (moves.TryGetValue("idle", out var idle)) idle.weight = 1;
    AnimationPlayableOutput.Create(graph, "pose", animator).SetSourcePlayable(mixer); graph.Play();
  }

  void Dye(string how) {
    tinted = how; tint = how switch { null => Color.white, "golden" => new Color(3, 2.1f, .5f), "ash" => new Color(.6f, .45f, .38f), "risen" => new Color(.66f, .94f, .77f), "broken" => new Color(.6f, .6f, .7f), "swift" => new Color(1.3f, 1.3f, .6f), "explosive" => new Color(1.7f, .8f, .4f), "vampiric" => new Color(1.6f, .5f, .6f), "shielded" => new Color(.6f, .9f, 1.7f), "shady" => new Color(.55f, .45f, .7f), "echo" => new Color(.75f, .55f, 1.3f), _ => new Color(.8f, .7f, 1) };
    Paint(tint);
  }
  void Paint(Color c) { foreach (var s in skins) { if (c == Color.white) s.SetPropertyBlock(null); else { block.SetColor(Tint, c); s.SetPropertyBlock(block); } } }

  // near: on the screen or just off it. Everyone else on the floor keeps their place but isn't posed or drawn; that's most of them.
  public void Show(Body b, float dt, bool near = true) {
    if (near != seen) { seen = near; foreach (var s in skins) s.enabled = near; }
    shadow.gameObject.SetActive(near && b.fade > 0.6); shadow.position = Space3.At(b.pos, 0.03); shadow.localScale = Vector3.one * (float)(b.r * 3.4);
    bool down = b is Enemy { down: > 0 };
    var turn = Space3.Face(b.yaw); if (down) turn *= Quaternion.Euler(-80, 0, 0);
    go.transform.SetPositionAndRotation(Space3.At(b.pos, b.lift), Quaternion.Slerp(go.transform.rotation, turn, 1 - Mathf.Exp(-14 * dt)));
    go.transform.localScale = Vector3.one * (float)(b.height * Bigger * b.scale);
    if (b.swings != swings) { swings = b.swings; Strike(b.move, Mathf.Max(0.05f, (float)b.strikeIn)); }
    if (b.flashes != flashes) { flashes = b.flashes; flash = Space3.Rgb(b.flash) * 2.5f; flashT = 0.12f; }
    if (b.tint != tinted) Dye(b.tint);
    if (flashT > 0) { flashT -= dt; Paint(flashT > 0 ? Color.Lerp(tint, flash + tint, flashT / 0.12f) : tint); }
    if (b.fade < 0.6 != ghost) { ghost = !ghost; for (int i = 0; i < skins.Length; i++) skins[i].sharedMaterials = ghost ? own[i].Select(_ => Fx.Ghost).ToArray() : own[i]; }
    if (near) Pose(down ? null : b.moving ? "run" : "idle", dt); bool swing = near && attack != null && attackT > attackHit - 0.2f && attackT < attackHit + 0.14f; foreach (var t in trails) t.emitting = swing;
    if (cloth.Any && dt > 0) cloth.Swing(dt, near && !down && !ghost && skins.Any(r => r.isVisible));
  }
  // Speeds the clip up or slows it down so the blow lands exactly when the simulation says it does.
  void Strike(string how, float hitIn) {
    string name = how == "skill" && moves.ContainsKey("skill") ? "skill" : Random.value < 0.5f && moves.ContainsKey("attack_alt") ? "attack_alt" : "attack";
    if (!moves.TryGetValue(name, out var m)) return;
    attack = name; attackT = 0; attackHit = hitIn; attackSpeed = Mathf.Clamp(m.strike / hitIn, 0.5f, 2.2f); attackAt = Mathf.Max(0, m.strike - hitIn * attackSpeed); attackWait = Mathf.Max(0, hitIn - (m.strike - attackAt) / attackSpeed);
    attackEnd = hitIn + Mathf.Max(0.15f, Mathf.Min(0.45f, (m.length - m.strike) / attackSpeed));
  }
  void Pose(string want, float dt) {
    if (!graph.IsValid()) return;
    clock += dt; if (attack != null && (attackT += dt) > attackEnd) attack = null;
    string on = attack ?? (want != null && moves.ContainsKey(want) ? want : "idle"); float blend = 1 - Mathf.Exp(-(attack != null ? 22 : 11) * dt), sum = 0; int i = 0;
    foreach (var (name, m) in moves) { m.weight += ((name == on ? 1 : 0) - m.weight) * blend; sum += m.weight; }
    foreach (var (name, m) in moves) {
      m.play.SetTime(name == attack ? Mathf.Min(m.length, attackAt + Mathf.Max(0, attackT - attackWait) * attackSpeed) : name is "attack" or "attack_alt" or "skill" ? m.play.GetTime() : clock % m.length);
      mixer.SetInputWeight(i++, sum > 0 ? m.weight / sum : 0);
    }
    graph.Evaluate();
  }

  // Falls over and sinks into the floor. True once it's gone.
  public bool Die(float dt) {
    if (deadT < 0) { deadT = 0; Paint(tint * 0.6f); shadow.gameObject.SetActive(false); }
    deadT += dt; float k = Mathf.Clamp01(deadT / 0.45f); var t = go.transform;
    if (deadT < 0.5f) t.Rotate(-170 * dt * (1 - k * 0.4f), 0, 0, UnityEngine.Space.Self); else t.position += Vector3.down * (dt * height * 0.8f);
    return deadT > 2;
  }
  public void Remove() { if (graph.IsValid()) graph.Destroy(); Object.Destroy(go); if (shadow) Object.Destroy(shadow.gameObject); }
}

// Keeps a model on screen for every body in the simulation.
public class Actors {
  readonly Dictionary<int, Actor> shown = new(); readonly List<Actor> dying = new();
  public void Show(IEnumerable<Body> bodies, float dt, Camera eye) {
    var live = new HashSet<int>(); bool Near(Body b) { var v = eye.WorldToViewportPoint(Space3.At(b.pos)); return v.z > 0 && v.x > -0.15f && v.x < 1.15f && v.y > -0.5f && v.y < 1.15f; } // a margin for tall ones and wide swings
    foreach (var b in bodies) { live.Add(b.key); if (!shown.TryGetValue(b.key, out var a)) shown[b.key] = a = new Actor(b); a.Show(b, dt, Near(b)); }
    foreach (int key in shown.Keys.Where(k => !live.Contains(k)).ToList()) { dying.Add(shown[key]); shown.Remove(key); }
    dying.RemoveAll(a => { if (!a.Die(dt)) return false; a.Remove(); return true; });
  }
  public void Clear() { foreach (var a in shown.Values.Concat(dying)) a.Remove(); shown.Clear(); dying.Clear(); }
}
