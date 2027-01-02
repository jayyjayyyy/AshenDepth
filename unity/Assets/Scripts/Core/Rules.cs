using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

// The game's rules, with no Unity in them, so they can be tested anywhere (see unity/Tests).
// Ported from src/game/rng.js, progression.js, runmods.js, streak.js and src/data/items.js.

// Same numbers as the web version for the same seed.
public class Rng {
  int s;
  public Rng(double seed) { s = (int)(uint)(long)seed; if (s == 0) s = 1; }
  public double Next() {
    unchecked {
      s += 0x6d2b79f5;
      uint t = (uint)((s ^ (int)((uint)s >> 15)) * (1 | s));
      t = (t + (uint)((int)(t ^ (t >> 7)) * (int)(61 | t))) ^ t;
      return (t ^ (t >> 14)) / 4294967296.0;
    }
  }
  public int Int(int a, int b) => a + (int)Math.Floor(Next() * (b - a + 1));
  public double Range(double a, double b) => a + Next() * (b - a);
  public T Pick<T>(IReadOnlyList<T> list) => list[(int)(Next() * list.Count)];
  public List<T> Shuffle<T>(List<T> a) { for (int i = a.Count - 1; i > 0; i--) { int j = (int)(Next() * (i + 1)); (a[i], a[j]) = (a[j], a[i]); } return a; }
}

public class Item {
  public string id, slot, rarity, name, type, summon, set, sig;
  public Dictionary<string, double> stats = new(), baseStats;
  public double value, price; public int floor, plus; public bool mythic; public string attuned; // attuned: the hero this mythic leans toward
  [IgnoreDataMember] public string Title => plus > 0 ? $"{name} +{plus}" : name;
}

public class RunStats { public double time, dmgDealt, dmgTaken, biggestHit, gold, embers; public int kills, minis, bosses, shrines, trials, potions, bestStreak; public string killer; public bool demonSlain; }
public class Lost { public int floor; public double amount; } // embers dropped where you died
public class Timed { public string id; public int until; }

public class Hero {
  public string classId, difficulty = "normal", mode; // mode: null, "daily" or "rush" (never saved)
  public int level = 1, skillPoints, floor = 1, kills, ascension, bossKills, lostSouls, hpPotions, mpPotions = 1;
  public double xp, hp, mp, gold, embers;
  public Dictionary<string, int> ranks = new(), souls = new(), boons = new();
  public List<string> slots = new(), unlocked = new(), cards = new(), relics = new(), pacts = new(), rules = new();
  public List<Item> bag = new();
  public Dictionary<string, Item> worn = new();
  public Timed kindle, triumph; public Lost lost;
  public RunStats run = new();
  [IgnoreDataMember] public ClassDef Class => Data.Classes[classId];
  [IgnoreDataMember] public Difficulty Diff => Data.Difficulties[difficulty];
  public Item Worn(string slot) => worn.TryGetValue(slot, out var i) ? i : null;
  public bool Has(string relic) => relics.Contains(relic);
}

public class Stats {
  public double hp, mp, atk, def, crit, speed, lifesteal, cdr, goldMul = 1;
  public Dictionary<string, double> mods, talents = new();
  public double Talent(string k) => talents.TryGetValue(k, out var v) ? v : 0;
  public double this[string k] {
    get => k switch { "hp" => hp, "mp" => mp, "atk" => atk, "def" => def, "crit" => crit, "speed" => speed, "lifesteal" => lifesteal, _ => cdr };
    set { switch (k) { case "hp": hp = value; break; case "mp": mp = value; break; case "atk": atk = value; break; case "def": def = value; break; case "crit": crit = value; break; case "speed": speed = value; break; case "lifesteal": lifesteal = value; break; default: cdr = value; break; } }
  }
}

public static class Rules {
  public const int BagSize = 30, MaxUpgrade = 10, AscendAt = 5, LegendaryCost = 3, LostPerSoul = 3, MaxBoons = 3, GoalFloor = 25;
  public static readonly string[] Slots = { "weapon", "armor", "accessory" };
  static readonly Dictionary<string, double> None = new();
  public static double Round(double v) => Math.Floor(v + 0.5);
  static double Get(this Dictionary<string, double> d, string k, double or = 0) => d != null && d.TryGetValue(k, out var v) ? v : or;
  static bool IsMul(string k) => k.EndsWith("Mul") || k == "dmgTaken" || k == "mpCost";

  // ---------- heroes ----------
  public static Hero NewHero(string classId, string difficulty = "normal", int ascension = 0) {
    var h = new Hero { classId = classId, difficulty = difficulty, ascension = ascension, slots = Data.Classes[classId].abilities.ToList() };
    h.hpPotions = Ascension(h).Get("noStartPotions") > 0 ? 0 : (int)h.Diff.startPotions;
    var s = Compute(h); h.hp = s.hp; h.mp = s.mp;
    return h;
  }

  // Multipliers multiply, everything else adds. Absent keys read as 1 (multipliers) or 0.
  public static Dictionary<string, double> Mods(Hero h) {
    var o = new Dictionary<string, double> { ["hpMul"] = 1, ["mpMul"] = 1, ["atkMul"] = 1, ["defMul"] = 1, ["speedMul"] = 1, ["crit"] = 0, ["emberMul"] = 1, ["goldMul"] = 1, ["potionMul"] = 1, ["dmgTaken"] = 1, ["cdMul"] = 1, ["mpCost"] = 1, ["drain"] = 0, ["reflect"] = 0, ["critBonus"] = 0, ["noRegen"] = 0 };
    var sources = h.pacts.Select(p => Data.Shrines[p].mods).Concat(h.relics.Select(r => Data.Relics[r].mods)).Concat(h.rules.Select(r => Data.Rules[r].mods));
    foreach (var set in Data.Sets.Values) { int n = SetCount(h, set.id); if (n >= 2) sources = sources.Append(set.two.mods); if (n >= 3) sources = sources.Append(set.three.mods); }
    foreach (var m in sources) if (m != null) foreach (var (k, v) in m) o[k] = IsMul(k) ? o[k] * v : o[k] + v;
    return o;
  }
  public static int SetCount(Hero h, string set) => h.worn.Values.Count(i => i?.set == set);

  public static Stats Compute(Hero h, IEnumerable<Dictionary<string, double>> buffs = null) {
    var c = h.Class; int L = Math.Max(0, h.level - 1);
    var s = new Stats { hp = c.@base["hp"] + 9 * L, mp = c.@base["mp"] + 5 * L, atk = c.@base["atk"] + 1.4 * L, def = c.@base["def"] + 0.6 * L, crit = c.@base["crit"], speed = c.@base["speed"] };
    double atkPct = 0, atkMul = 1, hpMul = 1, defMul = 1, mpMul = 1;
    foreach (var n in c.tree) {
      if (!h.ranks.TryGetValue(n.id, out int r) || r == 0) continue;
      foreach (var (k, v) in n.stats) s[k] += v * r;
      atkPct += n.atkPct * r;
      if (n.talent != null) s.talents[n.talent.key] = s.Talent(n.talent.key) + n.talent.value * r;
    }
    foreach (var it in h.worn.Values) if (it != null) foreach (var (k, v) in it.stats) s[k] += v;
    s.atk *= 1 + atkPct / 100;
    var all = (buffs ?? Enumerable.Empty<Dictionary<string, double>>()).Concat(SoulBuffs(h));
    if (Burning(h) is { } fire) all = all.Append(Data.Kindlings[fire.id].mods);
    foreach (var m in all) {
      foreach (var k in new[] { "crit", "def", "speed", "lifesteal", "cdr" }) s[k] += m.Get(k);
      atkMul *= m.Get("atkMul", 1); hpMul *= m.Get("hpMul", 1); defMul *= m.Get("defMul", 1); mpMul *= m.Get("mpMul", 1); s.goldMul *= m.Get("goldMul", 1);
    }
    var mods = s.mods = Mods(h);
    s.atk *= atkMul * mods["atkMul"]; s.hp *= hpMul * mods["hpMul"]; s.def *= defMul * mods["defMul"]; s.mp *= mpMul * mods["mpMul"]; s.speed *= mods["speedMul"]; s.crit += mods["crit"];
    s.crit = Clamp(s.crit, 0, 80); s.lifesteal = Clamp(s.lifesteal, 0, 15); s.cdr = Clamp(s.cdr, 0, 40);
    s.speed = Clamp(s.speed, c.@base["speed"] * 0.6, c.@base["speed"] + 4.5);
    s.hp = Round(Math.Max(30, s.hp)); s.mp = Round(Math.Max(10, s.mp)); s.def = Math.Max(-15, s.def); s.atk = Math.Max(3, s.atk);
    return s;
  }
  public static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));

  public static double XpToNext(int level) => Round(55 * Math.Pow(level, 1.6));
  // cap: the floor you're on. XP past it is kept for later.
  public static int GainXp(Hero h, double amount, int cap) {
    h.xp += amount; int up = 0;
    while (h.level < cap && h.xp >= XpToNext(h.level)) { h.xp -= XpToNext(h.level); h.level++; h.skillPoints++; up++; }
    if (up > 0) { var s = Compute(h); double heal = h.Diff.levelUpHeal * Ascension(h)["healMul"]; h.hp = Math.Min(s.hp, h.hp + s.hp * heal); h.mp = Math.Min(s.mp, h.mp + s.mp * heal); }
    return up;
  }

  // Damage and cooldown multipliers from the "Empowered" skill-tree nodes.
  public static (double dmg, double cd) Power(Hero h, string ability) {
    int r = h.Class.tree.Where(n => n.upgrade == ability).Sum(n => h.ranks.TryGetValue(n.id, out int v) ? v : 0);
    return (1 + 0.3 * r, Math.Pow(0.88, r));
  }
  static int Rank(Hero h, string id) => h.ranks.TryGetValue(id, out int v) ? v : 0;
  // Null when it can be learned, otherwise why not.
  public static string WhyNot(Hero h, ClassDefTree n) {
    if (Rank(h, n.id) >= n.maxRank) return "Maxed";
    if (n.legendary && !h.Class.tree.Any(x => x.tier == 5 && Rank(h, x.id) > 0)) return "Learn any Mastery first";
    if (!n.legendary && n.tier > 1 && Rank(h, $"{n.branch}-{n.tier - 1}") == 0) return "Learn the one before it first";
    return h.skillPoints < Math.Max(1, n.cost) ? "No skill points" : null;
  }
  public static bool Learn(Hero h, string nodeId) {
    var n = h.Class.tree.First(x => x.id == nodeId);
    if (WhyNot(h, n) != null) return false;
    Keep(h, () => {
      h.ranks[nodeId] = Rank(h, nodeId) + 1; h.skillPoints -= (int)Math.Max(1, n.cost);
      foreach (var a in new[] { n.unlock, n.unlock2 }) if (a != null && !h.unlocked.Contains(a)) h.unlocked.Add(a);
      if (n.card != null && !h.cards.Contains(n.card)) h.cards.Add(n.card);
    });
    return true;
  }
  // Runs a change that can move max health and MP, and moves current health and MP with them.
  static void Keep(Hero h, Action change) {
    var a = Compute(h); change(); var b = Compute(h);
    h.hp = Clamp(h.hp + b.hp - a.hp, 1, b.hp); h.mp = Clamp(h.mp + b.mp - a.mp, 0, b.mp);
  }
  public static string Legendary(Hero h) => h.unlocked.Contains(h.Class.legendary) ? h.Class.legendary : null;
  public static List<string> Available(Hero h) => h.Class.abilities.Concat(h.unlocked.Where(a => a != h.Class.legendary)).ToList();
  public static void EquipAbility(Hero h, int slot, string id) {
    if (!Available(h).Contains(id)) return;
    int other = h.slots.IndexOf(id);
    if (other >= 0) h.slots[other] = h.slots[slot];
    h.slots[slot] = id;
  }
  public static bool CanEquip(string classId, Item it) => it.type == null || (it.slot == "weapon" ? Data.Classes[classId].weapons : Data.Classes[classId].armors).Contains(it.type);
  public static bool Equip(Hero h, Item it) {
    if (!h.bag.Contains(it) || !CanEquip(h.classId, it)) return false;
    Keep(h, () => { h.bag.Remove(it); if (h.Worn(it.slot) is { } old) h.bag.Add(old); h.worn[it.slot] = it; });
    return true;
  }

  // ---------- run rules ----------
  public static Dictionary<string, double> Ascension(Hero h) {
    var o = new Dictionary<string, double> { ["enemyRegen"] = 0, ["bossHp"] = 1, ["enemySpeed"] = 1, ["tradePrice"] = 1, ["enrageAt"] = 0, ["noStartPotions"] = 0, ["extraGuards"] = 0, ["dmgTaken"] = 1, ["healMul"] = 1, ["enemyHp"] = 1, ["enemyAtk"] = 1 };
    foreach (var m in Data.Ascensions.Take(h.ascension).Select(a => a.mods).Concat(h.rules.Select(r => Data.Rules[r].foes)))
      if (m != null) foreach (var (k, v) in m) o[k] = k is "enemyRegen" or "enrageAt" or "extraGuards" or "noStartPotions" ? Math.Max(o[k], v) : o[k] * v;
    return o;
  }
  public static string RollCurse(double seed, int floor, bool rest) => rest || floor <= 1 ? null : new Rng(seed + floor * 53 + 7).Pick(Data.Curses.Keys.ToList());
  public static string RollTheme(double seed, int floor, bool rest) {
    if (rest || floor <= 2) return null;
    var r = new Rng(seed + floor * 97 + 19);
    return r.Next() < 0.5 ? r.Pick(Data.Themes.Keys.ToList()) : null;
  }
  public static double DailySeed(string key) { unchecked { uint h = 2166136261; foreach (char c in "ashen-daily:" + key) h = (h ^ c) * 16777619; return h % 1000000000; } }
  public static int Score(int floor, int bosses, int kills) => Math.Max(0, floor - 1) * 1000 + bosses * 400 + kills * 5;
  public static List<string> RelicChoices(Hero h, Rng r) => r.Shuffle(Data.Relics.Keys.Where(k => !h.Has(k)).ToList()).Take(3).ToList();

  public static double KindleCost(int floor) => Round(40 + floor * 14);
  public static Timed Burning(Hero h) => h.kindle != null && h.floor < h.kindle.until ? h.kindle : null;
  public static bool Kindle(Hero h, string id) {
    double cost = KindleCost(h.floor);
    if (h.embers < cost) return false;
    h.embers -= cost; Keep(h, () => h.kindle = new Timed { id = id, until = h.floor + 5 });
    return true;
  }

  static Dictionary<string, double> BoonMods(string boss, int n) => Data.Boons[boss].mods.ToDictionary(m => m.Key, m => IsMul(m.Key) ? 1 + (m.Value - 1) * n : m.Value * n);
  static IEnumerable<Dictionary<string, double>> SoulBuffs(Hero h) {
    foreach (var (id, n) in h.boons) yield return BoonMods(id, n);
    if (h.triumph != null && h.floor < h.triumph.until) yield return BoonMods(h.triumph.id, 3);
  }
  static void Tally(this Dictionary<string, int> d, string k, int n) { d[k] = (d.TryGetValue(k, out int v) ? v : 0) + n; if (d[k] <= 0) d.Remove(k); }
  public static void AddSoul(Hero h, string boss) => h.souls.Tally(boss, 1);
  public static bool Absorb(Hero h, string boss) {
    if (!h.souls.ContainsKey(boss) || (h.boons.TryGetValue(boss, out int n) && n >= MaxBoons)) return false;
    Keep(h, () => { h.boons.Tally(boss, 1); h.souls.Tally(boss, -1); });
    return true;
  }
  public static double SoulForgeCost(int floor) => Round(60 + floor * 10);
  public static Item ForgeSoul(Hero h, string boss, Rng r) {
    double cost = SoulForgeCost(h.floor);
    if (!h.souls.ContainsKey(boss) || h.embers < cost || h.bag.Count >= BagSize) return null;
    var it = MakeItem(r, "weapon", "legendary", h.floor, h.classId);
    it.name = $"{Data.SoulWeapons[boss].title} {Data.GearTypes[it.type]}"; it.summon = null; it.sig = boss; it.value = Round(it.value * 1.5);
    h.souls.Tally(boss, -1); h.embers -= cost; h.bag.Add(it);
    return it;
  }
  public static int SoulsInside(Item it) => it.rarity != "legendary" ? 0 : 1 + (it.plus >= 3 ? 1 : 0) + (it.sig != null ? 1 : 0);

  // ---------- gear ----------
  static readonly Dictionary<string, string[]> Leans = new() { ["weapon"] = new[] { "atk", "crit", "atk", "speed", "mp" }, ["armor"] = new[] { "def", "hp", "def", "hp", "speed" }, ["accessory"] = new[] { "crit", "mp", "hp", "speed", "atk", "def" } };
  static readonly Dictionary<string, (double at, double grow)> Roll = new() { ["atk"] = (2.2, 0.55), ["def"] = (2, 0.5), ["hp"] = (14, 4), ["mp"] = (12, 3), ["crit"] = (2.5, 0.4), ["speed"] = (0.25, 0.04) };
  static readonly Dictionary<string, (double at, double grow)> Drawback = new() { ["atk"] = (2, 0.4), ["def"] = (3, 0.3), ["hp"] = (18, 4), ["mp"] = (15, 2), ["crit"] = (4, 0.2), ["speed"] = (0.35, 0.02) };
  static readonly Dictionary<string, string[]> Prefix = new() {
    ["weapon"] = new[] { "Rusted", "Tempered", "Ashen", "Runed", "Gravebound", "Ember", "Moonlit", "Vengeful" }, ["armor"] = new[] { "Patched", "Riveted", "Ashen", "Warded", "Bonecarved", "Cinder", "Hallowed", "Obsidian" }, ["accessory"] = new[] { "Cracked", "Polished", "Ashen", "Whispering", "Blood", "Starlit", "Kingslayer's", "Ember" } };
  static readonly string[] Trinkets = { "Ring", "Amulet", "Charm", "Talisman", "Band", "Sigil" }, Mythics = { "Chaosbringer", "Fate's Coinflip", "The Madcap Relic", "Worldsplitter", "Gambler's Ruin" };
  static readonly Dictionary<string, string[]> Legends = new() {
    ["weapon"] = new[] { "Dawnbreaker", "Oathkeeper", "The Last Ember", "Widowmaker", "Soulreaver" }, ["armor"] = new[] { "Aegis of the Fallen King", "Dragonhide of Vael", "Ironheart Bulwark", "Shroud of Ash" }, ["accessory"] = new[] { "Eye of the Abyss", "Crown Shard", "Heart of the Depths", "Phoenix Feather" } };
  static readonly string[] Tiers = { "common", "rare", "epic", "legendary" };
  static double Tidy(string stat, double v) => stat == "speed" ? Round(v * 100) / 100 : stat == "crit" ? Round(v * 10) / 10 : Round(v);
  static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 10);

  // Weapons and armor mostly raise the main stat of the class they're for; accessories raise anything, by less.
  public static Item MakeItem(Rng r, string slot, string rarity, int floor, string classId) {
    var R = Data.Rarities[rarity]; var pool = Leans[slot]; var c = Data.Classes[classId];
    string main = slot == "accessory" ? null : c.main;
    var picks = main == null || main == pool[0] ? new List<string> { pool[0] } : new List<string> { main, pool[0] };
    while (picks.Count < R.stats) { var s = r.Pick(pool); if (!picks.Contains(s) || picks.Count >= pool.Distinct().Count()) picks.Add(s); }
    var it = new Item { id = NewId(), slot = slot, rarity = rarity, floor = floor };
    foreach (var s in picks) {
      double power = slot == "accessory" ? 0.7 : s == main ? 1.25 : 0.6;
      it.stats[s] = Tidy(s, it.stats.Get(s) + (Roll[s].at + Roll[s].grow * floor) * R.power * power * (0.85 + r.Next() * 0.3));
    }
    if (slot != "accessory") it.type = r.Pick(slot == "weapon" ? c.weapons : c.armors);
    it.name = rarity == "legendary" ? r.Pick(Legends[slot]) : $"{r.Pick(Prefix[slot])} {(it.type != null ? Data.GearTypes[it.type] : r.Pick(Trinkets))}";
    it.value = Round((18 + floor * 7) * R.price);
    if (rarity == "epic" && r.Next() < 0.04) { it.summon = r.Pick(Summons(true)); it.value = Round(it.value * 2); }
    else if (r.Next() < 0.2) { it.summon = r.Pick(Summons(false)); it.value = Round(it.value * 1.3); }
    if (r.Next() < (rarity switch { "rare" => 0.06, "epic" => 0.18, "legendary" => 0.25, _ => 0 })) {
      var set = Data.Sets[it.set = r.Pick(Data.Sets.Keys.ToList())];
      it.name = it.type != null ? $"{set.owner} {Data.GearTypes[it.type]}" : set.accessory;
      it.value = Round(it.value * 1.25);
    }
    return it;
  }
  static List<string> Summons(bool legendary) => Data.Summons.Values.Where(s => s.legendary == legendary).Select(s => s.id).ToList();

  // Odds (common, rare, epic, legendary) on floor 1 and from floor 25 down; floors between blend the two.
  static readonly Dictionary<string, (double[] top, double[] deep)> Loot = new() {
    ["mob"] = (new[] { 70, 26, 3.625, 0.375 }, new double[] { 22, 44, 28, 6 }), ["chest"] = (new double[] { 15, 60, 22, 3 }, new double[] { 0, 22, 57, 21 }),
    ["mini"] = (new[] { 0, 75, 22.75, 2.25 }, new[] { 0, 25, 57.75, 17.25 }), ["boss"] = (new[] { 0, 50, 42.5, 7.5 }, new double[] { 0, 8, 62, 30 }) };
  public static double[] Odds(int floor, string source) {
    var (a, b) = Loot[source]; double k = Clamp((floor - 1) / 24.0, 0, 1);
    var o = a.Select((v, i) => v + (b[i] - v) * k).ToArray();
    double leg = o[3] * 0.5, epic = o[2] * 0.75; // legendary halved and epic cut by a quarter, both to rare
    return new[] { o[0], o[1] + o[3] - leg + o[2] - epic, epic, leg };
  }
  public static Item MakeLoot(Rng r, int floor, string source, string classId) {
    var odds = Odds(floor, source); double roll = r.Next() * odds.Sum(); int t = 0;
    while (t < 3 && (roll -= odds[t]) > 0) t++;
    var it = MakeItem(r, r.Pick(Slots), Tiers[t], floor, classId);
    if (floor >= 4 && t > 0 && r.Next() < Math.Min(0.45, (floor - 3) * 0.03 + (source == "mob" ? 0 : 0.1)))
      for (int n = 1 + (int)(r.Next() * Math.Min(5, 1 + floor / 6)); n > 0; n--) Upgrade(it);
    return it;
  }
  const double LootRate = 0.97;
  public static double MobDropChance(int floor) => Math.Min(0.16, 0.05 + floor * 0.004) * LootRate * 0.85 * 0.75;
  public static string BonusRarity(Rng r, string source, int floor) {
    double full = (source switch { "boss" => Math.Min(0.12, 0.03 + floor * 0.003), "golden" => 0.05, _ => 0.08 }) * LootRate, roll = r.Next();
    return roll < full * 0.75 ? "mythic" : roll < full ? "epic" : null;
  }
  public static List<Item> TraderStock(Rng r, int floor, string classId) => Enumerable.Range(0, 6).Select(i => {
    double q = r.Next();
    var it = MakeItem(r, i < 2 ? Slots[i] : r.Pick(Slots), q < 0.005 ? "legendary" : q < 0.03 ? "epic" : q < 0.45 ? "rare" : "common", floor, classId);
    it.price = Round(it.value * 1.6); return it;
  }).ToList();
  public static List<Item> ShadyStock(Rng r, int floor, string classId) => new[] { "weapon", "armor", "accessory", "weapon" }.Select(slot => {
    var it = MakeItem(r, slot, r.Next() < 0.2625 ? "legendary" : "epic", floor, classId); it.price = Round(it.value * 2.2); return it;
  }).ToList();
  public static double SellPrice(Item it) => it.mythic ? Round(300 + it.floor * 40) : Math.Max(1, Round(it.value * 0.4)); // mythics sell for embers

  public static Item MakeMythic(Rng r, int floor, string attuned = null) => RollMythic(new Item { id = NewId(), slot = "weapon", rarity = "mythic", mythic = true, attuned = attuned, name = (attuned != null ? "Attuned " : "") + r.Pick(Mythics) }, r, floor);
  // Wild stats: attack and two others soar, two sink. They change every floor down.
  // An attuned one raises everything its hero leans on and lowers only one thing, a little.
  public static Item RollMythic(Item it, Rng r, int floor) {
    if (it.attuned != null) {
      var up = Data.Classes[it.attuned].strengths.Prepend("atk").ToList(); it.stats = new(); it.floor = Math.Max(it.floor, floor);
      for (int i = 0; i < up.Count; i++) it.stats[up[i]] = Tidy(up[i], (Roll[up[i]].at + Roll[up[i]].grow * floor) * 4 * (i == 1 ? 1.25 : 1) * (1 + r.Next() * 0.8));
      var low = r.Pick(new[] { "def", "hp", "mp", "crit", "speed" }.Where(x => !up.Contains(x)).ToList()); it.stats[low] = -Tidy(low, (Drawback[low].at + Drawback[low].grow * floor) * (0.4 + r.Next() * 0.4)); return it;
    }
    var k = r.Shuffle(new List<string> { "def", "hp", "mp", "crit", "speed" }); k.Insert(0, "atk");
    it.stats = new(); it.floor = Math.Max(it.floor, floor);
    foreach (var s in k.Take(3)) it.stats[s] = Tidy(s, (Roll[s].at + Roll[s].grow * floor) * 4 * (0.7 + r.Next() * 1.5));
    foreach (var s in k.Skip(3).Take(2)) it.stats[s] = -Tidy(s, (Drawback[s].at + Drawback[s].grow * floor) * (0.7 + r.Next() * 0.8));
    return it;
  }

  // Reforging: +8% of the original stats a level. It can fail, more often the higher the item is.
  static double Tier(string rarity) => rarity switch { "common" => 1, "rare" => 1.4, "epic" => 2, _ => 3 };
  public static double FailChance(Item it) => Math.Min(0.45, 0.05 + 0.04 * it.plus);
  public static double UpgradeCost(Item it) => it.mythic || it.plus >= MaxUpgrade ? 0 : Round((25 + it.floor * 4) * Tier(it.rarity) * Math.Pow(it.plus + 1, 1.5));
  public static Dictionary<string, double> UpgradedStats(Item it, int plus) => (it.baseStats ?? it.stats).ToDictionary(s => s.Key, s => Tidy(s.Key, s.Value * (1 + 0.08 * plus)));
  public static void Upgrade(Item it) { it.baseStats ??= new(it.stats); it.stats = UpgradedStats(it, ++it.plus); it.value = Round(it.value * 1.1); }
  public static string NextTier(Item it) { int i = Array.IndexOf(Tiers, it.rarity); return i >= 0 && i < 3 ? Tiers[i + 1] : null; }
  public static bool CanAscend(Item it) => it.sig == null && NextTier(it) != null && it.plus >= AscendAt;
  public static double AscendCost(Item it) => Round((25 + it.floor * 4) * Tier(NextTier(it)) * 14);
  public static Dictionary<string, double> AscendedStats(Item it) {
    double to = Data.Rarities[NextTier(it)].power, k = to / Data.Rarities[it.rarity].power;
    var o = it.stats.ToDictionary(s => s.Key, s => Tidy(s.Key, s.Value * k));
    var extra = Leans[it.slot].Concat(new[] { "hp", "def", "crit", "mp", "atk", "speed" }).FirstOrDefault(s => !o.ContainsKey(s));
    if (extra != null) o[extra] = Tidy(extra, (Roll[extra].at + Roll[extra].grow * it.floor) * to);
    return o;
  }
  static void Ascend(Item it) {
    var next = NextTier(it); it.stats = AscendedStats(it); it.baseStats = new(it.stats); it.plus = 0;
    it.value = Round(it.value * Data.Rarities[next].price / Data.Rarities[it.rarity].price); it.rarity = next;
  }
  // Pays for one try at reforging (or ascending). A failed try gives back 30%. Null if it can't be paid for.
  public static bool? TryForge(Hero h, Item it, bool ascend, Rng r) {
    double cost = ascend ? CanAscend(it) ? AscendCost(it) : 0 : UpgradeCost(it);
    if (cost == 0 || h.embers < cost) return null;
    h.embers -= cost;
    if (r.Next() < FailChance(it)) { h.embers += Round(cost * 0.3); return false; }
    Keep(h, () => { if (ascend) Ascend(it); else Upgrade(it); });
    return true;
  }

  static readonly Dictionary<string, string> Short = new() { ["atk"] = "ATK", ["def"] = "DEF", ["hp"] = "HP", ["mp"] = "MP", ["crit"] = "CRIT", ["speed"] = "SPD" };
  public static string StatText(Dictionary<string, double> stats) => string.Join(" · ", stats.Select(s => $"{(s.Value < 0 ? "−" : "+")}{Math.Abs(s.Value):0.##}{(s.Key == "crit" ? "%" : "")} {Short[s.Key]}"));

  // ---------- enemies ----------
  public static (double hp, double atk, double xp, double gold) Scale(int floor) { double f = floor - 1; return (1 + 0.28 * f + 0.016 * f * f, 1 + 0.17 * f + 0.008 * f * f, 1 + 0.15 * f, 1 + 0.2 * f); }
  public static string PickMob(Rng r, int floor) {
    var pool = Data.Mobs.Values.Where(m => m.minFloor <= floor).ToList(); double roll = r.Next() * pool.Sum(m => m.weight);
    foreach (var m in pool) if ((roll -= m.weight) <= 0) return m.id;
    return pool[0].id;
  }
  public static string BossFor(int floor) => Data.BossOrder[(floor - 1 - floor / 5) % Data.BossOrder.Length];
  public static double StreakMul(int n) => n >= 35 ? 2.5 : n >= 20 ? 2 : n >= 10 ? 1.5 : n >= 5 ? 1.25 : 1;
}
