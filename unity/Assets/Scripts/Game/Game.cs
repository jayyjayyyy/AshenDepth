using System;
using System.Collections.Generic;
using System.Linq;

// The game itself, with no Unity in it: it moves everyone, decides what hits, and tells the view what to show through Cue.
// Ported from src/game/game.js. Foes.cs holds the enemies, Places.cs the things you find on a floor.

// Something to show or hear. kind: say, banner, float, ring, sparks, warn, warnline, warncone, arc, beam, bolt, pool, sound, mood, shake, loot, relics, died (at once), dead (after the fall), floor, note.
public class Cue { public string kind, text, sub, style; public V a, b; public double r, w, time; public uint color; public bool mine; public List<V> path; public List<string> list; }

public class Body {
  static int made;
  public readonly int key = ++made; // the view keeps one model per key
  public string model, tint; public V pos; public double yaw, r = 0.5, height = 1.8, scale = 1, lift, fade = 1;
  public bool moving; public int swings; public string move; public double strikeIn; // swings goes up by one for each attack to play
  public uint flash; public int flashes;
  public void Swing(string how, double wind) { swings++; move = how; strikeIn = wind; }
  public void Flash(uint c) { flash = c; flashes++; }
  public void Face(V dir) { if (dir.Length > 1e-6) yaw = Math.Atan2(dir.x, dir.z); }
}
public class Swing { public double t, strikeIn, dur, step, left; public V dir; }
public class Player : Body {
  public V face = new(0, 1), aim; public double aimT, invuln, invisible, potionCd, slowT, frozenT, hurtT = 99, stillT, luck, bulwarkCd, cloakT, noMpT, drawT = 6, counterT, counterPow; public bool dead, rose;
  public readonly Dictionary<string, double> cds = new(); public readonly List<(Dictionary<string, double> mods, double until)> buffs = new(); public List<string> hand = new();
  public V dash; public double dashT, dashSpeed, dashMult, dashStun; public readonly HashSet<Enemy> dashHit = new(); public Swing swing; public AbilityEffect counter; public string counterId;
}
public class Ally : Body { public AllyDef def; public string slot, item; public double hp, maxHp, power = 1, life, cd, biteCd, healT = 3, lostT; public bool raised, gone; public bool Alive => life > 0 && hp > 0; }
public class Shot : Body { public bool mine, ally, pierce, boom; public V dir; public double speed, left, dmg, blast, slow; public uint color; public AbilityEffect fx; public Enemy from; public readonly HashSet<Enemy> hit = new(); public string look; }
public class Zone { public bool mine; public V pos; public double r, t, every, dmg; public int left; public uint color; public AbilityEffect fx; public Enemy from; public string sound; }
public class Trap { public V pos; public double r, arm, life, dmg; public AbilityEffect fx; }
public class Soul { public V pos; public double t; }
public class Drop { public V pos; public Item item; public double t = 0.6; public bool told; }

public partial class Game {
  public Hero hero; public Player p; public Floor map; public Level level; public Stats stats; public Dictionary<string, double> asc;
  public readonly List<Enemy> foes = new(); public readonly List<Ally> allies = new(); public readonly List<Shot> shots = new(); public readonly List<Zone> zones = new();
  public readonly List<Trap> traps = new(); public readonly List<Soul> souls = new(); public readonly List<Drop> drops = new();
  public double time, seed, moveX, moveZ, slowMo, hitStop; public bool attacking, rush, rested, bossLocked, bossDead, bossHurtMe; public int floor;
  public string curse, theme; public Perk Curse => curse != null ? Data.Curses[curse] : NoCurse;
  static readonly Perk NoCurse = new();
  public Action<Cue> show = _ => { }; public Action<string, double, bool> feat = (_, _, _) => { }; public Action<Hero> save = _ => { };
  public Rng luck;
  readonly List<(double at, Action act)> timers = new();
  double stormCount, castCount, critHealT, sigT = -99, drained, queued; int sigHits, rampage; double rampageT, streakT; public int streak; string queuedId;

  public Game(Rng luck = null) { this.luck = luck ?? new Rng(DateTime.Now.Ticks % 1000000007); }

  // ---------- telling the view ----------
  public void Say(string text, string style = "") => show(new Cue { kind = "say", text = text, style = style });
  public void Banner(string text, string sub) => show(new Cue { kind = "banner", text = text, sub = sub });
  void Float(V at, string text, string style, double h = 1.6) => show(new Cue { kind = "float", a = at, text = text, style = style, r = h });
  void Ring(V at, double r, uint color, double time = 0.4) => show(new Cue { kind = "ring", a = at, r = r, color = color, time = time });
  void Sparks(V at, uint color, int n) => show(new Cue { kind = "sparks", a = at, color = color, r = n });
  void Warn(V at, double r, double time, uint color = 0xff3020, bool mine = false) => show(new Cue { kind = "warn", a = at, r = r, time = time, color = color, mine = mine });
  void WarnLine(V from, V dir, double len, double wide, double time, uint color = 0xff3020) => show(new Cue { kind = "warnline", a = from, b = from + dir * len, w = wide, time = time, color = color });
  void Beam(V a, V b, uint color) => show(new Cue { kind = "beam", a = a, b = b, color = color, time = 0.25 });
  public void Sound(string name, V? at = null) => show(new Cue { kind = "sound", text = name, a = at ?? p.pos });
  void Shake(double k) => show(new Cue { kind = "shake", r = k });

  double Rand(double a, double b) => luck.Range(a, b);
  bool Chance(double k) => luck.Next() < k;
  void Later(double t, Action act) { if (t <= 0) act(); else timers.Add((time + t, act)); }
  bool Has(string relic) => hero.Has(relic);
  string Sig => hero.Worn("weapon")?.sig;
  public void Refresh() => stats = Rules.Compute(hero, p?.buffs.Select(b => b.mods));
  public void Heal(double amount, bool tell = false) { if (p.dead) return; hero.hp = Math.Min(stats.hp, hero.hp + amount); if (tell) Float(p.pos, $"+{Rules.Round(amount)}", "heal"); }
  static uint Col(double c) => (uint)c;

  // ---------- floors ----------
  public void Start(Hero h) {
    hero = h; rush = h.mode == "rush"; asc = Rules.Ascension(h); p = null;
    seed = h.mode == "daily" ? Rules.DailySeed(DateTime.Now.ToString("yyyy-MM-dd")) : Math.Floor(luck.Next() * 1e9);
    if (h.mode == "daily") feat("dailyRuns", 1, false); Enter(h.floor, true);
  }

  public void Enter(int n, bool fresh = false) {
    int wolves = fresh || p == null ? 0 : allies.Count(a => a.def.id == "wolf" && a.Alive);
    var hand = p?.hand ?? new();
    foes.Clear(); allies.Clear(); shots.Clear(); zones.Clear(); traps.Clear(); souls.Clear(); drops.Clear(); timers.Clear();
    hero.floor = floor = n; time = 0; slowMo = hitStop = 0; streak = 0; streakT = rampageT = 0; critHealT = -9; sigT = -99;
    bossLocked = bossDead = bossHurtMe = rested = relicDue = false; boss = null;
    map = Floor.Make(n, seed + n * 1013, !rush && Floor.VaultFloors(seed).Contains(n), !rush && Floor.SanctumFloors(seed).Contains(n)); level = new Level(map);
    curse = Rules.RollCurse(seed, n, map.rest); theme = rush ? null : Rules.RollTheme(seed, n, map.rest);
    p = new Player { model = "player_" + hero.classId, height = 1.85, hand = hand };
    Refresh();
    if (!fresh) foreach (var it in hero.worn.Values.Concat(hero.bag)) if (it is { mythic: true }) Rules.RollMythic(it, luck, n);
    SetUpPlaces();
    string name = curse != null ? $"Floor {n} · {Curse.name}" : map.rest ? $"Floor {n} · Rest Area" : $"Floor {n}";
    Banner(name, map.rest ? "Rest at the bonfire to save. The trader buys and sells." : rush ? "Boss Rush: step inside when you're ready." : curse != null ? Curse.desc : "Find the boss. Its room seals behind you.");
    if (theme != null) Later(4.2, () => Banner(Data.Themes[theme].name, Data.Themes[theme].desc));
    if (wolves > 0) Wolves(wolves);
    level.Reveal(p.pos); level.UpdateFlow(p.pos);
    int up = Rules.GainXp(hero, 0, n); if (up > 0) LevelUp(up);
    if (hero.mode == null) { save(hero); feat("deepest", n, true); if (n == Rules.GoalFloor) feat("ascension", hero.ascension + 1, true); }
    show(new Cue { kind = "floor" }); show(new Cue { kind = "mood", text = "calm" });
  }

  // ---------- every frame ----------
  public void Update(double dt) {
    if (p.dead) { time += dt; RunTimers(); UpdateShots(dt); return; }
    if (hitStop > 0) { hitStop -= dt; return; }
    if (slowMo > 0) { slowMo -= dt; dt *= 0.35; }
    time += dt; hero.run.time += dt; if (time > streakT) streak = 0;
    RunTimers();
    foreach (var k in p.cds.Keys.ToList()) p.cds[k] = Math.Max(0, p.cds[k] - dt);
    p.buffs.RemoveAll(b => b.until <= time); Refresh();
    p.invuln -= dt; p.invisible -= dt; p.potionCd -= dt; p.slowT -= dt; p.frozenT -= dt; p.hurtT += dt; p.luck -= dt; p.bulwarkCd -= dt; p.aimT -= dt;
    if (hero.classId == "jester") { if (p.hand.Count >= 3) p.drawT = 6; else if ((p.drawT -= dt) <= 0) { p.drawT = 6; p.hand.Add(DrawCard()); } }
    hero.mp = Math.Min(stats.mp, hero.mp + (1 + stats.mp * 0.01) * (hero.Class.mpRegen > 0 ? hero.Class.mpRegen : 1) * (1 + stats.Talent("mpRegen")) * dt);
    if (!Curse.noRegen) {
      double regen = stats.Talent("regen") + p.buffs.Sum(b => b.mods.TryGetValue("hpRegen", out double v) ? v : 0);
      if (p.hurtT > hero.Diff.regenDelay && stats.mods["noRegen"] == 0) regen += hero.Diff.regenRate * asc["healMul"];
      hero.hp += stats.hp * regen * dt;
    }
    hero.hp = Math.Min(hero.hp, stats.hp);
    MovePlayer(dt);
    if (p.counter != null && (p.counterT -= dt) <= 0) { p.counter = null; p.cds[p.counterId] *= 0.5; } // nothing came: half the cooldown back
    queued -= dt;
    if (attacking) Use(hero.Class.basic, true);
    if (queued > 0 && Use(queuedId, queuedId == hero.Class.basic)) queued = 0;
    level.UpdateFlow(p.pos); level.Reveal(p.pos);
    UpdateFoes(dt); if (p.dead) return;
    UpdateAllies(dt); SyncSummons(); UpdateShots(dt); UpdateZones(dt); UpdateTraps(dt); UpdatePlaces(dt);
  }
  void RunTimers() { for (int i = 0; i < timers.Count; i++) if (timers[i].at <= time) { var act = timers[i].act; timers.RemoveAt(i--); act(); if (map == null) return; } }
  // Remembers a tap for a moment, so pressing a little early still works.
  public void Press(string id) { queuedId = id; queued = 0.35; }
  bool Moving => Math.Sqrt(moveX * moveX + moveZ * moveZ) > 0.12;

  void MovePlayer(double dt) {
    p.moving = false;
    if (p.dashT > 0) {
      double step = Math.Min(p.dashT, dt); level.Move(ref p.pos, p.dash * (p.dashSpeed * step), p.r); p.dashT -= dt; p.moving = true;
      if (p.dashMult > 0) foreach (var e in foes.ToList()) if (e.pos.To(p.pos) < e.r + 1.4 && p.dashHit.Add(e)) Hit(e, stats.atk * p.dashMult, new AbilityEffect { stun = p.dashStun }, p.pos);
    } else if (Moving && p.frozenT <= 0) {
      var dir = new V(moveX, moveZ); double k = Math.Min(1, (dir.Length - 0.12) / 0.6 + 0.35);
      level.Move(ref p.pos, dir.Unit * (stats.speed * k * (p.slowT > 0 ? 0.55 : 1) * dt), p.r); p.face = dir.Unit; p.moving = true;
    }
    p.stillT = p.moving ? 0 : p.stillT + dt;
    if (p.swing is { } s) { s.t += dt; if (s.left > 0 && s.t <= s.strikeIn + dt) { double step = Math.Min(s.left, s.step / Math.Max(0.05, s.strikeIn) * dt); s.left -= step; level.Move(ref p.pos, s.dir * step, p.r); } if (s.t >= s.dur) p.swing = null; }
    p.Face(p.aimT > 0 ? p.aim : p.face);
  }

  // ---------- abilities ----------
  public double Cost(string id) { var a = Data.Abilities[id]; return a.mp == 0 ? 0 : Rules.Round(a.mp * stats.mods["mpCost"] * (Sig == "hierophant" ? 0.8 : 1)); }
  public double Cooldown(string id) => Data.Abilities[id].cd * Rules.Power(hero, id).cd * stats.mods["cdMul"] * (id == hero.Class.basic ? 1 : 1 - stats.cdr / 100);
  public double Left(string id) => p.cds.TryGetValue(id, out double v) ? v : 0;
  Enemy Nearest(V from, double range, Enemy not = null) => foes.Where(e => !e.asleep && e != not && e.pos.To(from) < range && level.Sees(from, e.pos)).OrderBy(e => e.pos.To(from)).FirstOrDefault();

  public bool Use(string id, bool basic = false) {
    if (p.dead || p.frozenT > 0 || p.dashT > 0 || Left(id) > 0) return false;
    double cost = Cost(id);
    if (hero.mp < cost) { if (time - p.noMpT > 0.8) { p.noMpT = time; Float(p.pos, "Not enough MP", "mana"); } return false; }
    hero.mp -= cost; p.cds[id] = Cooldown(id);
    if (!basic && Chance(stats.Talent("echo"))) { hero.mp += cost; p.cds[id] *= 0.5; Float(p.pos, "Echo!", "mana"); }
    var at = Nearest(p.pos, basic ? 13 : 15); var dir = at != null ? (at.pos - p.pos).Unit : p.face;
    double wind = basic ? 0.2 : 0.3, dur = basic ? 0.42 : 0.55;
    p.aim = dir; p.aimT = dur; if (!Moving) p.face = dir;
    p.Swing(basic ? "attack" : id, wind); // an ability plays the motion made for it p.swing = new Swing { strikeIn = wind, dur = dur, dir = dir, step = basic ? 0.42 : 0.72, left = basic ? 0.42 : 0.72 };
    if (basic) p.cds[id] = Math.Max(p.cds[id], wind + 0.14);
    var effects = Data.Abilities[id].effects; double power = Rules.Power(hero, id).dmg; bool steady = false;
    if (basic && hero.classId == "archer" && p.stillT >= 0.8) { steady = true; p.stillT = 0; Ring(p.pos, 1.2, 0xffd24a, 0.25); } // Steady Aim: a heavy piercing shot
    if (!basic && stats.Talent("overcharge") > 0 && ++castCount % 4 == 0) { power *= 1 + stats.Talent("overcharge"); Float(p.pos, "Overcharge!", "crit"); }
    if (!basic && stats.Talent("flow") > 0) foreach (var k in p.cds.Keys.ToList()) if (k != id && k != hero.Class.basic) p.cds[k] = Math.Max(0, p.cds[k] - stats.Talent("flow"));
    Run(effects, id, dir, at, power, wind, steady);
    if (!basic && Has("echo_stone") && Chance(0.15)) { p.cds[id] = 0; Float(p.pos, "Echo!", "info"); }
    if (basic && Has("storm_sigil") && ++stormCount % 8 == 0) Run(new[] { new AbilityEffect { type = "proj", speed = 24, mult = 0.7, count = 3, spread = 30, range = 14, size = 0.3, color = 0xfff27a } }, id, dir, at, 1, 0);
    if (trader != null) PokeTrader();
    return true;
  }

  void Run(AbilityEffect[] effects, string id, V dir, Enemy at, double power, double wind, bool steady = false) {
    double Atk() { Refresh(); return stats.atk * power; }
    Sound(id);
    foreach (var e in effects) switch (e.type) {
      case "melee":
        for (int h = 0; h < Math.Max(1, e.hits); h++) Later(wind + h * (e.interval > 0 ? e.interval : 0.1), () => {
          if (p.dead) return;
          show(new Cue { kind = "arc", a = p.pos, b = dir, r = e.range, w = e.arc, color = Col(e.color), time = 0.28 }); HitCrack(p.pos, e.range + 0.3);
          foreach (var f in foes.ToList()) { var d = f.pos - p.pos; if (!f.asleep && d.Length <= e.range + f.r && (e.arc >= 360 || d.Length < 0.5 || Math.Acos(Rules.Clamp(d.Unit.Dot(dir), -1, 1)) <= e.arc * Math.PI / 360 + 0.15)) Hit(f, Atk() * e.mult, e, p.pos); }
        });
        break;
      case "proj":
        for (int i = 0, n = (int)Math.Max(1, e.count); i < n; i++) {
          var way = dir.Turn(n > 1 ? (-e.spread / 2 + e.spread * i / (n - 1)) * Math.PI / 180 : 0);
          Later(wind, () => { if (!p.dead) Shoot(new Shot { mine = true, pos = p.pos, dir = way, speed = e.speed * (steady ? 1.3 : 1), left = e.range, dmg = Atk() * e.mult * (steady ? 1.8 : 1), blast = e.radius, pierce = e.pierce || steady, r = e.size > 0 ? e.size : 0.3, color = steady ? 0xffd24a : Col(e.color), fx = e, look = id }); });
        }
        break;
      case "aoe":
        AddZone(new Zone { mine = true, pos = e.at == "target" ? at?.pos ?? p.pos + dir * 6 : p.pos, r = e.radius, t = e.delay > 0 ? e.delay : wind, left = (int)Math.Max(1, e.ticks), every = e.interval > 0 ? e.interval : 0.3, dmg = Atk() * e.mult, color = Col(e.color), fx = e, sound = e.noImpact ? null : id + "_hit" });
        break;
      case "dash":
        var go = e.back ? dir * -1 : dir;
        if (Has("cinder_heart")) foreach (double t in new[] { 0, 0.22 }) Later(t, () => AddZone(new Zone { mine = true, pos = p.pos, r = 2, left = 3, every = 0.4, dmg = Atk() * 0.5, color = 0xff7a2a, fx = new AbilityEffect() }));
        if (e.teleport) { Ring(p.pos, 1.5, 0xa98bff, 0.3); for (int i = 0; i < 20; i++) level.Move(ref p.pos, go * (e.dist / 20), p.r); Ring(p.pos, 1.5, 0xa98bff, 0.3); }
        else { p.dash = go; p.dashT = 0.2; p.dashSpeed = e.dist / 0.2; p.dashMult = e.mult * power; p.dashStun = e.stun; p.dashHit.Clear(); }
        if (!e.back) p.face = go;
        if (e.invuln) p.invuln = Math.Max(p.invuln, 0.3);
        if (id == "pounce") Later(0.25, () => { foreach (var w in allies) if (w.def.id == "wolf") Recall(w); });
        break;
      case "buff":
        p.buffs.Add((e.mods ?? new(), time + e.duration));
        if (e.invisible) { p.invisible = e.duration; foreach (var f in foes) if (!f.big) f.aggro = false; }
        Ring(p.pos, 2, e.aura > 0 ? Col(e.aura) : 0xffe08a, 0.5); Float(p.pos, Data.Abilities[id].name, "heal");
        break;
      case "heal": if (e.pct < 0) { hero.hp = Math.Max(1, hero.hp + stats.hp * e.pct); Float(p.pos, $"{Rules.Round(stats.hp * e.pct)}", "hurt"); } else Heal(stats.hp * e.pct, true); Ring(p.pos, 2, e.pct < 0 ? 0xd8202au : 0x6aff8a, 0.5); break;
      case "summon":
        if (e.kind == "wolf") { Wolves((int)e.count); break; }
        if (Data.Allies[e.kind].cap > 0) foreach (var a in allies) if (a.def.id == e.kind && a.slot == null) a.life = 0;
        for (int i = 0; i < e.count; i++) Summon(e.kind, e.duration, power);
        break;
      case "trap": traps.Add(new Trap { pos = p.pos + dir * 1.6, r = e.radius, arm = e.arm, life = e.life, dmg = Atk() * e.mult, fx = e }); break;
      case "random": var pick = luck.Pick(e.pool); Float(p.pos, Data.Abilities[pick].name + "!", "info"); Run(Data.Abilities[pick].effects, pick, dir, at, power, wind); break;
      case "counter": p.counter = e; p.counterT = e.window; p.counterPow = power; p.counterId = id; Ring(p.pos, 1.2, Col(e.color), e.window); break;
      case "chain":
        Later(wind, () => {
          if (p.dead) return;
          var path = new List<V> { p.pos }; var done = new HashSet<Enemy>(); double dmg = Atk() * e.mult; var f = at != null && at.pos.To(p.pos) <= e.range ? at : null;
          for (int j = 0; j <= e.jumps && f != null; j++) { var from = path[^1]; done.Add(f); path.Add(f.pos); var here = f.pos; Hit(f, dmg, new AbilityEffect { stun = e.stun, color = e.color }, from); dmg *= e.falloff; f = foes.Where(x => !x.asleep && !done.Contains(x) && x.pos.To(here) < e.jump && level.Sees(here, x.pos)).OrderBy(x => x.pos.To(here)).FirstOrDefault(); }
          if (path.Count == 1) path.Add(p.pos + dir * (e.range * 0.6));
          show(new Cue { kind = "bolt", path = path, color = Col(e.color), time = 0.3 });
        });
        break;
    }
  }

  // ---------- dealing damage ----------
  // ally: dealt by a summon (no talents, sets or weapon effects). shot: an arrow or bolt (weak points, no push).
  public void Hit(Enemy e, double raw, AbilityEffect o, V from, bool ally = false, bool shot = false, bool echo = false) {
    if (e.dead) return;
    bool own = !ally, weak = shot && own && e.weakT > 0, crit = weak || luck.Next() * 100 < stats.crit; var tl = stats.talents; double k = 1;
    if (e.mark > 0) k *= 1.2; if (Has("glass_crown")) k *= 1.3; if (Has("executioner") && e.hp < e.maxHp * 0.25) k *= 1.4;
    if (own) {
      if (Moving) k *= 1 + stats.Talent("moveDmg"); if (stats.Talent("lastStand") > 0 && hero.hp < stats.hp * 0.35) k *= 1.2;
      if (e.hp < e.maxHp * 0.35) k *= 1 + stats.Talent("execute"); if (rampageT > time) k *= 1 + stats.Talent("rampage") * rampage;
    }
    if (o.shatter > 0 && e.slow > 0) k *= o.shatter;
    double bonus = own ? stats.Talent("critDmg") + stats.mods["critBonus"] : 0;
    double dmg = Math.Max(1, raw * Rand(0.9, 1.1) * (weak ? 2.2 + bonus : crit ? 1.75 + bonus : 1) * k * (own ? Ward(e) : 1) * (Curse.enemyTaken > 0 ? Curse.enemyTaken : 1) * (50 / (50 + e.armor)));
    if (own) { hero.run.dmgDealt += Math.Min(dmg, Math.Max(0, e.hp)); hero.run.biggestHit = Math.Max(hero.run.biggestHit, Rules.Round(dmg)); }
    if (own && crit) {
      if (stats.Talent("critHeal") > 0 && time - critHealT > 0.25) { critHealT = time; Heal(stats.hp * stats.Talent("critHeal")); }
      if (Has("vampire_tooth")) Heal(stats.hp * 0.02 * asc["healMul"]); if (Has("frost_fang")) e.slow = Math.Max(e.slow, 1.5); if (Sig == "hoarder") hero.gold += 2;
    }
    if (e.shield > 0) { if ((e.shield -= dmg) <= 0) { e.stun = Math.Max(e.stun, 1); Float(e.pos, "Shield broken!", "info", e.height); } } else e.hp -= dmg;
    e.aggro = true; e.asleep = false; e.hitT = time; e.Flash(crit ? 0xffe060u : 0xffffff); e.blow = (e.pos - from).Unit;
    Float(e.pos, $"{Rules.Round(dmg)}", crit ? "crit" : "dmg", e.height); Sound("hit", e.pos); Sparks(e.pos, o.color > 0 ? Col(o.color) : 0xffe2c4, crit ? 10 : 6);
    double give = e.isBoss ? 0.3 : e.big ? 0.5 : 1;
    e.stun = Math.Max(e.stun, o.stun * give); e.root = Math.Max(e.root, o.root * give); e.slow = Math.Max(e.slow, o.slow);
    if (o.poison > 0) { e.poison = Math.Max(e.poison, o.poison); e.poisonDps = Math.Max(e.poisonDps, raw * 0.35); }
    double drain = o.drain + stats.mods["drain"] + (own ? stats.lifesteal / 100 + (crit ? stats.Talent("critLeech") : 0) : 0);
    if (drain > 0) { double h = dmg * drain * asc["healMul"]; Heal(h); if ((drained += h) >= 3) { Float(p.pos, $"+{Rules.Round(drained)}", "heal"); drained = 0; } }
    if (o.pull && !e.isBoss) Drag(e, 0.6);
    else if (own && !e.isBoss && !echo) level.Move(ref e.pos, (e.pos - from).Unit * ((o.knock > 0 ? o.knock : shot ? 0.4 : 1.05) * (e.big ? 0.4 : 1)), e.r);
    if (own && !shot && !echo) { hitStop = 0.05; }
    if (!e.big) foreach (var f in foes) if (!f.asleep && f.pos.To(e.pos) < 7) f.aggro = true;
    if (own && !echo) WeaponSig(e, dmg, crit);
    if (e.hp <= 0) Kill(e);
  }
  void Drag(Enemy e, double gap) { var d = p.pos - e.pos; double go = Math.Max(0, d.Length - (p.r + e.r + gap)); for (int i = 0; i < 10; i++) level.Move(ref e.pos, d.Unit * (go / 10), e.r); Beam(e.pos, p.pos, 0x6ad8ff); }
  // Traps and thorns: plain damage, no crits or talents.
  void Burn(Enemy e, double dmg) { if (e.dead || e.asleep) return; e.hp -= dmg; e.aggro = true; e.Flash(0xff7040); Float(e.pos, $"{Rules.Round(dmg)}", "dmg", e.height); if (e.hp <= 0) Kill(e); }

  // What a weapon forged from a boss's soul does.
  void WeaponSig(Enemy e, double dmg, bool crit) {
    if (Sig == null || e.dead) return;
    bool Ready(double wait) { if (time - sigT < wait) return false; sigT = time; return true; }
    void Around(V at, double r, double hurt, double stun) { foreach (var f in foes.ToList()) if (f != e && !f.asleep && f.pos.To(at) < r + f.r) Hit(f, hurt, new AbilityEffect { stun = stun }, at, echo: true); }
    switch (Sig) {
      case "warden": if (Ready(5)) { if (!e.isBoss) Drag(e, 0.6); e.stun = Math.Max(e.stun, e.isBoss ? 0.5 : 1); Float(e.pos, "Chained!", "info", e.height); } break;
      case "gaoler": if (Chance(0.2)) e.root = Math.Max(e.root, e.isBoss ? 0.4 : 1.2); break;
      case "drake": if (crit && Ready(0.4)) { Ring(e.pos, 2.5, 0xff7a1a); Around(e.pos, 2.5, dmg * 0.6, 0); } break;
      case "spiderqueen": e.slow = Math.Max(e.slow, 2); break;
      case "plaguemother": e.poison = Math.Max(e.poison, 3); e.poisonDps = Math.Max(e.poisonDps, stats.atk * 0.3); break;
      case "tyrant": if (Chance(0.25)) goto case "plaguemother"; break;
      case "fallen": Heal(dmg * 0.05); break;
      case "revenant": if (Chance(0.15) && Ready(1)) { e.stun = Math.Max(e.stun, e.isBoss ? 0.4 : 1.2); Float(e.pos, "Frozen!", "info", e.height); } break;
      case "colossus": if (++sigHits >= 6) { sigHits = 0; Ring(p.pos, 3.5, 0xc8a070); Around(p.pos, 3.5, stats.atk * 0.8, 0.6); } break;
    }
  }

  // ---------- taking damage ----------
  public bool Hurt(double raw, Enemy by = null) {
    if (p.dead || p.invuln > 0) return false;
    if (p.counter is { } c) { // Riposte
      p.counter = null; p.invuln = 0.5; Float(p.pos, "Parry!", "crit"); Sound("parry"); show(new Cue { kind = "arc", a = p.pos, b = p.face, r = c.range, w = 360, color = Col(c.color), time = 0.3 });
      foreach (var f in foes.ToList()) if (!f.asleep && f.pos.To(p.pos) < c.range + f.r) Hit(f, stats.atk * c.mult * p.counterPow, new AbilityEffect { stun = c.stun, knock = 2.2 }, p.pos);
      return false;
    }
    if (Chance(stats.Talent("dodge"))) { p.invuln = 0.15; Float(p.pos, "Dodge!", "info"); return false; }
    double k = 1;
    if (stats.Talent("lastStand") > 0 && hero.hp < stats.hp * 0.35) k *= 0.7;
    if (stats.Talent("bulwark") > 0 && p.bulwarkCd <= 0) { k *= 0.5; p.bulwarkCd = 6; Ring(p.pos, 1.6, 0x9fc8ff); }
    if (stats.Talent("thorns") > 0 && by != null && by.pos.To(p.pos) < 4.5) Burn(by, raw * stats.Talent("thorns"));
    if (Has("glass_crown")) k *= 1.2; if (Has("iron_will") && hero.hp < stats.hp * 0.3) k *= 0.75;
    double dmg = Math.Max(1, raw * Rand(0.9, 1.1) * k * (Curse.playerTaken > 0 ? Curse.playerTaken : 1) * (50 / (50 + stats.def)) * stats.mods["dmgTaken"] * asc["dmgTaken"]);
    hero.run.dmgTaken += Math.Min(dmg, Math.Max(0, hero.hp)); hero.hp -= dmg; hero.run.killer = by?.name ?? "the Depths";
    if (stats.mods["reflect"] > 0 && by != null) Burn(by, dmg * stats.mods["reflect"]);
    if (bossLocked && !bossDead) bossHurtMe = true;
    if (by?.affix == "vampiric" && !by.dead) by.hp = Math.Min(by.maxHp, by.hp + dmg * 1.5);
    p.hurtT = 0; p.invuln = 0.12; p.invisible = 0; p.Flash(0xff2020); Float(p.pos, $"{Rules.Round(dmg)}", "hurt"); Sound("hurt"); Shake(dmg > stats.hp * 0.15 ? 0.3 : 0.12);
    if (Has("wraith_cloak") && time > p.cloakT) { p.invuln = 0.8; p.cloakT = time + 6; Ring(p.pos, 1.5, 0xc8c8ff); }
    if (hero.hp <= 0 && p.luck > 0) { p.luck = 0; Rise(0.25, "Fool's Luck!", "Death missed you this time"); }
    if (hero.hp <= 0 && Has("phoenix_ash") && !p.rose) { p.rose = true; Rise(0.3, "Phoenix Ash!", "You rise from the flames"); }
    if (hero.hp <= 0) Die();
    return true;
  }
  void Rise(double share, string title, string sub) { hero.hp = stats.hp * share; p.invuln = 1.5; Ring(p.pos, 4, 0xff8a2a, 0.8); Banner(title, sub); }
  void Die() {
    hero.hp = 0; p.dead = true; streak = 0; Sound("fallen"); show(new Cue { kind = "mood", text = "calm" });
    if (bossLocked && !bossDead) feat("bossDeaths", 1, false);
    show(new Cue { kind = "died" }); Later(1.4, () => show(new Cue { kind = "dead" }));
  }

  // ---------- potions and cards ----------
  public void Drink(bool health) {
    if (p.dead || p.potionCd > 0 || (health ? hero.hpPotions : hero.mpPotions) <= 0) return;
    if (health ? hero.hp >= stats.hp : hero.mp >= stats.mp) { Say(health ? "Health is already full" : "MP is already full"); return; }
    double k = hero.Diff.potionMul * stats.mods["potionMul"] * asc["healMul"]; p.potionCd = 1; hero.run.potions++; Sound("potion");
    if (health) { hero.hpPotions--; Heal(stats.hp * 0.5 * (Curse.potionMul > 0 ? Curse.potionMul : 1) * k, true); }
    else { hero.mpPotions--; double a = stats.mp * 0.6 * k; hero.mp = Math.Min(stats.mp, hero.mp + a); Float(p.pos, $"+{Rules.Round(a)} MP", "mana"); }
  }
  string DrawCard() => luck.Pick(Data.CardOrder.Concat(hero.cards).ToList());
  public void PlayCard() {
    if (p.dead || p.hand.Count == 0) return;
    string card = p.hand[0], said = Data.Cards[card].name + "!";
    switch (card) {
      case "swap":
        var t = Nearest(p.pos, 12);
        if (t == null || t.isBoss || !level.Fits(t.pos, p.r) || !level.Fits(p.pos, t.r)) { Float(p.pos, t == null ? "No one to swap with" : "Can't swap with that", "info"); return; }
        (p.pos, t.pos) = (t.pos, p.pos); Ring(p.pos, 1.5, 0xff6ad5); Ring(t.pos, 1.5, 0xff6ad5); p.invuln = Math.Max(p.invuln, 0.3); Hit(t, stats.atk * 0.8, new AbilityEffect { stun = 1.4 }, p.pos, echo: true); break;
      case "wild":
        double r = luck.Next();
        if (r < 0.7) { var (what, key, v) = luck.Pick(new[] { ("Lucky Hand: +40% damage", "atkMul", 1.4), ("Sharp Eyes: +50% crit", "crit", 50.0), ("Quick Feet: faster", "speed", 2.0) }); p.buffs.Add((new() { [key] = v }, time + 6)); said = what; }
        else if (r < 0.85) { p.slowT = 3; said = "Bad draw: slowed!"; }
        else { hero.hp = Math.Max(1, hero.hp - stats.hp * 0.08); said = "Bad draw: -8% health"; }
        break;
      case "joker": foreach (var e in foes) if (!e.asleep && e.pos.To(p.pos) <= 9) { if (e.isBoss) e.stun = Math.Max(e.stun, 0.6); else { e.confused = e.big ? 2 : 3.5; e.cd = 0.3; } } Ring(p.pos, 9, 0xff6ad5, 0.6); break;
      case "ace": Run(new[] { new AbilityEffect { type = "proj", speed = 19, mult = 1.2, count = 12, spread = 330, range = 11, size = 0.3, pierce = true, color = 0xffe14a } }, hero.Class.basic, p.face, null, 1, 0); break;
      case "mirror": Summon("decoy", 6).pos = p.pos; p.invisible = 1; foreach (var e in foes) if (!e.big) e.aggro = false; break;
      case "encore": p.hand.RemoveAt(0); p.hand.Add(DrawCard()); p.hand.Add(DrawCard()); Float(p.pos, said, "info"); return;
      case "luck": p.luck = 20; break;
    }
    p.hand.RemoveAt(0); Float(p.pos, said, "info"); Sound("card");
  }

  // ---------- shots, blasts and traps ----------
  void Shoot(Shot s) { s.pos += s.dir * 0.6; s.Face(s.dir); shots.Add(s); }
  void UpdateShots(double dt) {
    for (int i = shots.Count - 1; i >= 0; i--) {
      if (i >= shots.Count) continue;
      var s = shots[i]; double step = s.speed * dt; s.pos += s.dir * step; s.left -= step; bool done = s.left <= 0 || level.IsWall(s.pos);
      if (done && s.mine && !s.ally) HitCrack(s.pos, 0.6 + s.blast); if (floor == 5 && trader != null && s.mine && !s.ally && trader.pos.To(s.pos) < 0.75 + s.r) PokeTrader(true);
      if (!done && s.mine) foreach (var e in foes.ToList()) {
        if (e.asleep || e.pos.To(s.pos) >= e.r + s.r + 0.25 || !s.hit.Add(e)) continue;
        if (s.blast > 0) { done = true; break; }
        Hit(e, s.dmg, s.fx, s.pos - s.dir, s.ally, true); if (!s.pierce) { done = true; break; }
      } else if (!done && !p.dead) {
        var a = allies.FirstOrDefault(x => x.Alive && x.pos.To(s.pos) < x.r + s.r + 0.1);
        if (a != null) { HurtAlly(a, s.dmg); done = true; }
        else if (p.pos.To(s.pos) < p.r + s.r + 0.1) { if (Hurt(s.dmg, s.from) && s.slow > 0) { p.slowT = s.slow; Say("Webbed! You're slowed."); } done = true; }
      }
      if (!done) continue;
      shots.Remove(s); Sparks(s.pos, s.color, 4);
      if (s.blast > 0) { Ring(s.pos, s.blast, s.color); Sound("explosion", s.pos); foreach (var e in foes.ToList()) if (!e.asleep && e.pos.To(s.pos) < s.blast + e.r) Hit(e, s.dmg, s.fx, s.pos, s.ally, true); }
    }
  }
  void AddZone(Zone z) {
    if (z.t > 0.35 || !z.mine) Warn(z.pos, z.r, z.t, z.color, z.mine);
    if (z.left > 1) Later(z.t, () => show(new Cue { kind = "pool", a = z.pos, r = z.r, time = z.left * z.every, color = z.color }));
    zones.Add(z);
  }
  void UpdateZones(double dt) {
    foreach (var z in zones.ToList()) {
      if ((z.t -= dt) > 0) continue;
      Ring(z.pos, z.r, z.color, 0.35); if (z.sound != null) Sound(z.sound, z.pos); if (z.r > 3) Shake(0.15);
      if (z.mine) { HitCrack(z.pos, z.r); foreach (var e in foes.ToList()) if (!e.asleep && e.pos.To(z.pos) < z.r + e.r) Hit(e, z.dmg, z.fx, z.pos, echo: z.left > 1); }
      else { if (p.pos.To(z.pos) < z.r + p.r) Hurt(z.dmg, z.from); foreach (var a in allies) if (a.pos.To(z.pos) < z.r + a.r) HurtAlly(a, z.dmg); }
      if (--z.left <= 0) zones.Remove(z); else z.t = z.every;
    }
  }
  void UpdateTraps(double dt) {
    foreach (var t in traps.ToList()) {
      t.arm -= dt; t.life -= dt; bool go = t.arm <= 0 && foes.Any(e => !e.asleep && e.pos.To(t.pos) < t.r * 0.6 + e.r);
      if (go) { Ring(t.pos, t.r, t.fx.root > 0 ? 0xc8a050u : 0xff4ad0); Sound("trap", t.pos); foreach (var e in foes.ToList()) if (!e.asleep && e.pos.To(t.pos) < t.r + e.r) { Hit(e, t.dmg, t.fx, t.pos); if (hero.classId == "ranger") Mark(e); } }
      if (go || t.life <= 0) traps.Remove(t);
    }
  }
  void Mark(Enemy e) { if (e.mark <= 0) Float(e.pos, "Marked", "info", e.height); e.mark = 4; }

  // ---------- summons ----------
  Ally Summon(string kind, double life, double power = 1) {
    var d = Data.Allies[kind]; if (Has("grave_bell")) power *= 1.25;
    var a = new Ally { def = d, model = d.model ?? kind, tint = d.tint, height = d.height, r = d.r > 0 ? d.r : 0.45, life = life, power = power, maxHp = stats.hp * d.hpPct * power };
    a.hp = a.maxHp; a.pos = Beside(a); allies.Add(a); Ring(a.pos, 1.5, Col(d.color)); return a;
  }
  // The open spot next to you that is farthest from your other summons.
  V Beside(Ally a) {
    double Room(V at) => allies.Where(o => o != a && o.Alive).Select(o => o.pos.To(at)).DefaultIfEmpty(9).Min(); double turn = Rand(0, 6.28);
    return Enumerable.Range(0, 12).Select(i => p.pos + V.At(turn + i * Math.PI / 6) * (1.3 + a.r)).Where(at => level.Fits(at, a.r)).OrderByDescending(Room).Append(p.pos).First();
  }
  void Wolves(int n) { var pack = allies.Where(a => a.def.id == "wolf" && a.Alive).ToList(); foreach (var w in pack) w.hp = w.maxHp = stats.hp * w.def.hpPct; for (int i = pack.Count; i < Math.Min(4, pack.Count + n); i++) Summon("wolf", double.PositiveInfinity); }
  void Recall(Ally a) { a.lostT = 0; a.pos = Beside(a); Ring(a.pos, 1.3, Col(a.def.color)); }
  void HurtAlly(Ally a, double raw) { a.hp -= raw * (a.def.dmgTaken > 0 ? a.def.dmgTaken : 1) * Rand(0.9, 1.1); a.Flash(0xff4040); if (a.hp <= 0) a.life = 0; }
  void HurtAllies(V at, double r, double raw) { foreach (var a in allies) if (a.pos.To(at) < r + a.r) HurtAlly(a, raw); }
  readonly Dictionary<string, double> back = new(); // gear slot → when its fallen summon returns
  void SyncSummons() {
    foreach (var slot in Rules.Slots) {
      var it = hero.Worn(slot); var mine = allies.FirstOrDefault(a => a.slot == slot);
      if (mine != null && mine.item != it?.id) { mine.life = 0; mine.gone = true; mine = null; }
      if (it?.summon == null || mine != null || (back.TryGetValue(slot, out double t) && t > hero.run.time)) continue;
      var a = Summon(it.summon, double.PositiveInfinity, it.rarity == "epic" ? 1.3 : it.rarity == "legendary" ? 1.7 : 1); a.slot = slot; a.item = it.id;
    }
  }
  void UpdateAllies(double dt) {
    var pack = allies.Where(a => a.def.speed > 0 && a.Alive).ToList(); // they walk in a ring around you, each in its own place
    foreach (var a in allies.ToList()) {
      var d = a.def; a.life -= dt; a.cd -= dt; a.biteCd -= dt; bool walked = a.moving; a.moving = false;
      if (a.life <= 0) { if (a.slot != null && !a.gone) { back[a.slot] = hero.run.time + 12; Say($"{Data.Summons[d.id].name} fell. It returns in 12s."); } Ring(a.pos, 1.2, Col(d.color), 0.3); allies.Remove(a); continue; }
      if (d.heal > 0 && (a.healT -= dt) <= 0) { a.healT = 3; if (hero.hp < stats.hp) { Heal(stats.hp * d.heal, true); Beam(a.pos, p.pos, Col(d.color)); } }
      double far = a.pos.To(p.pos); bool lost = far > 15 || (far > 9 && !level.Sees(a.pos, p.pos)); a.lostT = lost ? a.lostT + dt : 0;
      if (d.speed > 0 && (far > 24 || a.lostT > 1.5)) Recall(a);
      if (d.speed > 0) foreach (var o in allies) if (o != a) { var gap = a.pos - o.pos; double min = a.r + o.r + 0.25, l = gap.Length; if (l < min) level.Move(ref a.pos, (l > 0.001 ? gap.Unit : V.At(a.key)) * ((min - l) / 2), a.r); }
      var place = p.pos + V.At(pack.IndexOf(a) * 2 * Math.PI / Math.Max(1, pack.Count)) * (1.5 + a.r); bool free = level.Fits(place, a.r);
      var e = Nearest(a.pos, 11); var goal = e?.pos ?? (free ? place : p.pos); double dist = a.pos.To(goal), stop = e == null ? !free ? 2.2 : walked ? 0.25 : 0.8 : d.breath != null ? d.breath.range - 1.5 : d.ranged > 0 ? d.ranged : e.r + 0.9, dmg = stats.atk * d.dmg * a.power; var dir = (goal - a.pos).Unit;
      if (e != null && d.bite != null && a.biteCd <= 0 && dist < e.r + 1.6) { a.biteCd = d.bite.cd; a.cd = Math.Max(a.cd, 0.5); a.Swing("attack", 0.2); a.Face(dir); Hit(e, dmg * d.bite.mult, new AbilityEffect { stun = d.bite.stun, poison = d.bite.poison }, a.pos, true); }
      else if (dist > stop) { if (d.speed <= 0) continue; var way = !level.CanWalk(a.pos, goal, a.r) ? level.FlowDir(a.pos, a.r) ?? dir : dir; level.Move(ref a.pos, way * (d.speed * dt), a.r); a.Face(way); a.moving = true; }
      else if (e != null && a.cd <= 0) {
        a.Face(dir); a.Swing("attack", 0.2);
        if (d.breath != null) { a.cd = d.breath.cd; show(new Cue { kind = "arc", a = a.pos, b = dir, r = d.breath.range, w = d.breath.arc, color = 0xff7a1a, time = 0.5, style = "fire" }); Sound("fire_breath", a.pos); foreach (var f in foes.ToList()) { var to = f.pos - a.pos; if (!f.asleep && to.Length <= d.breath.range + f.r && (to.Length < 0.5 || Math.Acos(Rules.Clamp(to.Unit.Dot(dir), -1, 1)) <= d.breath.arc * Math.PI / 360)) Hit(f, dmg, new AbilityEffect { poison = d.breath.burn }, a.pos, true); } }
        else if (d.ranged > 0) { a.cd = d.shootCd; Shoot(new Shot { mine = true, ally = true, pos = a.pos, dir = dir, speed = 14, left = d.ranged + 4, dmg = dmg, r = 0.25, color = Col(d.color), fx = new AbilityEffect { slow = d.shot?.slow ?? 0, poison = d.shot?.poison ?? 0 } }); }
        else {
          a.cd = d.atkCd > 0 ? d.atkCd : 0.7; var at = e.pos; Hit(e, dmg, new AbilityEffect(), a.pos, true); if (d.id == "wolf") Mark(e);
          if (d.cleave != null) foreach (var f in foes.Where(f => f != e && !f.asleep && f.pos.To(at) < d.cleave.radius).OrderBy(f => f.pos.To(at)).Take((int)d.cleave.n).ToList()) Hit(f, dmg, new AbilityEffect(), a.pos, true);
        }
      }
    }
  }
}
