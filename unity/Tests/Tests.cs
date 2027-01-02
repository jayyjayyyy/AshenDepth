using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// The Unity version must give what the web version gives for the same seeds (golden.txt, from tools/unity-golden.mjs).
static class Tests {
  static string N(double v) { v = Math.Round(v, 6); return (v == 0 ? 0 : v).ToString("0.######", CultureInfo.InvariantCulture); }
  static string Hash(string s) { unchecked { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; return h.ToString(); } }
  static string Show(Item it) => string.Join(",", it.stats.Select(s => $"{s.Key}={N(s.Value)}"));
  static string Show(Stats s) => string.Join(" ", new[] { "hp", "mp", "atk", "def", "crit", "speed", "lifesteal", "cdr" }.Select(k => N(s[k])));

  static IEnumerable<string> Golden() {
    string T(Tile p) => $"{p.x},{p.y}";
    foreach (int floor in new[] { 1, 2, 3, 4, 7, 8, 13, 16, 22 }) for (int seed = 1; seed <= 40; seed++) {
      var m = Floor.Make(floor, seed * 7919 + floor); var plan = new HazardPlan(m, seed * 31 + floor, new[] { null, "flooded", "forge" }[seed % 3]);
      string hz = string.Join("|", plan.hazards.Select(h => $"{h.type}:" + (h.type switch {
        "saw" => $"{T(h.tiles[0])}>{T(h.tiles[^1])}:{N(h.speed)}:{N(h.phase)}", "arrows" => $"{T(h.tiles[0])}:{h.side}", "pool" => $"{T(h.tiles[0])}:{N(h.r)}",
        _ => $"{string.Join(" ", h.tiles.Select((t, i) => $"{T(t)}@{N(h.phases[i])}"))}:{N(h.period)}" })));
      yield return $"floor {floor} {seed} {Hash(string.Concat(m.open.Select(o => o ? 1 : 0)))} {Hash(string.Join("|", m.rooms.Select(r => $"{r.kind}:{r.x},{r.y},{r.w},{r.h}")))} {Hash(string.Join(" ", m.gates.Select(T)))} {m.shrine?.index ?? -1} {(m.crack != null ? 1 : 0)} {Hash(hz)} {Hash(string.Join("|", plan.puzzles.Select(p => $"{p.type}:{p.room.index}:{T(p.chest)}")))}";
    }
    foreach (int floor in new[] { 6, 8, 13, 17, 22 }) for (int seed = 1; seed <= 40; seed++) foreach (var what in new[] { "secret", "sanctum" }) {
      var m = Floor.Make(floor, seed * 7919 + floor, what == "secret", what == "sanctum"); string Ts(IEnumerable<Tile> l) => string.Join(" ", l.Select(T)); string Way(Annex a) => $"{a.room.x},{a.room.y},{a.room.w},{a.room.h};{Ts(a.seal)};{T(a.side)}"; var v = m.vault; var s = m.sanctum;
      string plan = v != null ? string.Join("|", Way(v.way), Ts(v.dials), string.Join(",", v.code), string.Join(" ", v.clues.Select(c => $"{c.dial}{c.kind}{c.of}@{T(c.at)}{(c.chained ? 1 : 0)}")))
        : s != null ? string.Join("|", Way(s.outer), Way(s.inner), Ts(s.pillars), string.Join(",", s.order), Ts(s.plates), string.Join(",", s.sequence)) : "none";
      yield return $"{what} {floor} {seed} {Hash(string.Concat(m.open.Select(o => o ? 1 : 0)))} {m.shrine?.index ?? -1} {(m.crack != null ? 1 : 0)} {(plan != "none" ? 1 : 0)} {Hash(plan)}";
    }
    for (int seed = 1; seed <= 40; seed++) yield return $"hidden {seed} {string.Join(",", Floor.VaultFloors(seed * 99991).Take(6))} {string.Join(",", Floor.SanctumFloors(seed * 99991).Take(6))}";
    for (int seed = 1; seed <= 60; seed++) yield return $"run {seed} {Rules.RollCurse(seed, 7, false)} {Rules.RollTheme(seed, 7, false) ?? "null"} {Rules.DailySeed($"2027-01-{seed}")}";
    foreach (var c in Data.ClassOrder) {
      foreach (var slot in Rules.Slots) foreach (var rarity in new[] { "common", "rare", "epic", "legendary" }) for (int seed = 1; seed <= 5; seed++) {
        var it = Rules.MakeItem(new Rng(seed * 97), slot, rarity, 3 + seed * 4, c);
        string a = $"{it.name};{N(it.value)};{it.summon};{it.set};{Show(it)};{N(Rules.UpgradeCost(it))}"; Rules.Upgrade(it); Rules.Upgrade(it);
        yield return $"item {c} {slot} {rarity} {seed} {a};{Show(it)};{N(it.value)}";
      }
      var h = Rules.NewHero(c); yield return $"hero {c} 1 {Show(Rules.Compute(h))}";
      h.level = 30; h.skillPoints = 99; h.relics = Data.Relics.Keys.ToList(); h.pacts = new() { "blood", "iron" }; h.rules = new() { "glass", "overflow" }; h.boons = new() { ["warden"] = 2, ["drake"] = 1 };
      h.triumph = new Timed { id = "fallen", until = 9 }; h.floor = 8; h.kindle = new Timed { id = "blaze", until = 10 };
      foreach (var n in h.Class.tree) for (int i = 0; i < n.maxRank; i++) Rules.Learn(h, n.id);
      foreach (var slot in Rules.Slots) h.worn[slot] = Rules.MakeItem(new Rng(5), slot, "epic", 12, c);
      var s = Rules.Compute(h); var (dmg, cd) = Rules.Power(h, h.slots[0]);
      yield return $"hero {c} 30 {Show(s)} {string.Join(",", s.talents.Select(t => $"{t.Key}={N(t.Value)}").OrderBy(t => t, StringComparer.Ordinal))} {N(dmg)} {N(cd)}";
    }
    foreach (int f in new[] { 1, 9, 25 }) {
      foreach (var s in new[] { "mob", "chest", "mini", "boss" }) yield return $"odds {f} {s} {string.Join(" ", Rules.Odds(f, s).Select(N))}";
      yield return $"misc {f} {N(Rules.MobDropChance(f))} {N(Rules.XpToNext(f))}";
    }
  }

  static readonly HashSet<string> heard = new();
  // Plays by itself, as every hero, and checks that nothing breaks.
  static string Play(string cls, string mode, int floors, int seed) {
    var luck = new Rng(seed); var g = new Game(luck); var h = Rules.NewHero(cls); h.mode = mode; var seen = new HashSet<string>(); int wins = 0;
    g.show = c => { seen.Add(c.kind); if (c.kind == "sound") heard.Add(c.text); if (c.kind == "relics") g.TakeRelic(c.list[0]); };
    g.Start(h);
    for (int f = 1; f <= floors; f++) {
      if (g.floor != f) throw new Exception($"on floor {g.floor}, expected {f}");
      if (g.map.rest) { if (f % 10 == 0) g.RestHere(); h.embers += 500; Rules.Kindle(h, "blaze"); }
      if (g.shrine != null) { g.p.pos = g.shrine.pos; g.AcceptDeal(); }
      for (int i = 0; i < 3600; i++) {
        h.hp = Math.Max(h.hp, g.stats.hp * 0.5); h.mp = Math.Max(h.mp, 60);
        if (i == 400 && g.trial != null) { g.p.pos = g.trial.pos; g.Nearby()?.act?.Invoke(); }
        if (i == 1200) foreach (var z in g.puzzles) { g.p.pos = z.chest.pos; g.Nearby()?.act?.Invoke(); }
        if (i == 1800 && g.map.boss != null && !g.bossLocked) g.p.pos = Level.Center(g.map.boss) + new V(3, 3);
        g.attacking = true; g.moveX = Math.Sin(i / 50.0); g.moveZ = Math.Cos(i / 50.0);
        if (i % 20 == 0) foreach (var a in h.slots.Append(Rules.Legendary(h)).Where(a => a != null)) g.Use(a);
        if (i % 90 == 0) { g.PlayCard(); g.Drink(true); }
        g.Update(1 / 30.0);
        if (g.p.dead) { h.hp = g.stats.hp; g.p.dead = false; }
        if (new[] { h.hp, h.mp, h.gold, h.embers, g.p.pos.x, g.p.pos.z, g.stats.atk }.Any(v => double.IsNaN(v) || double.IsInfinity(v))) throw new Exception($"not a number on floor {f}");
        if (g.level.IsWall(g.p.pos)) throw new Exception($"inside a wall on floor {f}");
        if (g.foes.Any(e => double.IsNaN(e.pos.x) || e.hp <= 0 && e.down <= 0)) throw new Exception($"broken enemy on floor {f}");
        if (g.allies.Count(a => a.def.id == "skeleton" && a.Alive) > 4) throw new Exception("more than 4 skeletons");
      }
      if (g.boss != null) { g.Hit(g.boss, 1e9, new AbilityEffect(), g.p.pos); g.Update(0.1); }
      if (g.bossDead) wins++;
      for (int i = 0; i < 120; i++) { h.hp = g.stats.hp; g.p.dead = false; g.Update(1 / 30.0); }
      foreach (var n in h.Class.tree) Rules.Learn(h, n.id);
      foreach (var it in h.bag.ToList()) { if (Rules.CanEquip(cls, it)) Rules.Equip(h, it); h.embers += 200; Rules.TryForge(h, it, Rules.CanAscend(it), luck); }
      if (h.bag.Count > 20) h.bag.Clear();
      foreach (var b in h.souls.Keys.ToList()) { Rules.Absorb(h, b); Rules.ForgeSoul(h, b, luck); }
      g.attacking = false; g.p.pos = g.stairs.pos; if (f < floors) { var go = g.Nearby(); if (go == null) throw new Exception($"no way down from floor {f}"); go.Value.act(); }
    }
    return $"{cls} {mode ?? "normal"}: floor {floors}, level {h.level}, {h.kills} kills, {wins} bosses, {h.relics.Count} relics, saw {seen.Count} kinds of effect";
  }

  // Mistakes the game once made.
  static void Fixed() {
    void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    Game On(int floor, string cls = "knight") { var g = new Game(new Rng(3)); var h = Rules.NewHero(cls); h.floor = floor; g.Start(h); g.foes.RemoveAll(e => e != g.boss); return g; }
    void Run(Game g, double t, Action each = null) { for (; t > 0; t -= 1 / 30.0) { g.Update(1 / 30.0); each?.Invoke(); } }

    var g = On(1); var b = g.boss; g.p.pos = Level.Center(g.map.boss); b.asleep = false; b.aggro = true; b.pos = g.p.pos + new V(1.5, 0); b.hp = b.maxHp = 1e9; b.poison = 9; b.poisonDps = 1; b.state = "spin"; b.t = 1.8; b.tick = 0.3; g.hero.hp = g.stats.hp;
    Run(g, 1); Check(g.hero.hp < g.stats.hp, "a poisoned boss spins without hurting anyone");

    g = On(1); g.p.pos = Level.Center(g.map.start); g.streak = 12; Run(g, 0.1); Check(g.streak == 0, "the streak stays on screen after it ended");

    var seen = new List<string>(); g.show = c => seen.Add(c.kind); g.hero.hp = 1; g.p.invuln = 0; g.Hurt(1e9); Check(seen.Contains("died") && !seen.Contains("dead"), "a death isn't kept until the fall is over");

    // Memory thrown away in every frame makes a phone stutter when it cleans up.
    g = new Game(new Rng(2)); var h = Rules.NewHero("mage"); h.floor = 13; g.Start(h); void Live() { h.hp = g.stats.hp; g.Update(1 / 60.0); } for (int i = 0; i < 300; i++) Live();
    long had = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 1000; i++) Live(); had = (GC.GetAllocatedBytesForCurrentThread() - had) / 1000; Check(had < 20000, $"{had} bytes thrown away every frame"); Console.WriteLine($"memory: {had} bytes a frame with {g.foes.Count} enemies");
  }

  // Walks through a vault, a sanctum, a note, dropped embers and the merchant, doing what a player would.
  static string Secrets(string what) {
    for (int seed = 1; seed < 400; seed++) {
      var g = new Game(new Rng(seed)); var h = Rules.NewHero("knight"); var got = new List<string>(); g.show = c => { if (c.kind == "sound") heard.Add(c.text); got.Add(c.text); };
      h.level = 12; h.floor = what == "demon" ? 5 : what == "mordecai" ? 10 : 6 + seed % 12; if (Floor.IsRest(h.floor) != what is "demon" or "mordecai") continue; h.lost = new Lost { floor = h.floor, amount = 70 }; g.Start(h);
      void Run(double t) { for (; t > 0; t -= 1 / 30.0) { h.hp = g.stats.hp; g.p.invuln = 1; g.Update(1 / 30.0); if (g.level.IsWall(g.p.pos)) throw new Exception("inside a wall"); } }
      void Do(V at, string label) { g.p.pos = at; var n = g.Nearby(); if (n == null || !n.Value.label.StartsWith(label)) throw new Exception($"{what}: expected '{label}', got '{n?.label}'"); n.Value.act(); }
      void Slay(Func<Enemy, bool> who) { foreach (var e in g.foes.Where(who).ToList()) for (int i = 0; i < 9 && !e.dead; i++) { e.asleep = false; e.down = 0; g.Hit(e, 1e9, new AbilityEffect(), g.p.pos); } }
      switch (what) {
        case "vault": {
          if (g.map.vault is not { } v) continue; var room = Level.Center(v.way.room); if (!g.level.IsWall(Level.Center(v.way.seal[1]))) throw new Exception("the seal is open"); double had = h.embers; Run(0.1);
          int mini = v.clues.FindIndex(c => c.chained); Do(Level.Center(v.clues[mini].at), "Read the tablet"); if (!got.Last().StartsWith("Chains")) throw new Exception("the chained tablet opened early"); Slay(e => e.kind == "mini");
          foreach (var c in v.clues) { Do(Level.Center(c.at), "Read the tablet"); if (!got.Last().StartsWith("An old")) throw new Exception("tablet says nothing"); }
          for (int i = 0; i < 4; i++) for (int k = 0; k < 6 && !v.way.open; k++) { var n = g.p.pos = Level.Center(v.dials[i]); if (!g.Nearby().Value.label.Contains($"now {Data.SecretSymbols[v.code[i]]})")) Do(n, "Turn the"); else break; }
          if (!v.way.open) throw new Exception("the vault stayed shut"); g.p.pos = room; Run(20); int points = h.skillPoints; Slay(e => e.role == "vault"); if (h.skillPoints < points + 3 || !g.drops.Any(d => d.item.rarity == "legendary")) throw new Exception("no vault reward"); break;
        }
        case "sanctum": {
          if (g.map.sanctum is not { } s) continue; g.p.pos = Level.Center(s.pillars[s.order[1]]); g.Nearby().Value.act(); if (!got.Last().StartsWith("The flames")) throw new Exception("wrong order worked");
          foreach (int c in s.order) Do(Level.Center(s.pillars[c]), "Light the"); g.p.pos = Level.Center(s.outer.room); Run(1); if (g.stage != "swarm" || !g.level.IsWall(Level.Center(s.outer.seal[1]))) throw new Exception("no swarm");
          for (int i = 0; i < 40 && g.stage == "swarm"; i++) { Run(2.1); Slay(e => e.role == "wave"); } if (g.stage != "inner") throw new Exception($"stuck at {g.stage}");
          var front = Level.Center(s.inner.seal[1]) - new V(s.inner.side.x, s.inner.side.y) * 2.4; Do(front, "Watch the inner seal"); Run(5.5); foreach (int c in s.sequence) Do(Level.Center(s.plates[c]), "Touch the");
          g.p.pos = Level.Center(s.inner.room); Run(5); Slay(e => e.role == "guard"); Run(8); if (g.stage != "keeper") throw new Exception($"no Keeper: {g.stage}"); Slay(e => e.role == "keeper");
          var m = g.drops.Select(d => d.item).FirstOrDefault(i => i.attuned == "knight"); if (g.stage != "done" || m == null || m.stats.Count(x => x.Value < 0) != 1 || g.level.IsWall(Level.Center(s.inner.seal[1]))) throw new Exception("no sanctum reward"); break;
        }
        case "finds": {
          var n = g.props.FirstOrDefault(x => x.kind == "note"); var pile = g.props.First(x => x.kind == "embers"); if (n == null) continue; Do(n.pos, "Read the note"); if (g.read.Count != 1) throw new Exception("note not kept");
          double had = h.embers; g.p.pos = pile.pos; Run(0.1); if (h.embers != had + 70 || h.lost != null) throw new Exception("embers not recovered"); break;
        }
        default: {
          g.p.pos = g.trader.pos + new V(0, 1.6); g.p.face = new V(0, -1); for (int i = 0; i < 20 && g.boss == null; i++) { g.p.face = new V(0, -1); g.Use(h.Class.basic); Run(0.9); } string id = what == "demon" ? "merchant_demon" : "hoarder"; if (g.boss?.def.id != id) throw new Exception($"{what}: fought {g.boss?.def.id ?? "nobody"}");
          bool tired = false; g.p.pos = Level.Center(g.map.start); for (int i = 0; i < 60; i++) { Run(0.5); tired |= g.boss.state == "tired"; } if (what == "demon" && !tired) throw new Exception("the demon never rests");
          Slay(e => e.isBoss); if (!g.bossDead || (what == "demon" && g.drops.Count(d => d.item.mythic) != 2)) throw new Exception("no reward"); g.Start(h); if (what == "demon" && g.trader != null) throw new Exception("he came back"); break;
        }
      }
      return $"{what}: worked from start to end (floor {h.floor})";
    }
    throw new Exception($"never found a floor with {what}");
  }

  // Four skeletons never bunch up: not when raised, not following you, not around one enemy.
  static string Spread() {
    var g = new Game(new Rng(3)); g.show = _ => { }; g.Start(Rules.NewHero("necromancer")); string told = "skeletons keep apart:";
    double Closest() { var s = g.allies.Where(a => a.Alive && a.def.id == "skeleton").ToList(); if (s.Count != 4) throw new Exception($"{s.Count} skeletons"); return s.SelectMany(a => s.Where(b => b != a).Select(b => a.pos.To(b.pos))).Min(); }
    void Check(string when, double least) { double c = Closest(); if (c < least) throw new Exception($"skeletons {c:0.00} apart {when}"); told += $" {c:0.0} {when},"; }
    void Run(double t) { for (; t > 0; t -= 1 / 30.0) { g.p.invuln = 9; foreach (var a in g.allies) { a.hp = a.maxHp; a.life = 99; } g.Update(1 / 30.0); } }
    var z = g.foes.First(e => !e.big); g.foes.Clear(); g.hero.mp = 999; for (int i = 0; i < 6 && g.allies.Count < 4; i++) { g.Use("raise_skeletons"); Run(0.5); g.hero.mp = 999; if (g.allies.Count < 4) Run(12); }
    Check("raised", 0.9); g.moveX = 1; Run(1); g.moveX = 0; Run(1.5); Check("following", 0.9);
    z.pos = g.p.pos + new V(2, 0); z.asleep = false; g.foes.Add(z); z.hp = z.maxHp = 1e9; Run(3); Check("fighting", 0.8); return told;
  }

  // A boss's slam throws rocks: they hurt if they hit you, and a hero's blow carries them a step forward.
  static string Rocks() {
    var g = new Game(new Rng(3)); g.show = _ => { }; g.Start(Rules.NewHero("mage")); var boss = g.foes.First(e => e.isBoss); boss.hp = boss.maxHp = 1e9; g.foes.Clear(); g.foes.Add(boss);
    List<Shot> All() => g.shots.Where(s => s.look == "rock").ToList(); g.p.pos = Level.Center(g.map.boss) + new V(0, 5); for (int i = 0; i < 900 && All().Count == 0; i++) { g.p.invuln = 9; g.Update(1 / 30.0); }
    int n = All().Count; if (n < 6) throw new Exception($"{n} rocks from a slam"); var rock = All()[0]; g.p.pos = rock.pos + rock.dir * 0.8; g.p.invuln = 0; double had = g.hero.hp; g.Update(1 / 30.0); g.Update(1 / 30.0); if (g.hero.hp >= had) throw new Exception("a rock went through the hero");
    g = new Game(new Rng(3)); g.show = _ => { }; g.Start(Rules.NewHero("knight")); g.foes.Clear(); var from = g.p.pos; g.p.invuln = 9; g.Use(g.hero.Class.basic); for (int i = 0; i < 12; i++) g.Update(1 / 30.0); double step = g.p.pos.To(from); if (step < 0.2) throw new Exception("no step into the swing");
    return $"slams: {n} rocks, each hurts; a swing steps {step:0.00} forward";
  }

  static int Main(string[] args) {
    var want = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "../../../golden.txt")); var got = Golden().ToList(); int bad = 0;
    for (int i = 0; i < Math.Max(want.Length, got.Count); i++) {
      string w = i < want.Length ? want[i] : "(nothing)", g = i < got.Count ? got[i] : "(nothing)";
      if (w != g && bad++ < 6) Console.WriteLine($"FAIL line {i + 1}\n  web   {w}\n  unity {g}");
    }
    Console.WriteLine(bad == 0 ? $"rules: all {got.Count} results match the web version" : $"rules: {bad} of {want.Length} differ");
    Fixed(); foreach (var s in new[] { "vault", "sanctum", "finds", "demon", "mordecai" }) Console.WriteLine(Secrets(s));
    Console.WriteLine(Spread()); Console.WriteLine(Rocks());
    foreach (var c in Data.ClassOrder) Console.WriteLine(Play(c, null, 13, 11));
    Console.WriteLine(Play("necromancer", "rush", 16, 5)); Console.WriteLine(Play("knight", "daily", 7, 6));
    const string sounds = "unity/Assets/Resources/web/sounds"; // only there after `npm run unity:assets`
    if (Directory.Exists(sounds)) foreach (var s in heard.OrderBy(x => x)) if (!Directory.EnumerateFiles(sounds, SoundNames.File(s) + "*").Any()) { bad++; Console.WriteLine($"no sound for {s}"); }
    return bad == 0 ? 0 : 1;
  }
}
