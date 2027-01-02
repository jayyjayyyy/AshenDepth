using System;
using System.Collections.Generic;
using System.Linq;

// Floor layouts and where traps go. Ported from src/world/dungeon.js and hazards-plan.js: same seed, same floor.

public struct Tile { public int x, y; public Tile(int x, int y) { this.x = x; this.y = y; } }
public class Room { public int index, x, y, w, h, cx, cy; public string kind = "normal", puzzle; public bool seen, host; // host: a hidden chamber is sealed off behind one of its walls
  public bool Holds(int tx, int ty) => tx >= x && tx < x + w && ty >= y && ty < y + h; }
// A chamber behind a seal: the seal is the corridor's first three tiles, and side points from the host room into it.
public class Annex { public Room room; public List<Tile> seal; public Tile side; public HashSet<int> tiles; public bool open; public int from, line; }
public class Clue { public int dial, of = -1; public string kind; public Tile at; public bool chained; } // kind: is, same or next; of: the dial it refers to
public class Vault { public Annex way; public List<Tile> dials; public List<Clue> clues; public int[] code; }
public class SanctumPlan { public Annex outer, inner; public List<Tile> pillars, plates; public List<int> order; public int[] sequence; } // pillars and plates go by colour
public class Crack { public Room room; public List<Tile> plug; }

public class Floor {
  public const int Grid = 5, Cell = 13;
  public int number, size; public bool rest;
  public bool[] open, hidden; public int[] roomOf;
  public List<Room> rooms; public Room start, boss, mini, challenge, shrine;
  public List<Tile> gates = new(), challengeGates = new(); public Crack crack; public Vault vault; public SanctumPlan sanctum; public readonly List<Annex> annexes = new();
  public Tile bonfire, trader, stairs;

  public bool Open(int x, int y) => x >= 0 && y >= 0 && x < size && y < size && open[y * size + x];
  static readonly (int x, int y)[] Dirs = { (1, 0), (-1, 0), (0, 1), (0, -1) };

  public static bool IsRest(int floor) => floor % 5 == 0;
  public static Floor Make(int floor, double seed, bool vault = false, bool sanctum = false) => IsRest(floor) ? Rest(floor) : new Floor { number = floor }.Dig(new Rng(seed), vault, sanctum);
  // Which floors of a run hide a vault (every 5-10 floors, half the time) or a sanctum (every 10-20). Never a rest floor.
  public static List<int> VaultFloors(double run) { var r = new Rng(run * 13 + 5); var o = new List<int>(); for (int f = r.Int(5, 10); f <= 300; f += r.Int(5, 10)) if (r.Next() < 0.5) o.Add(IsRest(f) ? f + 1 : f); return o; }
  public static List<int> SanctumFloors(double run) { var r = new Rng(run * 31 + 17); var o = new List<int>(); for (int f = r.Int(6, 14); f <= 300; f += r.Int(10, 20)) o.Add(IsRest(f) ? f + 1 : f); return o; }
  // 0: in the open. 1: behind the cracked wall. 2 and up: in annexes[n - 2].
  public int Secret(int tile) { if (hidden[tile]) return 1; for (int k = 0; k < annexes.Count; k++) if (annexes[k].tiles.Contains(tile)) return k + 2; return 0; }

  Floor Blank(int n) { size = n; open = new bool[n * n]; hidden = new bool[n * n]; roomOf = Enumerable.Repeat(-1, n * n).ToArray(); return this; }
  void Carve(Room r) { for (int y = r.y; y < r.y + r.h; y++) for (int x = r.x; x < r.x + r.w; x++) { open[y * size + x] = true; roomOf[y * size + x] = r.index; } }

  Floor Dig(Rng rng, bool wantVault, bool wantSanctum) {
    Blank(Grid * Cell);
    int want = Math.Min(8 + number / 2, 14);
    // 1. Random walk over the cell grid.
    var cells = new List<Tile> { new(rng.Int(0, Grid - 1), rng.Int(0, Grid - 1)) }; var edges = new List<(int a, int b)>();
    var chosen = new Dictionary<int, int> { [cells[0].y * Grid + cells[0].x] = 0 };
    for (int guard = 0; cells.Count < want && guard < 5000; guard++) {
      var from = rng.Next() < 0.6 ? cells[^1] : rng.Pick(cells);
      foreach (var (dx, dy) in rng.Shuffle(Dirs.ToList())) {
        int nx = from.x + dx, ny = from.y + dy;
        if (nx < 0 || ny < 0 || nx >= Grid || ny >= Grid || chosen.ContainsKey(ny * Grid + nx)) continue;
        chosen[ny * Grid + nx] = cells.Count; edges.Add((chosen[from.y * Grid + from.x], cells.Count)); cells.Add(new(nx, ny)); break;
      }
    }
    var dist = Steps(cells.Count, edges);
    // 2. The boss gets a dead end, usually a far one.
    var leaves = Enumerable.Range(1, cells.Count - 1).Where(i => edges.Count(e => e.a == i || e.b == i) == 1).OrderByDescending(i => dist[i]).ToList();
    if (leaves.Count == 0) leaves.Add(cells.Count - 1);
    int bossAt = leaves[(int)(rng.Next() * Math.Min(leaves.Count, 3))];
    // 3. A few loops, never into the boss room.
    for (int i = 0; i < cells.Count; i++) for (int j = i + 1; j < cells.Count; j++) {
      if (i == bossAt || j == bossAt || Math.Abs(cells[i].x - cells[j].x) + Math.Abs(cells[i].y - cells[j].y) != 1) continue;
      if (edges.Contains((i, j)) || edges.Contains((j, i))) continue;
      if (rng.Next() < 0.18) edges.Add((i, j));
    }
    // 4. Rooms.
    rooms = cells.Select((c, i) => {
      int lo = i == bossAt ? 10 : 6, hi = i == bossAt ? 11 : 10, w = rng.Int(lo, hi), h = rng.Int(lo, hi), x = c.x * Cell + rng.Int(1, Cell - w - 1), y = c.y * Cell + rng.Int(1, Cell - h - 1);
      return new Room { index = i, x = x, y = y, w = w, h = h, cx = x + w / 2, cy = y + h / 2 };
    }).ToList();
    rooms.ForEach(Carve);
    // 5. L-shaped corridors, 3 wide.
    void Dig3(int x, int y) { for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++) if (x + ox > 0 && y + oy > 0 && x + ox < size - 1 && y + oy < size - 1) open[(y + oy) * size + x + ox] = true; }
    foreach (var (ai, bi) in edges) {
      var b = rooms[bi]; int x = rooms[ai].cx, y = rooms[ai].cy; bool across = cells[ai].y == cells[bi].y;
      for (int leg = 0; leg < 2; leg++)
        if (across == (leg == 0)) while (x != b.cx) { Dig3(x, y); x += Math.Sign(b.cx - x); }
        else while (y != b.cy) { Dig3(x, y); y += Math.Sign(b.cy - y); }
      Dig3(x, y);
    }
    // 6. What each room is for.
    start = rooms[0]; start.kind = "start"; boss = rooms[bossAt]; boss.kind = "boss";
    var others = Normal(); var far = others.Where(r => dist[r.index] >= 2).ToList();
    mini = rng.Pick(far.Count > 0 ? far : others); mini.kind = "miniboss";
    gates = Doors(boss);
    if (wantSanctum) sanctum = DigSanctum(rng, cells, chosen); else if (wantVault) vault = DigVault(rng, cells, chosen);
    if (sanctum != null) annexes.AddRange(new[] { sanctum.outer, sanctum.inner }); else if (vault != null) annexes.Add(vault.way);
    var spare = Normal();
    if (number >= 2 && spare.Count >= 2 && rng.Next() < 0.6) { challenge = rng.Pick(spare); challenge.kind = "challenge"; challengeGates = Doors(challenge); }
    spare = Normal();
    if (spare.Count > 0 && rng.Next() < 0.55) shrine = rng.Pick(spare);
    if (rng.Next() < 0.5) crack = DigCrack(rng, cells, chosen);
    return this;
  }
  public List<Room> Normal(bool hosts = false) => rooms.Where(r => r.kind == "normal" && (hosts || !r.host)).ToList();
  List<Tile> Doors(Room r) { var o = new List<Tile>(); for (int y = r.y - 1; y <= r.y + r.h; y++) for (int x = r.x - 1; x <= r.x + r.w; x++) if (!r.Holds(x, y) && Open(x, y)) o.Add(new(x, y)); return o; }
  static int[] Steps(int n, List<(int a, int b)> edges) {
    var d = Enumerable.Repeat(int.MaxValue, n).ToArray(); d[0] = 0; var q = new Queue<int>(); q.Enqueue(0);
    while (q.Count > 0) { int c = q.Dequeue(); foreach (var (a, b) in edges) { int o = a == c ? b : b == c ? a : -1; if (o >= 0 && d[o] == int.MaxValue) { d[o] = d[c] + 1; q.Enqueue(o); } } }
    return d;
  }

  // Plans a chamber in cell (nx, ny) and the straight corridor to it from host. Null if it doesn't fit; nothing is dug yet.
  Annex Plan(Rng rng, Room host, Func<int, bool> mayTouch, int nx, int ny, int dx, int dy, (int a, int b) wide, (int a, int b) high) {
    if (nx < 0 || ny < 0 || nx >= Grid || ny >= Grid) return null;
    bool across = dx != 0; int w = rng.Int(wide.a, wide.b), h = rng.Int(high.a, high.b), x, y;
    if (across) { x = nx * Cell + rng.Int(2, Cell - w - 2); y = Math.Max(ny * Cell + 1, Math.Min(ny * Cell + Cell - h - 1, host.cy - rng.Int(2, h - 3))); }
    else { y = ny * Cell + rng.Int(2, Cell - h - 2); x = Math.Max(nx * Cell + 1, Math.Min(nx * Cell + Cell - w - 1, host.cx - rng.Int(2, w - 3))); }
    int line = across ? host.cy : host.cx, near = across ? y : x, size2 = across ? h : w; if (line < near + 1 || line > near + size2 - 2) return null;
    int step = dx + dy, from = across ? (dx > 0 ? host.x + host.w : host.x - 1) : dy > 0 ? host.y + host.h : host.y - 1, to = across ? (dx > 0 ? x - 1 : x + w) : dy > 0 ? y - 1 : y + h;
    if ((to - from) * step < 0 || Math.Abs(to - from) > Cell * 2) return null;
    var all = new List<Tile>(); for (int t = from; ; t += step) { for (int o = -1; o <= 1; o++) all.Add(across ? new(t, line + o) : new(line + o, t)); if (t == to) break; }
    var seal = all.Take(3).ToList(); for (int ty = y; ty < y + h; ty++) for (int tx = x; tx < x + w; tx++) all.Add(new(tx, ty));
    var fresh = new HashSet<int>(all.Select(t => t.y * size + t.x));
    foreach (var t in all) {
      if (t.x < 2 || t.y < 2 || t.x >= size - 2 || t.y >= size - 2) return null;
      for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++) { int i = (t.y + oy) * size + t.x + ox; if (open[i] && !fresh.Contains(i) && !mayTouch(i)) return null; }
    }
    return new Annex { room = new Room { index = -1, x = x, y = y, w = w, h = h, cx = x + w / 2, cy = y + h / 2, kind = "secret" }, seal = seal, side = new(dx, dy), tiles = fresh, from = from, line = line };
  }
  void Dig(Annex a, bool on) { foreach (int i in a.tiles) { open[i] = on; roomOf[i] = on ? -2 : -1; } }
  static Tile Corner(Rng rng, Room r) { int c = rng.Int(0, 3); return new(c % 2 != 0 ? r.x + r.w - 2 : r.x + 1, c < 2 ? r.y + 1 : r.y + r.h - 2); }

  // A vault behind four dials. Tablets in four other rooms say how to set them; one is chained shut until the mini-boss dies.
  Vault DigVault(Rng rng, List<Tile> cells, Dictionary<int, int> chosen) {
    foreach (var host in rng.Shuffle(Normal())) foreach (var (dx, dy) in rng.Shuffle(Dirs.ToList())) {
      int nx = cells[host.index].x + dx, ny = cells[host.index].y + dy; if (nx < 0 || ny < 0 || nx >= Grid || ny >= Grid || chosen.ContainsKey(ny * Grid + nx)) continue;
      var way = Plan(rng, host, i => roomOf[i] == host.index, nx, ny, dx, dy, (6, 7), (6, 7)); if (way == null) continue;
      Dig(way, true); // as on the web: dug even if the tablets then don't fit
      var dials = new[] { (3, -2), (3, 2), (5, -2), (5, 2) }.Select(d => dx != 0 ? new Tile(way.from - dx * d.Item1, way.line + d.Item2) : new Tile(way.line + d.Item2, way.from - dy * d.Item1)).ToList();
      var others = rng.Shuffle(rooms.Where(r => r != host && r.kind != "boss" && r.kind != "miniboss").ToList()); if (others.Count < 3) continue;
      var order = rng.Shuffle(new List<int> { 0, 1, 2, 3 }); var code = new int[4]; var clues = new List<Clue>(); int symbols = Data.SecretSymbols.Length;
      for (int k = 0; k < 4; k++) {
        int dial = order[k]; if (k < 2) { code[dial] = rng.Int(0, symbols - 1); clues.Add(new Clue { dial = dial, kind = "is" }); continue; }
        int of = order[rng.Int(0, k - 1)]; bool same = rng.Next() < 0.5; code[dial] = same ? code[of] : (code[of] + 1) % symbols; clues.Add(new Clue { dial = dial, kind = same ? "same" : "next", of = of });
      }
      var where = rng.Shuffle(others.Take(3).Prepend(mini).ToList()); for (int k = 0; k < 4; k++) { clues[k].at = Corner(rng, where[k]); clues[k].chained = where[k] == mini; }
      host.host = true; return new Vault { way = way, dials = dials, clues = clues, code = code };
    }
    return null;
  }
  // Two chambers, one behind the other: four soul pillars open the first, four rune plates inside it open the second.
  SanctumPlan DigSanctum(Rng rng, List<Tile> cells, Dictionary<int, int> chosen) {
    var ways = Dirs.ToList(); // the web shuffles this one list for both loops, even while going through it, so this does too
    foreach (var host in rng.Shuffle(Normal())) { rng.Shuffle(ways); for (int way = 0; way < 4; way++) {
      var (dx, dy) = ways[way]; int ax = cells[host.index].x + dx, ay = cells[host.index].y + dy; if (chosen.ContainsKey(ay * Grid + ax)) continue;
      var a = Plan(rng, host, i => roomOf[i] == host.index, ax, ay, dx, dy, (8, 9), (8, 9)); if (a == null) continue;
      foreach (var (ex, ey) in rng.Shuffle(ways).ToList()) {
        int bx = ax + ex, by = ay + ey; if ((ex == -dx && ey == -dy) || bx < 0 || by < 0 || bx >= Grid || by >= Grid || chosen.ContainsKey(by * Grid + bx)) continue;
        Dig(a, true); var b = Plan(rng, a.room, a.tiles.Contains, bx, by, ex, ey, (9, 9), (9, 9)); if (b == null) { Dig(a, false); continue; }
        var others = rng.Shuffle(rooms.Where(r => r != host && r.kind != "boss" && r != rooms[0]).ToList()); if (others.Count < 4) { Dig(a, false); continue; }
        Dig(b, true); var pillars = others.Take(4).Select(r => Corner(rng, r)).ToList(); var order = rng.Shuffle(new List<int> { 0, 1, 2, 3 });
        var plates = new[] { (-2, -2), (2, -2), (-2, 2), (2, 2) }.Select(o => new Tile(a.room.cx + o.Item1, a.room.cy + o.Item2)).ToList(); var sequence = new int[5]; for (int k = 0; k < 5; k++) sequence[k] = rng.Int(0, 3);
        host.host = true; return new SanctumPlan { outer = a, inner = b, pillars = pillars, order = order, plates = plates, sequence = sequence };
      }
    } }
    return null;
  }

  // A small hidden room behind a cracked wall, in an unused cell.
  Crack DigCrack(Rng rng, List<Tile> cells, Dictionary<int, int> chosen) {
    var options = new List<(Room r, int nx, int ny, int dx, int dy)>();
    foreach (var r in Normal()) foreach (var (dx, dy) in Dirs) {
      int nx = cells[r.index].x + dx, ny = cells[r.index].y + dy;
      if (nx >= 0 && ny >= 0 && nx < Grid && ny < Grid && !chosen.ContainsKey(ny * Grid + nx)) options.Add((r, nx, ny, dx, dy));
    }
    foreach (var (r, nx, ny, dx, dy) in rng.Shuffle(options)) {
      const int w = 5; int X = nx * Cell, Y = ny * Cell;
      int x = dx != 0 ? X + (dx > 0 ? 2 : Cell - w - 2) : Math.Clamp(r.cx - 2, X + 1, X + Cell - w - 1), y = dy != 0 ? Y + (dy > 0 ? 2 : Cell - w - 2) : Math.Clamp(r.cy - 2, Y + 1, Y + Cell - w - 1);
      int line = dx != 0 ? r.cy : r.cx, near = dx != 0 ? y : x;
      if (line < near + 1 || line > near + w - 2) continue;
      int from = dx != 0 ? (dx > 0 ? r.x + r.w : x + w) : (dy > 0 ? r.y + r.h : y + w), to = dx != 0 ? (dx > 0 ? x - 1 : r.x - 1) : (dy > 0 ? y - 1 : r.y - 1), edge = dx + dy > 0 ? from : to;
      var path = new List<Tile>(); var area = new List<Tile>(); var plug = new List<Tile>();
      for (int t = from; t <= to; t++) for (int o = -1; o <= 1; o++) {
        var p = dx != 0 ? new Tile(t, line + o) : new Tile(line + o, t); path.Add(p);
        if (t == edge) { plug.Add(p); continue; }
        if (dx != 0) { area.Add(new(p.x, p.y - 1)); area.Add(new(p.x, p.y + 1)); } else { area.Add(new(p.x - 1, p.y)); area.Add(new(p.x + 1, p.y)); }
      }
      if (path.Count == 0) continue;
      area.AddRange(path);
      for (int ty = y - 1; ty <= y + w; ty++) for (int tx = x - 1; tx <= x + w; tx++) area.Add(new(tx, ty));
      if (area.Any(a => a.x <= 0 || a.y <= 0 || a.x >= size - 1 || a.y >= size - 1 || Open(a.x, a.y))) continue;
      var room = new Room { index = rooms.Count, x = x, y = y, w = w, h = w, cx = x + 2, cy = y + 2, kind = "crack" };
      foreach (var p in path) { open[p.y * size + p.x] = hidden[p.y * size + p.x] = true; roomOf[p.y * size + p.x] = -5; }
      Carve(room); for (int ty = y; ty < y + w; ty++) for (int tx = x; tx < x + w; tx++) hidden[ty * size + tx] = true;
      rooms.Add(room);
      return new Crack { room = room, plug = plug };
    }
    return null;
  }

  static Floor Rest(int floor) {
    var f = new Floor { number = floor, rest = true }.Blank(24);
    var r = new Room { x = 3, y = 4, w = 18, h = 14, cx = 12, cy = 11, kind = "rest" };
    f.rooms = new List<Room> { r }; f.Carve(r); f.start = new Room { cx = r.x + 3, cy = r.cy };
    f.bonfire = new(r.cx, r.cy); f.trader = new(r.cx + 1, r.y + 2); f.stairs = new(r.x + r.w - 3, r.cy);
    return f;
  }
}

public class Hazard { public string type; public List<Tile> tiles = new(); public List<double> phases = new(); public double period, offset, speed, phase, r; public bool alongX; public int side; }
public class Puzzle { public string type; public Room room; public Tile chest, pedestal; public List<Tile> spots = new(); public double burn; public int length, waves = 2, waveSize; }

// Traps and puzzle rooms. themed: "flooded" adds pools, "forge" adds fire vents.
public class HazardPlan {
  public List<Hazard> hazards = new(); public List<Puzzle> puzzles = new();
  readonly Floor map; readonly int floor; readonly Rng rng; readonly HashSet<int> used = new();
  bool Free(int x, int y) => map.Open(x, y) && !used.Contains(y * map.size + x) && Math.Abs(x - map.start.cx) + Math.Abs(y - map.start.cy) >= 6
    && !(x >= map.boss.x - 2 && x < map.boss.x + map.boss.w + 2 && y >= map.boss.y - 2 && y < map.boss.y + map.boss.h + 2);
  void Take(int x, int y) => used.Add(y * map.size + x);
  double SpikePeriod => Math.Max(2.4, 3.2 - floor * 0.03);

  public HazardPlan(Floor map, double seed, string theme) {
    this.map = map; floor = map.number; rng = new Rng(seed);
    if (map.rest) return;
    if (map.shrine != null) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) Take(map.shrine.cx + x, map.shrine.cy + y);
    var normal = rng.Shuffle(map.Normal());
    int want = floor >= 12 ? 2 : floor >= 6 && rng.Next() < 0.5 ? 2 : 1;
    var kinds = floor >= 3 ? new[] { "runes", "braziers", "cursed" } : new[] { "runes", "braziers" };
    foreach (var room in normal) {
      if (puzzles.Count >= want) break;
      var p = Place(rng.Pick(kinds), room) ?? (floor >= 3 ? Place("cursed", room) : null);
      if (p != null) { room.puzzle = p.type; puzzles.Add(p); }
    }
    double chance = Math.Min(0.5, 0.2 + floor * 0.02);
    var types = new List<string> { "spikes" }; if (floor >= 4) types.Add("vents"); if (floor >= 7) types.Add("saw");
    foreach (var room in normal) {
      if (room.puzzle != null || rng.Next() > chance) continue;
      int n = floor >= 14 && rng.Next() < 0.25 ? 2 : 1;
      foreach (var t in rng.Shuffle(types.ToList()).Take(n)) if (InRoom(t, room) is { } h) hazards.Add(h);
    }
    Corridors();
    if (theme is "flooded" or "forge") foreach (var room in normal) for (int i = 0; i < 3 && room.puzzle == null; i++) {
      int x = rng.Int(room.x + 1, room.x + room.w - 2), y = rng.Int(room.y + 1, room.y + room.h - 2);
      if (!Free(x, y)) continue;
      Take(x, y);
      hazards.Add(theme == "forge" ? new Hazard { type = "vents", tiles = { new(x, y) }, phases = { rng.Next() * 4 }, period = 4.5 } : new Hazard { type = "pool", tiles = { new(x, y) }, r = 1.5 + rng.Next() * 0.9 });
    }
  }

  void Corridors() {
    var spots = new List<(int x, int y, bool alongX)>();
    bool Hall(int x, int y) => map.Open(x, y) && map.roomOf[y * map.size + x] == -1;
    for (int y = 2; y < map.size - 2; y++) for (int x = 2; x < map.size - 2; x++) {
      if (map.roomOf[y * map.size + x] != -1 || !Free(x, y)) continue;
      if (map.Open(x - 1, y) && map.Open(x + 1, y) && !map.Open(x - 2, y) && !map.Open(x + 2, y) && Hall(x, y - 1) && Hall(x, y + 1)) spots.Add((x, y, true));
      else if (map.Open(x, y - 1) && map.Open(x, y + 1) && !map.Open(x, y - 2) && !map.Open(x, y + 2) && Hall(x - 1, y) && Hall(x + 1, y)) spots.Add((x, y, false));
    }
    rng.Shuffle(spots);
    var traps = new List<Tile>();
    int arrows = floor >= 2 ? Math.Min(4, 1 + floor / 5) : 0, strips = Math.Min(3, 1 + floor / 7);
    foreach (var (x, y, alongX) in spots) {
      if (arrows == 0 && strips == 0) break;
      var across = Enumerable.Range(-1, 3).Select(o => alongX ? new Tile(x + o, y) : new Tile(x, y + o)).ToList();
      if (traps.Any(t => Math.Abs(t.x - x) + Math.Abs(t.y - y) < 6) || !across.All(t => Free(t.x, t.y))) continue;
      if (arrows > 0 && (rng.Next() < 0.5 || strips == 0)) { Take(x, y); hazards.Add(new Hazard { type = "arrows", tiles = { new(x, y) }, alongX = alongX, side = rng.Next() < 0.5 ? -1 : 1 }); arrows--; }
      else if (strips > 0) { across.ForEach(t => Take(t.x, t.y)); hazards.Add(new Hazard { type = "spikes", tiles = across, phases = { 0, 0, 0 }, period = SpikePeriod, offset = rng.Next() * 3 }); strips--; }
      else continue;
      traps.Add(new(x, y));
    }
  }

  Hazard InRoom(string type, Room r) {
    if (type == "spikes") {
      int rows = floor >= 14 && r.h >= 8 && rng.Next() < 0.3 ? 2 : 1; bool across = rng.Next() < 0.5; int span = across ? r.h : r.w;
      var lines = new List<int>(); for (int k = 0; k < rows; k++) { int l = rng.Int(1, span - 2); if (!lines.Contains(l)) lines.Add(l); }
      var h = new Hazard { type = type, period = SpikePeriod, offset = rng.Next() * 3 };
      foreach (int line in lines) for (int i = 0; i < (across ? r.w : r.h); i++) {
        int x = across ? r.x + i : r.x + line, y = across ? r.y + line : r.y + i;
        if (Free(x, y)) { Take(x, y); h.tiles.Add(new(x, y)); h.phases.Add(i * 0.22); }
      }
      return h.tiles.Count >= 3 ? h : null;
    }
    if (type == "vents") {
      var h = new Hazard { type = type, period = Math.Max(3, 4.2 - floor * 0.04) }; int n = Math.Min(4, 2 + floor / 8);
      for (int tries = 0; tries < 40 && h.tiles.Count < n; tries++) {
        int x = rng.Int(r.x + 1, r.x + r.w - 2), y = rng.Int(r.y + 1, r.y + r.h - 2);
        if (!Free(x, y) || h.tiles.Any(v => Math.Abs(v.x - x) + Math.Abs(v.y - y) < 2)) continue;
        Take(x, y); h.tiles.Add(new(x, y)); h.phases.Add(rng.Next() * 4);
      }
      return h.tiles.Count > 0 ? h : null;
    }
    bool wide = r.w >= r.h; // a saw runs the long way across the room
    for (int tries = 0; tries < 8; tries++) {
      int line = wide ? rng.Int(r.y + 1, r.y + r.h - 2) : rng.Int(r.x + 1, r.x + r.w - 2);
      var run = Enumerable.Range(0, wide ? r.w : r.h).Select(i => wide ? new Tile(r.x + i, line) : new Tile(line, r.y + i)).ToList();
      if (!run.All(t => Free(t.x, t.y))) continue;
      run.ForEach(t => Take(t.x, t.y));
      return new Hazard { type = "saw", tiles = run, speed = Math.Min(6.5, 3.4 + floor * 0.1), phase = rng.Next() };
    }
    return null;
  }

  Puzzle Place(string type, Room r) {
    var p = new Puzzle { type = type, room = r, chest = new(r.cx, r.cy) }; var all = new List<Tile>();
    if (type == "runes") {
      p.chest = new(r.cx, r.y + 1); p.pedestal = new(r.cx, r.cy); p.length = Math.Min(6, 3 + floor / 5); all.Add(p.pedestal);
      for (int i = 0; i < 4; i++) p.spots.Add(new((int)Rules.Round(r.x + 1 + i * (r.w - 3) / 3.0), Math.Min(r.y + r.h - 2, r.cy + 2)));
    } else if (type == "braziers") {
      p.burn = Math.Max(7, 16 - floor * 0.35);
      p.spots.AddRange(new Tile[] { new(r.x + 1, r.y + 1), new(r.x + r.w - 2, r.y + 1), new(r.x + 1, r.y + r.h - 2), new(r.x + r.w - 2, r.y + r.h - 2) });
    } else p.waveSize = Math.Min(7, 3 + floor / 4);
    all.Add(p.chest); all.AddRange(p.spots);
    if (all.Distinct().Count() != all.Count || !all.All(t => Free(t.x, t.y))) return null;
    all.ForEach(t => Take(t.x, t.y));
    return p;
  }
}
