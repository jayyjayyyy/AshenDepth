using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

// Every full-screen menu. Each one is a method that draws itself again after you tap something.
public class Menus : VisualElement {
  readonly Boot boot; string tab = "Skills", shop = "Buy", hero = "samurai", mode, screen; int ascension; readonly HashSet<string> rules = new(); Item picked; Action back; string beast, book = "Beasts"; float opened; public float closed; string[] tabs; string tabOn; Action<string> pick;
  Game G => boot.game; Hero H => boot.game.hero; public bool Open => childCount > 0;
  public Menus(Boot boot) {
    this.boot = boot; AddToClassList("fill"); pickingMode = PickingMode.Ignore; focusable = true;
    RegisterCallback<NavigationCancelEvent>(e => { e.StopPropagation(); if (Time.unscaledTime - opened > 0.2f) back?.Invoke(); }); // Escape, Android's Back or B, but not the press that opened the menu
    RegisterCallback<FocusInEvent>(e => { if (Hud.PadHere && e.target is Button b) this.Q<ScrollView>()?.ScrollTo(b); });
  }
  // Controllers: Unity moves between the buttons itself. This starts it off, and adds tabs and scrolling.
  public void Pad() {
    if (!Hud.PadHere) return;
    if (!(panel.focusController.focusedElement is Button)) { var all = this.Query<Button>().Where(b => b.enabledInHierarchy).ToList(); (all.ElementAtOrDefault(lastPick) ?? all.FirstOrDefault(b => b.ClassListContains("main")) ?? all.FirstOrDefault())?.Focus(); lastPick = -1; }
    int turn = (Hud.PadHit(5) ? 1 : 0) - (Hud.PadHit(4) ? 1 : 0); if (turn != 0 && tabs != null) { pick(tabs[(Array.FindIndex(tabs, t => t.Split(' ')[0] == tabOn) + turn + tabs.Length) % tabs.Length]); return; }
    float y = Input.GetAxisRaw("PadRY"); if (Mathf.Abs(y) > 0.2f && this.Q<ScrollView>() is { } list) list.scrollOffset += new Vector2(0, y * 900 * Time.unscaledDeltaTime);
  }
  int lastPick = -1;
  public void Close() { Clear(); closed = Time.unscaledTime; back = null; screen = null; if (G != null) parent?.Q<Hud>()?.Focus(); }

  // ---------- pieces ----------
  static T With<T>(T e, string css) where T : VisualElement { foreach (var c in css.Split(' ')) if (c != "") e.AddToClassList(c); return e; }
  static Label Text(VisualElement to, string text, string css = "text") { var l = With(new Label(text), css); to.Add(l); return l; }
  static VisualElement Box(VisualElement to, string css) { var e = With(new VisualElement(), css); to.Add(e); return e; }
  Button Btn(VisualElement to, string text, Action act, string css = "", bool on = true) { var b = With(new Button(() => { boot.sounds.Play("chime"); act(); }) { text = text }, "btn " + css); b.SetEnabled(on); to.Add(b); return b; }
  Button Card(VisualElement to, string icon, string name, string text, Action act, bool on = true, bool sel = false, Color? tone = null) {
    var b = With(new Button(() => act?.Invoke()), "card" + (sel ? " on" : "")); b.SetEnabled(on); to.Add(b); var row = Box(b, "row"); if (icon != null) Hud.Pic(Box(row, "icon"), icon);
    var col = Box(row, "grow"); var n = Text(col, name, "name"); if (tone is { } t) n.style.color = t; if (!string.IsNullOrEmpty(text)) Text(col, text, "dim"); return b;
  }
  // A panel with a title bar. Drawing the same screen again keeps your place in the list.
  VisualElement Panel(string id, string title, Action close, string css = "", Action<VisualElement> head = null) {
    float at = screen == id && this.Q<ScrollView>() is { } old ? old.scrollOffset.y : 0; lastPick = screen == id && this.panel?.focusController.focusedElement is Button on ? this.Query<Button>().Where(b => b.enabledInHierarchy).ToList().IndexOf(on) : -1; if (!Open) opened = Time.unscaledTime; tabs = null; Clear(); G?.Refresh(); if (G != null) parent.Q<Hud>().LetGo(); screen = id; back = close;
    var panel = Box(With(Box(this, "fill"), "shade"), "panel " + css); var bar = Box(panel, "head"); Text(bar, title, "title"); var mid = Box(bar, "row grow wrap"); head?.Invoke(mid); if (close != null) Btn(bar, "Close", close);
    var body = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }; With(body, "grow"); panel.Add(body); if (at > 0) body.schedule.Execute(() => body.scrollOffset = new Vector2(0, at)).StartingIn(20); Focus(); return body.contentContainer;
  }
  void Tabs(VisualElement to, string[] names, string on, Action<string> choose) { tabs = names; tabOn = on; pick = choose; foreach (var n in names) Btn(to, n, () => choose(n), n.Split(' ')[0] == on ? "on" : ""); }
  void Ask(string question, string no, Action stay, string yes, Action go) { var p = Panel("ask", "Are you sure?", stay, "slim"); Text(p, question); var r = Box(p, "row wrap"); Btn(r, no, stay, "main"); Btn(r, yes, go); }
  static Color Tone(Item it) => ColorUtility.TryParseHtmlString(Data.Rarities[it.rarity].color, out var c) ? c : Color.white;
  static string Name(Perk p) => p.name ?? p.title;

  // ---------- title ----------
  public void Title() {
    boot.Leave(); Clear(); screen = "title"; back = null; var page = Box(this, "fill"); Hud.Pic(page, "title"); page.style.backgroundColor = new Color(.05f, .04f, .04f); page.style.justifyContent = Justify.Center; page.style.paddingLeft = 60;
    Text(page, "Ashen Depths", "logo"); var run = Saves.Floor ?? Saves.Bonfire; var list = Box(page, "wrap"); list.style.width = 660;
    Button Big(string text, Action act, string css = "") { var b = Btn(list, text, act, css); b.style.width = 300; return b; }
    if (run != null) Big($"Continue\n{run.Class.name}, level {run.level}, floor {run.floor}", () => boot.Play(run), "main");
    Big("New game", () => Choose(null), run == null ? "main" : ""); Big($"Boss Rush\nBest: {Saves.Count("score rush"):0}", () => Choose("rush")); Big($"Daily Dungeon\nBest: {Saves.Count("score daily"):0}", () => Choose("daily"));
    Big("Codex", () => Codex(Title)); Big("Settings", () => Settings(Title)); Big("How to play", () => Guide(Title)); Big("Back up or restore", () => Backup(null)); Focus();
  }
  void Guide(Action done) {
    var p = Panel("guide", "How to play", done, "slim");
    foreach (var (a, b) in new[] { ("Move", "Drag anywhere on the left half (or WASD)"), ("Attack", "Hold the big button (or Space)"), ("Abilities", "The round buttons around it, they cost MP (or 1, 2, 3)"), ("Legendary skill", "The gold button, once you've learned it (or 4)"), ("Potions", "Red heals, blue gives MP (or Q, E)"), ("Doors, chests, traders", "A button appears when you're close (or F)") }) { Text(p, a, "name"); Text(p, b, "dim"); }
    Text(p, "Find the boss on each floor and take the stairs down. Every 5th floor has a bonfire: rest there to heal and save. If you die, you go back to your last bonfire. If you close the game, you carry on from the start of the floor.");
  }

  void Backup(string news) {
    var p = Panel("backup", "Back up or restore", Title, "slim"); Text(p, "A code with everything saved on this phone: your run, unlocks, achievements, codex and settings. Keep it in a note or message to yourself before you reinstall or switch phones.");
    Btn(p, "Copy my backup code", () => { GUIUtility.systemCopyBuffer = Saves.Export(); Backup("Copied. Paste it somewhere safe."); }, "main"); Text(p, "To restore, copy your code first, then tap here.", "dim");
    Btn(p, "Restore from the clipboard", () => Ask("This replaces everything the game has saved on this phone.", "Cancel", () => Backup(null), "Replace it", () => { var why = Saves.Import(GUIUtility.systemCopyBuffer); boot.sounds.Volume(); Backup(why ?? "Restored. Your run is on the title screen."); })); if (news != null) Text(p, news, "sub");
  }
  public void Note(string id) { var n = Data.Notes.First(x => x.id == id); var p = Panel("note", n.title, Close, "slim"); Text(p, n.text); Text(p, $"Note {Saves.Kept.notes.Count} of {Data.Notes.Length}. Read it again any time in the Codex.", "dim"); Btn(p, "Close", Close, "main"); }

  // ---------- hero select ----------
  void Choose(string kind) {
    mode = kind; var c = Data.Classes[hero]; bool open = Saves.Open(hero); var k = Saves.Kept;
    var p = Panel("choose", kind == "rush" ? "Boss Rush" : kind == "daily" ? "Daily Dungeon" : "Choose your hero", Title, "", head => { });
    var faces = Box(p, "wrap"); foreach (var id in Data.ClassOrder) { var b = With(new Button(() => { hero = id; Choose(kind); }), "portrait" + (id == hero ? " on" : "")); Hud.Pic(b, "heroes/" + id); b.style.opacity = Saves.Open(id) ? 1 : 0.35f; faces.Add(b); }
    var top = Box(p, "row"); var info = Box(top, "grow"); Text(info, c.name, "sub"); Text(info, c.blurb); if (!open) { var l = Saves.Locked[hero]; Text(info, $"Locked. {l.text} ({Math.Min(l.need, Saves.Count(l.stat)):0}/{l.need}).", "bad text"); } else if (kind == null && Saves.Count($"best {hero}:{k.difficulty}") is > 0 and var best) Text(info, $"Deepest floor on {Data.Difficulties[k.difficulty].name}: {best:0}", "dim");
    Text(info, string.Join(" · ", c.@base.Select(s => $"{(Data.StatLabel.TryGetValue(s.Key, out var n) ? n : s.Key)} {s.Value:0.##}")), "dim");
    Btn(top, open ? "Begin" : "Locked", () => { void Go() { if (!k.told) { k.told = true; Saves.Keep(); Guide(Go); return; } var h = Rules.NewHero(hero, kind == null ? k.difficulty : "normal", kind == null ? ascension : 0); h.mode = kind; if (kind == null) { h.rules = rules.ToList(); h.hp = Rules.Compute(h).hp; h.mp = Rules.Compute(h).mp; } boot.Play(h); }
      if (kind == null && (Saves.Floor ?? Saves.Bonfire) is { } old) Ask($"This deletes your saved run: {old.Class.name}, level {old.level}, floor {old.floor}.", "Keep my run", () => Choose(kind), "Delete it and start", () => { Saves.NewRun(); Go(); }); else Go(); }, "main", open);
    if (kind == null) {
      Text(p, "Difficulty", "sub"); var d = Box(p, "wrap"); foreach (var x in Data.Difficulties.Values) Card(d, null, x.name, x.desc, () => { k.difficulty = x.id; Saves.Keep(); Choose(kind); }, sel: k.difficulty == x.id);
      if (Saves.Ascension > 0) { Text(p, "Ascension", "sub"); var a = Box(p, "wrap"); for (int i = 0; i <= Saves.Ascension; i++) { int n = i; Btn(a, n == 0 ? "None" : $"{n}", () => { ascension = n; Choose(kind); }, n == ascension ? "on" : ""); } for (int i = 0; i < ascension; i++) Text(p, $"{i + 1}. {Data.Ascensions[i].text}", "dim"); }
      Text(p, "Run rules (pick any)", "sub"); var r = Box(p, "wrap"); foreach (var x in Data.Rules.Values) Card(r, null, x.name, x.desc, () => { if (!rules.Remove(x.id)) rules.Add(x.id); Choose(kind); }, sel: rules.Contains(x.id));
    }
    Text(p, "Abilities", "sub"); var all = Box(p, "wrap"); Card(all, null, c.passive.name, c.passive.desc, null); foreach (var id in c.abilities.Prepend(c.basic)) Skill(all, id, null);
  }
  Button Skill(VisualElement to, string id, Action act) { var a = Data.Abilities[id]; return Card(to, "icons/" + id, a.name + (a.mp > 0 ? $"\u00a0·\u00a0{a.mp}\u00a0MP" : ""), a.desc, act); }

  // ---------- pause ----------
  public void Pause(string to = null) {
    if (G == null || G.p.dead) return; tab = to ?? tab; var names = new[] { H.skillPoints > 0 ? $"Skills ({H.skillPoints})" : "Skills", "Gear", "Hero", "Codex", "Settings" };
    if (tab == "Codex") { Codex(() => { tab = "Skills"; Pause(); }); return; } if (tab == "Settings") { Settings(() => { tab = "Skills"; Pause(); }); return; }
    var p = Panel("pause " + tab, "", Close, tab == "Skills" ? "whole" : "", head => Tabs(head, names, tab, n => Pause(n.Split(' ')[0]))); if (tab == "Skills") Skills(p); else if (tab == "Gear") Gear(p); else About(p);
  }
  int slot; string chosen; // the place a new ability goes in, and what the tree has selected
  void Skills(VisualElement p) {
    var tree = H.Class.tree; var ready = Rules.Available(H); if (chosen != "" && !tree.Any(x => x.id == chosen) && !ready.Contains(chosen)) chosen = tree.FirstOrDefault(x => Rules.WhyNot(H, x) == null)?.id ?? "";
    var row = Box(p, "skills"); row.Add(new SkillTree(H, chosen, id => { chosen = id; Pause(); })); var side = Box(row, "side"); var n = tree.FirstOrDefault(x => x.id == chosen); string ability = n != null ? n.unlock : ready.Contains(chosen) ? chosen : null;
    void About(string name, string under, string desc, Color? tone = null) { var t = Text(side, name, "name big"); if (tone is { } c) t.style.color = c; Text(side, under, "dim"); Text(side, desc); }
    if (n != null) {
      int rank = H.ranks.TryGetValue(n.id, out int v) ? v : 0; var why = Rules.WhyNot(H, n); About(n.name, $"{(n.legendary ? "Legendary" : H.Class.branches[(int)n.branch].name)}\u00a0·\u00a0{rank}/{n.maxRank}", n.desc, SkillTree.Tint(n));
      if (why == null) Btn(side, n.cost > 1 ? $"Learn ({n.cost} points)" : "Learn (1 point)", () => { if (Rules.Learn(H, n.id)) G.Sound("level_up"); Pause(); }, "main"); else Text(side, why == "Maxed" ? "Learned" : why, why == "Maxed" ? "good" : "dim");
    } else if (ability != null) { var a = Data.Abilities[ability]; About(a.name, $"Ability\u00a0·\u00a0{a.mp}\u00a0MP", a.desc); } else About(H.Class.name, H.Class.passive.name, H.Class.passive.desc);
    bool spare = ability != null && ready.Contains(ability) && !H.slots.Contains(ability); if (spare) Btn(side, $"Use in place of {Data.Abilities[H.slots[slot]].name}", () => { Rules.EquipAbility(H, slot, ability); Pause(); }, "main");
    void Icons(string title, IEnumerable<string> ids, Func<string, bool> on, Action<string> act) { Text(side, title, "dim"); var r = Box(side, "wrap"); foreach (var id in ids) { var b = With(new Button(() => { act(id); Pause(); }), "portrait mini" + (on(id) ? " on" : "")); Hud.Pic(b, "icons/" + id); r.Add(b); } }
    Box(side, "grow"); Icons(spare ? "Your abilities. Tap the one to replace." : "Your abilities", H.slots, id => spare ? id == H.slots[slot] : id == ability, id => { slot = H.slots.IndexOf(id); if (!spare) chosen = id; });
    var rest = ready.Where(a => !H.slots.Contains(a)).ToList(); if (rest.Count > 0) Icons("Not in use", rest, id => id == ability, id => chosen = id);
  }
  string About(Item it) {
    var lines = new List<string> { Rules.StatText(it.stats) }; if (it.type != null) lines.Add(Data.GearTypes[it.type]); if (it.summon != null) lines.Add("Summons: " + Data.Summons[it.summon].name); if (it.sig != null) lines.Add($"{Data.SoulWeapons[it.sig].sig}: {Data.SoulWeapons[it.sig].desc}");
    if (it.set != null) { var s = Data.Sets[it.set]; lines.Add($"{s.name}: 2 worn: {s.two.text}. 3 worn: {s.three.text}."); } return string.Join("\n", lines);
  }
  Button Thing(VisualElement to, Item it, string extra, Action act, bool on = true) => Card(to, it.slot == "weapon" && it.type != null ? "icons/gear_" + Data.ClassOrder.First(c => Data.Classes[c].weapons.Contains(it.type)) : "icons/gear_" + it.slot, it.Title, About(it) + (extra != null ? "\n" + extra : ""), act, on, picked == it, Tone(it));
  void Gear(VisualElement p) {
    Text(p, "Wearing", "sub"); var w = Box(p, "wrap"); foreach (var s in Rules.Slots) if (H.Worn(s) is { } it) Thing(w, it, null, null); else Card(w, "icons/gear_" + s, $"No {s}", "", null, false);
    Text(p, $"Bag {H.bag.Count}/{Rules.BagSize}", "sub"); var b = Box(p, "wrap"); if (H.bag.Count == 0) Text(b, "Empty. Enemies and chests drop gear.", "dim");
    foreach (var it in H.bag.ToList()) { bool can = Rules.CanEquip(H.classId, it); Thing(b, it, can ? "Tap to wear" : "Another hero's gear", () => { Rules.Equip(H, it); G.Sound("loot"); Pause(); }, can); }
  }
  void About(VisualElement p) {
    var s = G.stats; void Line(string a, string b) { var r = Box(p, "row"); var l = Text(r, a, "dim"); l.style.width = 220; Text(r, b, ""); }
    Line("Hero", $"{H.Class.name}, level {H.level}"); Line("Attack", $"{s.atk:0.#}"); Line("Defense", $"{s.def:0.#}"); Line("Crit chance", $"{s.crit:0.#}%"); Line("Speed", $"{s.speed:0.##}"); Line("Difficulty", H.Diff.name + (H.ascension > 0 ? $", Ascension {H.ascension}" : "")); Line("Enemies slain", $"{H.kills}");
    if (G.curse != null) Line("Floor curse", $"{G.Curse.name}: {G.Curse.desc}"); if (G.theme != null) Line("Floor", $"{Data.Themes[G.theme].name}: {Data.Themes[G.theme].desc}"); if (Rules.Burning(H) is { } f) Line("Kindled", $"{Data.Kindlings[f.id].name}, until floor {f.until}");
    void Group(string name, IEnumerable<Perk> all) { var list = all.ToList(); if (list.Count == 0) return; Text(p, name, "sub"); var r = Box(p, "wrap"); foreach (var x in list) Card(r, null, Name(x), x.desc ?? x.deal ?? x.text, null); }
    Group("Relics", H.relics.Select(r => Data.Relics[r])); Group("Shrine pacts (until you rest)", H.pacts.Select(r => Data.Shrines[r])); Group("Soul boons", H.boons.Select(b => Data.Boons[b.Key])); Group("Run rules", H.rules.Select(r => Data.Rules[r]));
    Btn(p, H.mode == null ? "Quit to title" : "End this run", () => Ask(H.mode == null ? $"You'll carry on from the start of floor {G.floor}." : $"Your score so far is {Score():0}.", "Keep playing", () => Pause(), "Quit", () => { Record(); Title(); }));
  }
  int Score() => Rules.Score(G.floor, H.bossKills, H.kills);
  void Record() { if (H.mode != null) Saves.Feat("score " + H.mode, Score(), true); Saves.Flush(); }
  void Settings(Action done) {
    var k = Saves.Kept; var p = Panel("settings", "Settings", done, "slim"); void Steps(string name, float now, Action<float> set) { Text(p, name, "sub"); var r = Box(p, "row wrap"); foreach (var (n, v) in new[] { ("Off", 0f), ("Low", .3f), ("Medium", .6f), ("High", 1f) }) Btn(r, n, () => { set(v); boot.sounds.Volume(); Saves.Keep(); Settings(done); }, Mathf.Abs(now - v) < .21f ? "on" : ""); }
    Steps("Sound", k.sound, v => k.sound = v); Steps("Music", k.music, v => k.music = v);
    Text(p, "Shadows", "sub"); Text(p, "Turn these off if the game feels choppy on your phone.", "dim"); var r2 = Box(p, "row wrap"); foreach (bool on in new[] { false, true }) Btn(r2, on ? "On" : "Off", () => { k.shadows = on; boot.stage.Shadows(); Saves.Keep(); Settings(done); }, k.shadows == on ? "on" : "");
  }
  void Codex(Action done) {
    var p = Panel("codex " + book, "Codex", done, "", h => Tabs(h, new[] { "Beasts", "Relics", "Notes", "Feats" }, book, n => { book = n; Codex(done); })); var all = Box(p, "wrap"); var k = Saves.Kept;
    switch (book) {
      case "Beasts":
        foreach (var (name, need, list) in new[] { ("Monsters", 10, Data.Mobs), ("Mini-bosses", 3, Data.Minis), ("Bosses", 1, Data.Bosses) }) {
          Text(p, name, "sub"); var row = Box(p, "wrap");
          foreach (var e in list.Values) {
            double n = Saves.Count("kill " + e.id); if (n == 0) { Card(row, null, "???", "Not yet slain", null, false); continue; } Data.Codex.TryGetValue(e.id, out var c); // stats and a tip come after enough kills
            Card(row, null, e.name, $"{n:0} slain" + (beast != e.id ? "" : $"\n{c?.lore}\n" + (n >= need ? $"Floor 1: {e.hp} HP, {e.atk} ATK, {e.def} DEF, {e.speed} SPD\nTip: {c?.tip}" : $"Slay {need - n:0} more to learn its stats and weakness.")), () => { beast = beast == e.id ? null : e.id; Codex(done); }, sel: beast == e.id);
          }
        } break;
      case "Relics": foreach (var x in Data.Relics.Values) Card(all, null, x.name, x.desc, null, true, G != null && H.Has(x.id)); break;
      case "Notes": foreach (var x in Data.Notes) if (k.notes.Contains(x.id)) Card(all, null, x.title, x.text, null); else Card(all, null, "???", "Not found yet", null, false); break;
      default: foreach (var x in Data.Achievements) Card(all, null, x.name, $"{x.desc}\n{Math.Min(x.need, Saves.Count(x.stat)):0} / {x.need}", null, true, k.feats.Contains(x.id)); break;
    }
  }

  // ---------- places ----------
  public void Place(string what) { switch (what) { case "bonfire": Bonfire(); break; case "trader": Trader(); break; case "shady": Shady(); break; case "shrine": Shrine(); break; } }
  void Bonfire() {
    double cost = Rules.KindleCost(G.floor); var on = Rules.Burning(H)?.id; var p = Panel("bonfire", "Bonfire", Leave, "slim", h => Text(h, $"{H.embers:0} embers", "dim"));
    Btn(p, G.rested ? "Rested" : H.mode == null ? "Rest and save" : "Rest", () => { G.RestHere(); Bonfire(); }, "main", !G.rested); Text(p, $"Kindle the fire ({cost} embers)", "sub"); Text(p, $"One blessing, until the next bonfire on floor {G.floor + 5}.", "dim");
    foreach (var k in Data.Kindlings.Values) Card(p, null, k.name, k.desc, () => { if (Rules.Kindle(H, k.id)) G.Sound("ember"); Bonfire(); }, k.id != on && H.embers >= cost, k.id == on).style.width = Length.Percent(97);
  }
  // What you bought or forged at a bonfire floor is kept.
  void Leave() { if (H.mode == null) Saves.Save(H, G.rested); Close(); }
  string said; Prop seller;
  void Trader() {
    if (seller != G.trader) { seller = G.trader; said = G.TraderLine(); }
    var p = Panel("trader " + shop, "Trader", Leave, "", h => { Tabs(h, new[] { "Buy", "Sell", "Forge", "Souls" }, shop, n => { shop = n; picked = null; Trader(); }); Text(h, $"{H.gold:0} gold · {H.embers:0} embers", "dim"); }); Text(p, $"\"{said}\"", "dim"); var all = Box(p, "wrap");
    switch (shop) {
      case "Buy": {
        bool room = H.bag.Count < Rules.BagSize; double potion = Rules.Round(25 * H.Diff.potionPrice * G.asc["tradePrice"]);
        Card(all, null, "Health potion", $"Heals half your health\n{potion} gold · You have {H.hpPotions}", () => { H.gold -= potion; H.hpPotions++; G.Sound("coin"); Trader(); }, H.gold >= potion); Card(all, null, "MP potion", $"Restores MP\n{potion} gold · You have {H.mpPotions}", () => { H.gold -= potion; H.mpPotions++; G.Sound("coin"); Trader(); }, H.gold >= potion);
        foreach (var it in G.stock.ToList()) Thing(all, it, $"{it.price} gold", () => { H.gold -= it.price; G.stock.Remove(it); H.bag.Add(it); G.Sound("coin"); Trader(); }, room && H.gold >= it.price); break;
      }
      case "Sell": foreach (var it in H.bag.ToList()) { double v = Rules.SellPrice(it); Thing(all, it, $"Sell for {v} {(it.mythic ? "embers" : "gold")}", () => { H.bag.Remove(it); if (it.mythic) H.embers += v; else H.gold += v; G.Sound("coin"); Trader(); }); } if (H.bag.Count == 0) Text(all, "Nothing to sell.", "dim"); break;
      case "Forge": {
        Text(p, "Each level adds 8% to an item, up to +10. It can fail, and then you get 30% of the embers back.", "dim"); p.Insert(0, p[p.childCount - 1]); var gear = Rules.Slots.Select(H.Worn).Concat(H.bag).Where(i => i is { mythic: false }).ToList(); if (!gear.Contains(picked)) picked = gear.FirstOrDefault(); foreach (var it in gear) Thing(all, it, null, () => { picked = it; Trader(); });
        if (picked == null) break; var deal = Box(p, "panel"); p.Insert(1, deal); deal.style.width = Length.Percent(98); Text(deal, picked.Title, "name").style.color = Tone(picked); double up = Rules.UpgradeCost(picked); int risk = (int)Rules.Round(Rules.FailChance(picked) * 100);
        void Try(bool ascend) { var r = Rules.TryForge(H, picked, ascend, G.luck); G.Say(r == true ? $"{picked.Title} forged!" : "It failed. The item is unharmed."); G.Sound(r == true ? "solved" : "fail"); if (r == true) Saves.Feat("maxReforge", picked.plus, true); Trader(); } var row = Box(deal, "row wrap");
        if (up > 0) Btn(row, $"Forge to +{picked.plus + 1} for {up} embers ({risk}% can fail)\n{Rules.StatText(Rules.UpgradedStats(picked, picked.plus + 1))}", () => Try(false), "main", H.embers >= up); if (Rules.CanAscend(picked)) Btn(row, $"Ascend to {Rules.NextTier(picked)} for {Rules.AscendCost(picked)} embers ({risk}% can fail)\n{Rules.StatText(Rules.AscendedStats(picked))}", () => Try(true), "main", H.embers >= Rules.AscendCost(picked)); break;
      }
      case "Souls": {
        double cost = Rules.SoulForgeCost(G.floor); if (H.souls.Count == 0) Text(all, "Beat a boss to take its soul. A soul becomes a weapon, or a boon for the rest of the run.", "dim");
        foreach (var (id, n) in H.souls.ToList()) { var box = Box(all, "card"); Text(box, $"Soul of {Data.Bosses[id].name} · x{n}", "name"); int have = H.boons.TryGetValue(id, out int b) ? b : 0; Btn(box, $"Forge {Data.SoulWeapons[id].title} ({cost} embers)", () => { Rules.ForgeSoul(H, id, G.luck); G.Sound("solved"); Trader(); }, "", H.embers >= cost && H.bag.Count < Rules.BagSize); Btn(box, $"Absorb: {Data.Boons[id].desc} ({have}/{Rules.MaxBoons})", () => { Rules.Absorb(H, id); G.Sound("ember"); Trader(); }, "", have < Rules.MaxBoons); } break;
      }
    }
  }
  void Shady() {
    var p = Panel("shady", "The Ashmonger", Close, "", h => Text(h, $"{H.gold:0} gold", "dim")); Text(p, "\"You walked past the fire. Good. So did I.\"", "dim"); var all = Box(p, "wrap"); foreach (var it in G.shadyStock.ToList()) Thing(all, it, $"{it.price} gold", () => { H.gold -= it.price; G.shadyStock.Remove(it); H.bag.Add(it); G.Sound("coin"); Shady(); }, H.gold >= it.price && H.bag.Count < Rules.BagSize);
  }
  void Shrine() { var d = G.Deal; bool pact = Data.Shrines.ContainsKey(G.shrineId); var p = Panel("shrine", d.name, Close, "slim"); Text(p, d.deal ?? d.desc); Text(p, pact ? "A pact lasts until you next rest at a bonfire." : "A one-time offering.", "dim"); var r = Box(p, "row"); Btn(r, "Walk away", Close); Btn(r, pact ? "Accept the pact" : "Make the offering", () => { Close(); G.AcceptDeal(); }, "main"); }
  public void Relics(List<string> choices) { var p = Panel("relics", "Choose a relic", null); Text(p, "It lasts for the rest of this run.", "dim"); var r = Box(p, "wrap"); foreach (var id in choices) Card(r, null, Data.Relics[id].name, Data.Relics[id].desc, () => { Close(); G.TakeRelic(id); }); }

  public void Fell() { Record(); if (H.mode == null) { Saves.Feat($"best {H.classId}:{H.difficulty}", G.floor, true); Saves.Died(H, G.floor); } }
  public void Death() {
    var h = H; var r = h.run; var p = Panel("dead", "You died", null, "slim"); Text(p, $"Killed by {r.killer} on floor {G.floor}"); if (h.mode != null) Text(p, $"Score {Score():0}. Best {Saves.Count("score " + h.mode):0}.", "sub");
    Text(p, $"Time {(int)(r.time / 60)}m {(int)(r.time % 60)}s\nEnemies slain {r.kills}\nBosses {r.bosses}\nBest streak {r.bestStreak}\nGold {r.gold:0}\nEmbers {r.embers:0}", "dim"); var fire = h.mode == null ? Saves.Bonfire : null;
    if (fire != null) Btn(p, $"Return to the bonfire on floor {fire.floor}", () => boot.Play(fire), "main"); Btn(p, "Title screen", Title, fire == null ? "main" : "");
  }
}
