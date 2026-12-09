using System.Numerics;
using Raylib_cs;
using SwarmArena.Gameplay;

namespace SwarmArena.UI;

/// <summary>
/// Eigenes Immediate-Mode-Panel für Live-Tuning (keine Abhängigkeit, läuft mit Raylib allein).
/// Tab öffnet/schließt. Slider ziehen, Rechtsklick auf Slider = Standardwert, Mausrad scrollt.
/// Gruppen per Klick auf- und zuklappen.
/// </summary>
public sealed class TuningPanel
{
    private abstract class Item { public required string Group, Label; }
    private sealed class Slider : Item
    {
        public required Func<float> Get; public required Action<float> Set;
        public float Min, Max, Default; public bool IsInt; public string Fmt = "0.00";
    }
    private sealed class Toggle : Item { public required Func<bool> Get; public required Action<bool> Set; }
    private sealed class Button : Item { public required Action Click; }
    private sealed class Choice : Item { public required Func<int> Get; public required Action<int> Set; public required string[] Options; public int Offset; public Func<string[]>? Dynamic; }

    private readonly List<Item> _items = new();
    private readonly HashSet<string> _collapsed = new();
    private readonly Game _g;
    private Slider? _drag;
    private float _scroll;
    private string _status = "";
    private float _statusTime;

    public bool Open = true;
    private const int Width = 380, RowH = 22, Pad = 10;

    public TuningPanel(Game g)
    {
        _g = g;
        var t = g.T;

        Btn("Datei", "Speichern (tuning.json)", () => { t.Save(); Status("Gespeichert: " + Tuning.FilePath); });
        Btn("Datei", "Laden", () => Status(t.Load() ? "Geladen" : "Keine tuning.json gefunden"));
        Btn("Datei", "Alles auf Standard", () => { t.ResetToDefaults(); Status("Standardwerte gesetzt"); });

        _items.Add(new Choice { Group = "Grafik", Label = "Stil", Get = () => t.ArtStyle, Set = v => g.SetArtStyle(v), Options = Content.StyleNames });
        _items.Add(new Choice { Group = "Grafik", Label = "Boden (Klarschnitt)", Get = () => t.Floor, Set = v => t.Floor = v, Options = Content.FloorNames });
        Tog("Grafik", "Schatten (Klarschnitt)", () => t.Shadows, v => t.Shadows = v);
        _items.Add(new Choice { Group = "Grafik", Label = "Held", Get = () => t.Hero, Set = v => t.Hero = v, Options = Content.HeroNames });

        Tog("Spiel", "Pause (P)", () => t.Paused, v => t.Paused = v);
        Btn("Spiel", "Einzelbild weiter (.)", g.Step);
        Sl("Spiel", "Spielgeschwindigkeit", () => t.TimeScale, v => t.TimeScale = v, 0.05f, 4f);
        Sl("Spiel", "Zoom (Mausrad)", () => t.Zoom, v => t.Zoom = v, 0.1f, 8f);
        Tog("Spiel", "Kamera folgt Spieler (C)", () => t.FollowPlayer, v => t.FollowPlayer = v);
        Sl("Spiel", "Arenagröße", () => t.ArenaSize, v => t.ArenaSize = v, 600f, Game.MaxArena, fmt: "0");
        Tog("Spiel", "Sandbox (keine Wellen)", () => t.Sandbox, v => t.Sandbox = v);
        Sl("Spiel", "Wellendauer Basis (s)", () => t.WaveBaseDuration, v => t.WaveBaseDuration = v, 5f, 120f, fmt: "0");
        Sl("Spiel", "Wellendauer + pro Welle", () => t.WaveDurationPerWave, v => t.WaveDurationPerWave = v, 0f, 20f, fmt: "0.0");
        Btn("Spiel", "Welle überspringen", g.SkipWave);
        Btn("Spiel", "Neustart", g.Reset);

        Sl("Spawning", "Spawns/s Basis", () => t.SpawnBase, v => t.SpawnBase = v, 0f, 200f, fmt: "0.0");
        Sl("Spawning", "Spawns/s + pro Welle", () => t.SpawnPerWave, v => t.SpawnPerWave = v, 0f, 50f, fmt: "0.0");
        Sl("Spawning", "Spawnrate x", () => t.SpawnRateMult, v => t.SpawnRateMult = v, 0f, 20f);
        SlI("Spawning", "Gruppengröße", () => t.SpawnGroupSize, v => t.SpawnGroupSize = v, 1, 50);
        Sl("Spawning", "Mindestabstand zum Spieler", () => t.SpawnMinDistance, v => t.SpawnMinDistance = v, 0f, 1500f, fmt: "0");
        SlI("Spawning", "Max. Gegner (Wellen)", () => t.MaxEnemies, v => t.MaxEnemies = v, 100, 50000);
        Sl("Spawning", "Elite-Chance", () => t.EliteChance, v => t.EliteChance = v, 0f, 0.5f, fmt: "0.000");

        _items.Add(new Choice { Group = "Spawn-Pinsel (Linksklick)", Label = "Typ", Get = () => t.BrushType, Set = v => t.BrushType = v, Options = Array.Empty<string>(), Offset = -1, Dynamic = BrushTypeNames });
        SlI("Spawn-Pinsel (Linksklick)", "Anzahl pro Klick", () => t.BrushCount, v => t.BrushCount = v, 1, 5000);
        Sl("Spawn-Pinsel (Linksklick)", "Radius", () => t.BrushRadius, v => t.BrushRadius = v, 0f, 800f, fmt: "0");
        Btn("Spawn-Pinsel (Linksklick)", "Ring aus 500 um Spieler", () => g.SpawnRing(500, 260));
        Btn("Spawn-Pinsel (Linksklick)", "Ring aus 5000 um Spieler", () => g.SpawnRing(5000, 400));
        Btn("Spawn-Pinsel (Linksklick)", "Alle Gegner töten (K)", g.KillAllEnemies);
        Btn("Spawn-Pinsel (Linksklick)", "Alle Gegner entfernen", g.ClearEnemies);

        Sl("Gegner", "Tempo x", () => t.EnemySpeedMult, v => t.EnemySpeedMult = v, 0f, 5f);
        Sl("Gegner", "HP x", () => t.EnemyHpMult, v => t.EnemyHpMult = v, 0.1f, 20f);
        Sl("Gegner", "HP + pro Welle", () => t.EnemyHpPerWave, v => t.EnemyHpPerWave = v, 0f, 2f);
        Sl("Gegner", "Schaden x", () => t.EnemyDamageMult, v => t.EnemyDamageMult = v, 0f, 5f);
        Tog("Gegner", "Einfrieren", () => t.FreezeEnemies, v => t.FreezeEnemies = v);
        Tog("Gegner", "Machen Schaden", () => t.EnemiesDealDamage, v => t.EnemiesDealDamage = v);
        Tog("Gegner", "Separation (F3)", () => t.Separation, v => t.Separation = v);
        Sl("Gegner", "Separationsstärke", () => t.SeparationStrength, v => t.SeparationStrength = v, 0f, 1f);

        Sl("Spieler", "Lauftempo", () => t.PlayerSpeed, v => t.PlayerSpeed = v, 20f, 600f, fmt: "0");
        Sl("Spieler", "Max-HP", () => t.PlayerMaxHp, v => t.PlayerMaxHp = v, 1f, 1000f, fmt: "0");
        Tog("Spieler", "Unverwundbar", () => t.GodMode, v => t.GodMode = v);
        Sl("Spieler", "Sammelradius", () => t.PickupRadius, v => t.PickupRadius = v, 0f, 600f, fmt: "0");
        Sl("Spieler", "Unverwundbar nach Treffer (s)", () => t.InvulnTime, v => t.InvulnTime = v, 0f, 2f);
        Btn("Spieler", "Heilen", g.Heal);
        Btn("Spieler", "Level-up geben (wirkt nach Welle)", g.GiveLevel);

        Sl("Waffen", "Schaden x", () => t.DamageMult, v => t.DamageMult = v, 0.1f, 20f);
        Sl("Waffen", "Feuerrate x", () => t.FireRateMult, v => t.FireRateMult = v, 0.1f, 20f);
        Sl("Waffen", "Projektiltempo x", () => t.ProjectileSpeedMult, v => t.ProjectileSpeedMult = v, 0.1f, 5f);
        Sl("Waffen", "Reichweite x", () => t.RangeMult, v => t.RangeMult = v, 0.2f, 6f);
        Sl("Waffen", "Projektilgröße x", () => t.ProjectileScale, v => t.ProjectileScale = v, 0.3f, 6f);
        SlI("Waffen", "+ Projektile", () => t.ExtraProjectiles, v => t.ExtraProjectiles = v, 0, 30);
        SlI("Waffen", "+ Durchschlag", () => t.ExtraPierce, v => t.ExtraPierce = v, 0, 50);
        Sl("Waffen", "Krit-Chance", () => t.CritChance, v => t.CritChance = v, 0f, 1f);
        Sl("Waffen", "Krit-Schaden x", () => t.CritMult, v => t.CritMult = v, 1f, 10f);

        Sl("Treffer-Gefühl", "Knockback", () => t.Knockback, v => t.Knockback = v, 0f, 800f, fmt: "0");
        Sl("Treffer-Gefühl", "Knockback-Abklingen", () => t.KnockbackDecay, v => t.KnockbackDecay = v, 1f, 40f, fmt: "0.0");
        Sl("Treffer-Gefühl", "Weiß-Blitz Dauer (s)", () => t.HitFlashTime, v => t.HitFlashTime = v, 0f, 0.3f, fmt: "0.000");
        Sl("Treffer-Gefühl", "Squash & Stretch", () => t.Squash, v => t.Squash = v, 0f, 3f);
        SlI("Treffer-Gefühl", "Funken pro Treffer", () => t.SparksPerHit, v => t.SparksPerHit = v, 0, 30);
        Tog("Treffer-Gefühl", "Schadenszahlen", () => t.DamageNumbers, v => t.DamageNumbers = v);
        Sl("Treffer-Gefühl", "Zahlengröße", () => t.DamageNumberScale, v => t.DamageNumberScale = v, 0.3f, 3f);
        Sl("Treffer-Gefühl", "Zahlen zusammenfassen (px)", () => t.NumberMergePx, v => t.NumberMergePx = v, 0f, 120f);
        Sl("Treffer-Gefühl", "Zahlen sammeln (s)", () => t.NumberMergeTime, v => t.NumberMergeTime = v, 0.05f, 1f);

        SlI("Tod", "Partikel pro Kill", () => t.ParticlesPerKill, v => t.ParticlesPerKill = v, 0, 120);
        Sl("Tod", "Partikeltempo", () => t.ParticleSpeed, v => t.ParticleSpeed = v, 0f, 1000f, fmt: "0");
        Sl("Tod", "Partikel-Lebenszeit", () => t.ParticleLife, v => t.ParticleLife = v, 0.05f, 3f);
        Sl("Tod", "Partikelgröße", () => t.ParticleSize, v => t.ParticleSize = v, 0.5f, 12f, fmt: "0.0");
        SlI("Tod", "Zerplatzen (1 = Ragdoll am Stück)", () => t.DeathPieces, v => t.DeathPieces = v, 1, 4);
        Sl("Tod", "Leichen-Lebenszeit (0 = aus)", () => t.CorpseLife, v => t.CorpseLife = v, 0f, 10f);
        Sl("Tod", "Leichen wegschleudern", () => t.CorpseSpeed, v => t.CorpseSpeed = v, 0f, 1200f, fmt: "0");
        Sl("Tod", "Leichen hochschleudern", () => t.CorpseUpSpeed, v => t.CorpseUpSpeed = v, 0f, 800f, fmt: "0");
        Sl("Tod", "Leichen-Drall (Grad/s)", () => t.CorpseSpin, v => t.CorpseSpin = v, 0f, 3000f, fmt: "0");
        Btn("Tod", "Leichen & Partikel löschen", g.ClearEffects);

        Sl("Animation", "Animationstempo x", () => t.AnimSpeedMult, v => t.AnimSpeedMult = v, 0f, 4f);
        Sl("Animation", "Sprite-Größe x", () => t.SpriteScale, v => t.SpriteScale = v, 0.3f, 4f);
        Sl("Animation", "Lauf-Hüpfen (px)", () => t.WalkBob, v => t.WalkBob = v, 0f, 8f, fmt: "0.0");
        Sl("Animation", "Lauf-Wackeln (Grad)", () => t.WalkWobble, v => t.WalkWobble = v, 0f, 30f, fmt: "0.0");

        Tog("Sound", "Sound an", () => t.Sound, v => t.Sound = v);
        Sl("Sound", "Lautstärke", () => t.Volume, v => t.Volume = v, 0f, 1f);
        Sl("Sound", "Tonhöhen-Variation", () => t.PitchVariance, v => t.PitchVariance = v, 0f, 0.5f);

        Btn("Stress & Debug", "Stress-Test an/aus (F1)", () => g.SetStressMode(!g.StressMode));
        SlI("Stress & Debug", "Stress-Ziel", () => t.StressTarget, v => t.StressTarget = v, 0, Game.MaxEnemiesHard);
        Tog("Stress & Debug", "Gegner rendern (F2)", () => t.RenderEnemies, v => t.RenderEnemies = v);
        Tog("Stress & Debug", "Hitboxen zeigen", () => t.ShowHitboxes, v => t.ShowHitboxes = v);
        Tog("Stress & Debug", "Spatial Grid zeigen", () => t.ShowGrid, v => t.ShowGrid = v);
        Tog("Stress & Debug", "HUD (H)", () => t.ShowHud, v => t.ShowHud = v);

        // Selten gebrauchte Gruppen zu Beginn eingeklappt
        foreach (var gName in new[] { "Datei", "Spieler", "Sound", "Animation", "Stress & Debug" }) _collapsed.Add(gName);
    }

    private void Sl(string g, string l, Func<float> get, Action<float> set, float min, float max, string fmt = "0.00") =>
        _items.Add(new Slider { Group = g, Label = l, Get = get, Set = set, Min = min, Max = max, Default = get(), Fmt = fmt });
    private void SlI(string g, string l, Func<int> get, Action<int> set, int min, int max) =>
        _items.Add(new Slider { Group = g, Label = l, Get = () => get(), Set = v => set((int)MathF.Round(v)), Min = min, Max = max, Default = get(), IsInt = true, Fmt = "0" });
    private void Tog(string g, string l, Func<bool> get, Action<bool> set) => _items.Add(new Toggle { Group = g, Label = l, Get = get, Set = set });
    private void Btn(string g, string l, Action a) => _items.Add(new Button { Group = g, Label = l, Click = a });
    private string[] _brushNames = Array.Empty<string>();
    private EnemyDef[]? _brushFor;
    private string[] BrushTypeNames()
    {
        if (_brushFor == Content.Enemies) return _brushNames;
        _brushFor = Content.Enemies;
        _brushNames = new[] { "Zufall" }.Concat(Content.Enemies.Select(e => e.Name)).ToArray();
        if (_g.T.BrushType >= Content.Enemies.Length) _g.T.BrushType = -1;
        return _brushNames;
    }

    private void Status(string s) { _status = s; _statusTime = 3f; }

    /// <summary>Vor game.Update aufrufen, damit das Spiel weiß, ob die Maus über dem Panel ist.</summary>
    public void UpdateInput()
    {
        if (Raylib.IsKeyPressed(KeyboardKey.Tab)) Open = !Open;
        var m = Raylib.GetMousePosition();
        bool over = Open && m.X < Width;
        _g.UiLeft = Open ? Width : 0;
        _g.PointerOverUi = over || _drag != null;
        if (over) _scroll = MathF.Min(0, _scroll + Raylib.GetMouseWheelMove() * 60f);
        if (!Raylib.IsMouseButtonDown(MouseButton.Left)) _drag = null;
        if (_statusTime > 0) _statusTime -= Raylib.GetFrameTime();
    }

    public void Draw(int screenH)
    {
        if (!Open)
        {
            Raylib.DrawText("[Tab] Regler", 16, 72, 16, new Color(200, 200, 200, 200));
            return;
        }
        var m = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool rclick = Raylib.IsMouseButtonPressed(MouseButton.Right);

        Raylib.DrawRectangle(0, 0, Width, screenH, new Color(14, 14, 20, 225));
        Raylib.DrawLine(Width, 0, Width, screenH, new Color(80, 80, 110, 255));

        float y = Pad + _scroll;
        Raylib.DrawText("REGLER  (Tab)", Pad, (int)y, 20, new Color(255, 210, 90, 255));
        y += 30;
        if (_statusTime > 0) { Raylib.DrawText(_status, Pad, (int)y, 13, Color.Lime); y += 18; }

        string? group = null;
        bool groupOpen = true;
        foreach (var item in _items)
        {
            if (item.Group != group)
            {
                group = item.Group;
                groupOpen = !_collapsed.Contains(group);
                var hr = new Rectangle(Pad - 4, y, Width - 2 * Pad + 8, RowH);
                bool hover = Raylib.CheckCollisionPointRec(m, hr);
                Raylib.DrawRectangleRec(hr, hover ? new Color(50, 50, 75, 255) : new Color(34, 34, 50, 255));
                Raylib.DrawText((groupOpen ? "v  " : ">  ") + group, Pad, (int)y + 4, 15, new Color(170, 190, 255, 255));
                if (hover && click) { if (!_collapsed.Remove(group)) _collapsed.Add(group); }
                y += RowH + 4;
            }
            if (!groupOpen) continue;
            if (y > -RowH && y < screenH) DrawItem(item, y, m, click, rclick);
            y += RowH + 2;
        }
        y += 8;
        // Scroll-Grenze unten
        float contentH = y - _scroll;
        if (contentH > screenH) _scroll = MathF.Max(_scroll, screenH - contentH);
        else _scroll = 0;
    }

    private void DrawItem(Item item, float y, Vector2 m, bool click, bool rclick)
    {
        var text = new Color(220, 220, 225, 255);
        switch (item)
        {
            case Slider s:
            {
                float v = s.Get();
                var bar = new Rectangle(200, y + 3, Width - 200 - Pad, RowH - 6);
                bool hover = Raylib.CheckCollisionPointRec(m, bar);
                if (hover && click) _drag = s;
                if (hover && rclick) s.Set(s.Default);
                if (_drag == s)
                {
                    float k = Math.Clamp((m.X - bar.X) / bar.Width, 0f, 1f);
                    s.Set(s.Min + (s.Max - s.Min) * k);
                }
                v = s.Get();
                float fill = Math.Clamp((v - s.Min) / (s.Max - s.Min), 0f, 1f);
                Raylib.DrawText(s.Label, Pad, (int)y + 4, 13, text);
                Raylib.DrawRectangleRec(bar, new Color(40, 40, 55, 255));
                Raylib.DrawRectangleRec(new Rectangle(bar.X, bar.Y, bar.Width * fill, bar.Height),
                    MathF.Abs(v - s.Default) < 1e-4f ? new Color(70, 110, 170, 255) : new Color(200, 140, 50, 255));
                string val = v.ToString(s.Fmt);
                Raylib.DrawText(val, (int)(bar.X + bar.Width - Raylib.MeasureText(val, 13) - 4), (int)y + 4, 13, Color.White);
                break;
            }
            case Toggle t:
            {
                var box = new Rectangle(Pad, y + 3, 16, 16);
                var row = new Rectangle(Pad, y, Width - 2 * Pad, RowH);
                if (Raylib.CheckCollisionPointRec(m, row) && click) t.Set(!t.Get());
                Raylib.DrawRectangleRec(box, new Color(40, 40, 55, 255));
                if (t.Get()) Raylib.DrawRectangleRec(new Rectangle(box.X + 3, box.Y + 3, 10, 10), new Color(120, 220, 120, 255));
                Raylib.DrawText(t.Label, Pad + 24, (int)y + 4, 13, text);
                break;
            }
            case Button b:
            {
                var r = new Rectangle(Pad, y, Width - 2 * Pad, RowH);
                bool hover = Raylib.CheckCollisionPointRec(m, r);
                if (hover && click) b.Click();
                Raylib.DrawRectangleRec(r, hover ? new Color(70, 70, 100, 255) : new Color(48, 48, 66, 255));
                Raylib.DrawText(b.Label, Pad + 8, (int)y + 4, 13, text);
                break;
            }
            case Choice c:
            {
                if (c.Dynamic != null) c.Options = c.Dynamic();
                int idx = c.Get() - c.Offset;
                var r = new Rectangle(200, y, Width - 200 - Pad, RowH);
                bool hover = Raylib.CheckCollisionPointRec(m, r);
                if (hover && click) c.Set((idx + 1) % c.Options.Length + c.Offset);
                if (hover && rclick) c.Set((idx - 1 + c.Options.Length) % c.Options.Length + c.Offset);
                Raylib.DrawText(c.Label, Pad, (int)y + 4, 13, text);
                Raylib.DrawRectangleRec(r, hover ? new Color(70, 70, 100, 255) : new Color(48, 48, 66, 255));
                Raylib.DrawText("< " + c.Options[Math.Clamp(idx, 0, c.Options.Length - 1)] + " >", (int)r.X + 8, (int)y + 4, 13, Color.White);
                break;
            }
        }
    }
}
