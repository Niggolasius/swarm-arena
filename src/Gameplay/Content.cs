using Raylib_cs;
using SwarmArena.Rendering;

namespace SwarmArena.Gameplay;

public sealed class EnemyDef
{
    public required string Name;
    public required string Anim;      // Atlas-Basisname(n), "|" trennt Alternativen
    public required Color Color;      // Partikel- und Platzhalterfarbe
    public float Hp, Speed, Radius, Damage;
    public int Xp, MinWave, Weight;
    public bool Elite;
    public float Scale = 1f;          // Zeichengröße
    public string? HitAnim;           // optional: Treffer-Animation (KayKit)
    public ushort AnimId, HitAnimId = ushort.MaxValue;
    public bool Directional;          // 8 Richtungen statt Spiegeln
}

public static class Content
{
    // Werte sind erste Schätzungen fürs Balancing, keine finalen Zahlen.
    public static readonly EnemyDef[] Pixel =
    {
        new() { Name = "Zombie",   Anim = "tiny_zombie_run_anim",  Color = new Color(110, 170, 90, 255),  Hp = 6,   Speed = 55,  Radius = 6,  Damage = 5,  Xp = 1,  MinWave = 1, Weight = 10 },
        new() { Name = "Goblin",   Anim = "goblin_run_anim",       Color = new Color(90, 200, 90, 255),   Hp = 8,   Speed = 75,  Radius = 6,  Damage = 6,  Xp = 1,  MinWave = 2, Weight = 8 },
        new() { Name = "Skelett",  Anim = "skelet_run_anim",       Color = new Color(220, 220, 210, 255), Hp = 14,  Speed = 50,  Radius = 6,  Damage = 8,  Xp = 2,  MinWave = 3, Weight = 6 },
        new() { Name = "Imp",      Anim = "imp_run_anim",          Color = new Color(230, 90, 60, 255),   Hp = 6,   Speed = 100, Radius = 6,  Damage = 5,  Xp = 1,  MinWave = 4, Weight = 6 },
        new() { Name = "Ork",      Anim = "orc_warrior_run_anim",  Color = new Color(60, 140, 60, 255),   Hp = 30,  Speed = 45,  Radius = 7,  Damage = 12, Xp = 3,  MinWave = 5, Weight = 4 },
        new() { Name = "Chort",    Anim = "chort_run_anim",        Color = new Color(160, 60, 160, 255),  Hp = 25,  Speed = 70,  Radius = 7,  Damage = 10, Xp = 3,  MinWave = 6, Weight = 4 },
        new() { Name = "Riese",    Anim = "big_zombie_run_anim",   Color = new Color(40, 110, 40, 255),   Hp = 150, Speed = 35,  Radius = 13, Damage = 20, Xp = 15, MinWave = 4, Weight = 0, Elite = true },
    };

    // Nicolas' Ashen-Hollow-Sprites im Klarschnitt-v2-Stil (Atlas aus tools/klarschnitt/make_atlas.py).
    // Werte an die Swarm-Gegner angelehnt, nicht an die ARPG-Werte aus Ashen Hollow (dort halten Gegner viel mehr aus).
    public static readonly EnemyDef[] Ashen =
    {
        new() { Name = "Ratte",      Anim = "ah_rat",     Color = new Color(168, 141, 87, 255),  Hp = 5,   Speed = 80,  Radius = 6,  Damage = 4,  Xp = 1,  MinWave = 1, Weight = 10 },
        new() { Name = "Schleim",    Anim = "ah_slime",   Color = new Color(153, 186, 109, 255), Hp = 9,   Speed = 50,  Radius = 8,  Damage = 6,  Xp = 1,  MinWave = 1, Weight = 8 },
        new() { Name = "Imp",        Anim = "ah_imp",     Color = new Color(206, 129, 110, 255), Hp = 6,   Speed = 100, Radius = 6,  Damage = 5,  Xp = 1,  MinWave = 2, Weight = 6 },
        new() { Name = "Kultist",    Anim = "ah_cultist", Color = new Color(123, 92, 132, 255),  Hp = 14,  Speed = 55,  Radius = 7,  Damage = 8,  Xp = 2,  MinWave = 3, Weight = 6 },
        new() { Name = "Pilzling",   Anim = "ah_shroom",  Color = new Color(206, 129, 110, 255), Hp = 30,  Speed = 40,  Radius = 9,  Damage = 12, Xp = 3,  MinWave = 4, Weight = 4 },
        new() { Name = "Moos-Golem", Anim = "ah_golem",   Color = new Color(110, 114, 140, 255), Hp = 160, Speed = 34,  Radius = 15, Damage = 22, Xp = 15, MinWave = 4, Weight = 0, Elite = true },
    };

    // KayKit Skeletons (CC0), aus 3D gebacken. Knochen-Splitter als Partikelfarbe.
    public static readonly EnemyDef[] KayKit =
    {
        new() { Name = "Skelett-Diener",  Anim = "skeleton_minion_walk",  HitAnim = "skeleton_minion_hit",  Color = new Color(235, 228, 205, 255), Hp = 6,   Speed = 55, Radius = 8,  Damage = 5,  Xp = 1,  MinWave = 1, Weight = 10, Directional = true },
        new() { Name = "Skelett-Schurke", Anim = "skeleton_rogue_run",    HitAnim = "skeleton_rogue_hit",   Color = new Color(225, 215, 190, 255), Hp = 7,   Speed = 95, Radius = 8,  Damage = 6,  Xp = 1,  MinWave = 2, Weight = 7,  Directional = true },
        new() { Name = "Skelett-Magier",  Anim = "skeleton_mage_walk",    HitAnim = "skeleton_mage_hit",    Color = new Color(200, 180, 230, 255), Hp = 12,  Speed = 60, Radius = 8,  Damage = 8,  Xp = 2,  MinWave = 3, Weight = 6,  Directional = true },
        new() { Name = "Skelett-Krieger", Anim = "skeleton_warrior_walk", HitAnim = "skeleton_warrior_hit", Color = new Color(240, 232, 210, 255), Hp = 26,  Speed = 45, Radius = 9,  Damage = 12, Xp = 3,  MinWave = 4, Weight = 5,  Directional = true },
        new() { Name = "Knochen-Koloss",  Anim = "skeleton_warrior_walk", HitAnim = "skeleton_warrior_hit", Color = new Color(250, 240, 215, 255), Hp = 160, Speed = 38, Radius = 17, Damage = 22, Xp = 15, MinWave = 4, Weight = 0,  Elite = true, Scale = 2f, Directional = true },
    };

    public static readonly string[] HeroNames = { "Ritter", "Barbar", "Magierin", "Schurkin", "Waldläuferin" };
    private static readonly string[] HeroKeys = { "knight", "barbarian", "mage", "rogue", "ranger" };

    public static readonly string[] StyleNames = { "Klarschnitt (Ashen Hollow)", "0x72 Pixel", "KayKit 3D" };
    public static EnemyDef[] Enemies { get; private set; } = Ashen;
    public static bool UsingKayKit { get; private set; }
    public static bool UsingAshen { get; private set; }
    /// <summary>Klarschnitt-Böden (Index = Tuning.Floor). 0 = alter Flachboden A aus Ashen Hollow.</summary>
    public static readonly string[] FloorNames = { "Flachboden A (alt)", "Moos (gedämpft)", "Staub", "Schiefer", "Asche-Moos" };
    public static EnemyDef Elite => Enemies.First(e => e.Elite);

    public static class Anims
    {
        public static ushort PlayerIdle, PlayerRun, Knife, Arrow, Orb, Floor, Wall;
        public static ushort[] Idle = new ushort[2], Run = new ushort[2], Knives = new ushort[2], Arrows = new ushort[2], Orbs = new ushort[2], Floors = new ushort[2];
        public static ushort[] AshenFloors = new ushort[FloorNames.Length];
        public static ushort[] HeroIdle = Array.Empty<ushort>(), HeroRun = Array.Empty<ushort>();
    }

    /// <summary>Grafikstil: 0 = Klarschnitt (Ashen Hollow), 1 = 0x72-Pixel, 2 = KayKit-3D. Gegner vorher entfernen.</summary>
    public static void Use(int style, Animations anims)
    {
        UsingKayKit = style == 2 && anims.Has(KayKit[0].AnimId);
        UsingAshen = style == 0 && anims.Has(Ashen[0].AnimId);
        Enemies = UsingKayKit ? KayKit : UsingAshen ? Ashen : Pixel;
        int s = UsingAshen ? 0 : 1;   // Messer, Münzen, Boden: KayKit nutzt die 0x72-Teile
        Anims.PlayerIdle = Anims.Idle[s]; Anims.PlayerRun = Anims.Run[s]; Anims.Knife = Anims.Knives[s]; Anims.Arrow = Anims.Arrows[s];
        Anims.Orb = Anims.Orbs[s]; Anims.Floor = Anims.Floors[s];
    }

    public static void Register(Animations anims)
    {
        Anims.Idle[1]   = anims.Register("knight_m_idle_anim", new Color(80, 140, 255, 255), 14);
        Anims.Run[1]    = anims.Register("knight_m_run_anim",  new Color(80, 140, 255, 255), 14, 12);
        Anims.Knives[1] = anims.Register("weapon_knife",       new Color(255, 240, 120, 255), 4);
        Anims.Arrows[1] = anims.Register("weapon_arrow",       new Color(255, 200, 80, 255), 4);
        Anims.Orbs[1]   = anims.Register("coin_anim",          new Color(120, 230, 255, 255), 4, 10);
        Anims.Floors[1] = anims.Register("floor_1",            new Color(40, 36, 46, 255), 16);
        // Klarschnitt: 2 Atlas-Pixel = 1 Sprite-Pixel, daher Maßstab 0.5
        Anims.Idle[0]   = anims.Register("ah_knight_idle",     new Color(210, 216, 219, 255), 14, 8, 0.5f);
        Anims.Run[0]    = anims.Register("ah_knight_run",      new Color(210, 216, 219, 255), 14, 10, 0.5f);
        Anims.Knives[0] = anims.Register("ah_knife",           new Color(210, 216, 219, 255), 4, 8, 0.5f);
        Anims.Arrows[0] = anims.Register("ah_bolt",            new Color(52, 244, 231, 255), 4, 8, 0.5f);
        Anims.Orbs[0]   = anims.Register("ah_coin",            new Color(207, 159, 48, 255), 4, 3, 0.5f);
        // Böden: 1 Atlas-Pixel = 1 Sprite-Pixel (ohne Kontur gebacken), daher Maßstab 1
        for (int i = 0; i < FloorNames.Length; i++)
            Anims.AshenFloors[i] = anims.Register($"ah_floor_{i}", new Color(98, 84, 72, 255), 16, 8, 1f);
        Anims.Floors[0] = Anims.AshenFloors[2];
        Anims.Wall      = anims.Register("ah_wall",            new Color(110, 114, 140, 255), 24, 8, 0.5f);
        foreach (var e in Ashen)
            e.AnimId = anims.Register(e.Anim, e.Color, e.Radius * 2, 8, 0.5f);
        foreach (var e in Pixel)
            e.AnimId = anims.Register(e.Anim, e.Color, e.Radius * 2, 10);

        const float kkScale = 0.42f;  // 64-px-Zellen → ~27 Weltpixel
        foreach (var e in KayKit)
        {
            e.AnimId = anims.RegisterDirectional(e.Anim, e.Color, e.Radius * 2, 10, kkScale * e.Scale);
            if (e.HitAnim != null) e.HitAnimId = anims.RegisterDirectional(e.HitAnim, e.Color, e.Radius * 2, 14, kkScale * e.Scale);
        }
        Anims.HeroIdle = new ushort[HeroKeys.Length];
        Anims.HeroRun = new ushort[HeroKeys.Length];
        for (int h = 0; h < HeroKeys.Length; h++)
        {
            Anims.HeroIdle[h] = anims.RegisterDirectional(HeroKeys[h] + "_idle", new Color(80, 140, 255, 255), 14, 8, kkScale);
            Anims.HeroRun[h] = anims.RegisterDirectional(HeroKeys[h] + "_run", new Color(80, 140, 255, 255), 14, 12, kkScale);
        }
    }
}

public sealed class Weapon
{
    public required string Name;
    public ushort Anim;
    public float Cooldown;          // Sekunden zwischen Schüssen
    public float Timer;
    public float Damage;
    public float ProjectileSpeed;
    public float Range;
    public float Life;
    public int Projectiles = 1;
    public float SpreadDeg = 10f;
    public int Pierce;

    public static Weapon Knife() => new() { Name = "Wurfmesser", Anim = Content.Anims.Knife, Cooldown = 0.45f, Damage = 5, ProjectileSpeed = 420, Range = 320, Life = 1.0f };
    public static Weapon Bow()   => new() { Name = "Bogen",      Anim = Content.Anims.Arrow, Cooldown = 0.9f,  Damage = 9, ProjectileSpeed = 560, Range = 420, Life = 1.2f, Pierce = 2 };
}
