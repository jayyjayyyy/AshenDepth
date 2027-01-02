using System;
using System.Collections.Generic;
using System.Linq;

// A point on the floor. z grows toward the camera, as in the web version; the view flips it for Unity.
public struct V {
  public double x, z;
  public V(double x, double z) { this.x = x; this.z = z; }
  public static V operator +(V a, V b) => new(a.x + b.x, a.z + b.z);
  public static V operator -(V a, V b) => new(a.x - b.x, a.z - b.z);
  public static V operator *(V a, double k) => new(a.x * k, a.z * k);
  public double Length => Math.Sqrt(x * x + z * z);
  public V Unit { get { double l = Length; return l < 1e-9 ? new V(0, 1) : this * (1 / l); } }
  public double To(V o) => (o - this).Length;
  public double Dot(V o) => x * o.x + z * o.z;
  public V Turn(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new(x * c - z * s, x * s + z * c); }
  public static V At(double angle) => new(Math.Cos(angle), Math.Sin(angle));
}

// Walls, doors and the way to the player. Ported from the top half of src/game/world.js.
public class Level {
  public const double Size = 2; // metres per tile
  public readonly Floor map; public readonly bool[] seen; public bool crackOpen;
  readonly HashSet<int> shut = new(); readonly int[] flow; int flowFrom = -1;
  static readonly (int x, int y)[] Four = { (1, 0), (-1, 0), (0, 1), (0, -1) }, Eight = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) };

  public Level(Floor map) { this.map = map; seen = new bool[map.open.Length]; flow = new int[map.open.Length]; crackOpen = map.crack == null; if (!crackOpen) Shut(map.crack.plug, true); foreach (var a in map.annexes) Shut(a.seal, true); }
  // Has this part of the floor been opened up? See Floor.Secret.
  public bool Shown(int secret) => secret == 0 || (secret == 1 ? crackOpen : map.annexes[secret - 2].open);
  public static V Center(int x, int y) => new(x * Size + 1, y * Size + 1);
  public static V Center(Tile t) => Center(t.x, t.y);
  public static V Center(Room r) => Center(r.cx, r.cy);
  public static Tile TileAt(V p) => new((int)Math.Floor(p.x / Size), (int)Math.Floor(p.z / Size));
  public void Shut(IEnumerable<Tile> doors, bool on) { foreach (var t in doors) if (on) shut.Add(t.y * map.size + t.x); else shut.Remove(t.y * map.size + t.x); flowFrom = -1; }
  bool Wall(int x, int y) => !map.Open(x, y) || shut.Contains(y * map.size + x);
  public bool IsWall(double x, double z) => Wall((int)Math.Floor(x / Size), (int)Math.Floor(z / Size));
  public bool IsWall(V p) => IsWall(p.x, p.z);
  public int RoomAt(V p) { var t = TileAt(p); return map.Open(t.x, t.y) ? map.roomOf[t.y * map.size + t.x] : -1; }
  public bool Fits(V p, double r) => !IsWall(p.x - r, p.z - r) && !IsWall(p.x + r, p.z - r) && !IsWall(p.x - r, p.z + r) && !IsWall(p.x + r, p.z + r);

  // Moves a body, sliding along walls. True if it bumped one. A body caught in a wall may leave as long as its middle stays on the floor.
  public bool Move(ref V p, V by, double r) {
    if (!Fits(p, r)) { if (IsWall(p + by)) return true; p += by; return false; }
    bool hit = false; int steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(by.x), Math.Abs(by.z)) / 0.4)); var s = by * (1.0 / steps);
    for (; steps > 0; steps--) {
      var q = new V(p.x + s.x, p.z); if (Fits(q, r)) p = q; else hit = true;
      q = new V(p.x, p.z + s.z); if (Fits(q, r)) p = q; else hit = true;
    }
    return hit;
  }
  public bool Sees(V a, V b) { int n = (int)Math.Ceiling(a.To(b) / 0.6); for (int i = 1; i < n; i++) if (IsWall(a + (b - a) * ((double)i / n))) return false; return true; }
  // Only the last bit, within reach of b, may be tight.
  public bool CanWalk(V a, V b, double r) {
    double d = a.To(b); int n = (int)Math.Ceiling(d / 0.4);
    for (int i = 1; i < n; i++) { var p = a + (b - a) * ((double)i / n); if (d - d * i / n > r + 0.5 ? !Fits(p, r) : IsWall(p)) return false; }
    return true;
  }

  // Steps to the player from every tile. Tiles beside a wall cost more, so wide bodies keep to the middle.
  public void UpdateFlow(V player) {
    var t = TileAt(player); int start = t.y * map.size + t.x;
    if (start == flowFrom) return;
    flowFrom = start; Array.Fill(flow, -1);
    if (Wall(t.x, t.y)) return;
    flow[start] = 0; var rings = new List<List<int>> { new() { start } };
    for (int d = 0; d < rings.Count && d <= 120; d++) for (int k = 0; k < (rings[d]?.Count ?? 0); k++) {
      int i = rings[d][k]; if (flow[i] != d) continue;
      foreach (var (ox, oy) in Four) {
        int x = i % map.size + ox, y = i / map.size + oy, n = y * map.size + x;
        if (Wall(x, y)) continue;
        int nd = d + (Eight.Any(o => Wall(x + o.x, y + o.y)) ? 3 : 1);
        if (flow[n] >= 0 && flow[n] <= nd) continue;
        flow[n] = nd; while (rings.Count <= nd) rings.Add(null); (rings[nd] ??= new()).Add(n);
      }
    }
  }
  Tile? Next(Tile t) {
    int best = flow[t.y * map.size + t.x]; if (best < 0) best = 9999; Tile? to = null;
    foreach (var (ox, oy) in Eight) {
      int x = t.x + ox, y = t.y + oy;
      if (Wall(x, y) || (ox != 0 && oy != 0 && (Wall(x, t.y) || Wall(t.x, y)))) continue;
      int d = flow[y * map.size + x]; if (d >= 0 && d < best) { best = d; to = new Tile(x, y); }
    }
    return to;
  }
  // Which way a body should walk to reach the player, cutting corners where it can. Null if there's no way.
  public V? FlowDir(V p, double r) {
    V? aim = null; var next = Next(TileAt(p));
    for (int i = 0; next != null && i < 6; i++, next = Next(next.Value)) { var c = Center(next.Value); if (!CanWalk(p, c, r)) { aim ??= c; break; } aim = c; }
    return aim == null ? (V?)null : (aim.Value - p).Unit;
  }

  public void Reveal(V p) {
    var t = TileAt(p); bool Secret(int i) => !Shown(map.Secret(i));
    for (int y = t.y - 6; y <= t.y + 6; y++) for (int x = t.x - 6; x <= t.x + 6; x++) {
      if (x < 0 || y < 0 || x >= map.size || y >= map.size || (x - t.x) * (x - t.x) + (y - t.y) * (y - t.y) > 36) continue;
      if (!Secret(y * map.size + x)) seen[y * map.size + x] = true;
    }
    int room = RoomAt(p);
    if (room < 0 || map.rooms[room].seen) return;
    var r = map.rooms[room]; r.seen = true;
    for (int y = r.y - 1; y <= r.y + r.h; y++) for (int x = r.x - 1; x <= r.x + r.w; x++) if (!Secret(y * map.size + x)) seen[y * map.size + x] = true;
  }
}
