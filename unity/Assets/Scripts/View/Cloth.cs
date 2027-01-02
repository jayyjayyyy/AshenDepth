using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Capes, robes and loincloths. The models carry a small grid of extra bones, cloth_<panel>_<column>_<row>, already weighted to the
// cloth (src/game/cloth.js worked out which part that is). Row 0 is pinned to the body; the rest swing as points with momentum.
// shortcut: one stiffness and leg thickness for everyone, the web version has them per character. Add a table if a cape clips.
public class Cloth {
  class Point { public Transform bone, anchor; public Vector3 local, x, old, goal; public Quaternion turn; public Point up, down, next; public float drop, side, depth; public float[] gap; }
  const float Step = 1 / 60f; readonly Transform root; readonly List<Point> points = new(); readonly List<(Transform a, Transform b, float r)> body = new(); bool live; float acc; Vector3 last;

  public Cloth(Transform root) {
    this.root = root; var all = root.GetComponentsInChildren<Transform>(); var grid = new Dictionary<(string, int, int), Point>();
    foreach (var t in all) if (t.name.Split('_') is { Length: 4 } n && n[0] == "cloth" && int.TryParse(n[2], out int c) && int.TryParse(n[3], out int r)) points.Add(grid[(n[1], c, r)] = new Point { bone = t, anchor = t.parent, local = t.localPosition, turn = t.localRotation, depth = r / (n[1] == "m" ? 3f : 2f) });
    Point At(string tag, int c, int r) => grid.TryGetValue((tag, c, r), out var p) ? p : null;
    foreach (var ((tag, c, r), p) in grid) { p.up = At(tag, c, r - 1); p.down = At(tag, c, r + 1); p.next = At(tag, tag == "m" ? (c + 1) % 12 : c + 1, r); }
    Transform Bone(string name) => all.FirstOrDefault(t => t.name == name); void Solid(string a, string b, float r) { if (Bone(a) is { } x && Bone(b) is { } y) body.Add((x, y, r)); }
    foreach (var s in new[] { "Left", "Right" }) { Solid(s + "UpLeg", s + "Leg", 0.065f); Solid(s + "Leg", s + "Foot", 0.065f); } Solid("Hips", "neck", 0.07f);
  }
  public bool Any => points.Count > 0;

  public void Swing(float dt, bool seen) {
    if (!seen) { live = false; return; }
    float size = root.localScale.y; foreach (var p in points) p.goal = p.anchor.TransformPoint(p.local);
    if (!live || (root.position - last).sqrMagnitude > 4) { // just appeared, or blinked across the room
      live = true; acc = 0;
      foreach (var p in points) { p.x = p.old = p.goal; if (p.up != null) p.drop = (p.goal - p.up.goal).magnitude / size; if (p.next != null) p.side = (p.goal - p.next.goal).magnitude / size; p.gap = body.Select(s => Mathf.Min(s.r, Away(p.goal, s, out _).magnitude / size * 0.92f)).ToArray(); }
    }
    last = root.position; for (acc = Mathf.Min(acc + dt, 0.05f); acc >= Step; acc -= Step) Tick(size);
    foreach (var p in points) { Point a = p.up ?? p, b = p.down ?? p; p.bone.SetPositionAndRotation(p.x, Quaternion.FromToRotation(b.goal - a.goal, b.x - a.x) * p.anchor.rotation * p.turn); }
  }
  static Vector3 Away(Vector3 p, (Transform a, Transform b, float r) s, out Vector3 on) { Vector3 a = s.a.position, d = s.b.position - a; on = a + d * Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(1e-6f, d.sqrMagnitude)); return p - on; }
  void Tick(float size) {
    float keep = Mathf.Exp(-Step * 2.9f), slow = Mathf.Max(0.6f, size / 2.4f);
    foreach (var p in points) {
      if (p.up == null) { p.x = p.goal; continue; }
      var move = (p.x - p.old) * keep; p.old = p.x; float gust = Mathf.Sin(Time.time * 1.7f + p.goal.x + p.depth) * 0.9f * p.depth;
      p.x += move + (p.goal - p.x) * (Mathf.Lerp(84, 19, p.depth) * Step * Step / slow) + new Vector3(gust, 0, gust * 0.7f) * (Step * Step);
      p.x = p.goal + Vector3.ClampMagnitude(p.x - p.goal, 0.4f * size * p.depth); // never so far that it folds over itself
    }
    for (int pass = 0; pass < 3; pass++) foreach (var p in points) {
      if (p.up == null) continue;
      Link(p.up, p, p.drop * size); if (p.next != null) Link(p, p.next, p.side * size);
      for (int i = 0; i < body.Count; i++) { var d = Away(p.x, body[i], out var on); float r = p.gap[i] * size; if (d.sqrMagnitude < r * r && d.sqrMagnitude > 1e-8f) p.x = on + d.normalized * r; }
      if (p.x.y < root.position.y + 0.03f) p.x.y = root.position.y + 0.03f;
    }
  }
  // Cloth folds but doesn't stretch.
  static void Link(Point a, Point b, float length) { var d = b.x - a.x; float l = d.magnitude, over = l - length * 1.02f; if (over <= 0) return; d *= over / l; if (a.up == null) { b.x -= d; return; } a.x += d * 0.4f; b.x -= d * 0.6f; }
}
