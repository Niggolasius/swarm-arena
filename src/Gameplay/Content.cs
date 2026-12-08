using Raylib_cs;
using SwarmArena.Rendering;

namespace SwarmArena.Gameplay;

public sealed class EnemyDef
{
    public required string Name;
    public required string Anim;      // Atlas-Basisname(n), "|" trennt Alternativen
    public required Color Color;      // Platzhalterfarbe ohne Atlas
    public float Hp, Speed, Radius, Damage;
    public int Xp, MinWave, Weight;
    public bool Elite;
    public ushort AnimId;
}

public static class Content
{
    // Werte sind erste Schätzungen fürs Balancing, keine finalen Zahlen.
    public static readonly EnemyDef[] Enemies =
    {
        new() { Name = "Zombie",   Anim = "tiny_zombie_run_anim",  Color = new Color(110, 170, 90, 255),  Hp = 6,   Speed = 55,  Radius = 6,  Damage = 5,  Xp = 1,  MinWave = 1, Weight = 10 },
        new() { Name = "Goblin",   Anim = "goblin_run_anim",       Color = new Color(90, 200, 90, 255),   Hp = 8,   Speed = 75,  Radius = 6,  Damage = 6,  Xp = 1,  MinWave = 2, Weight = 8 },
        new() { Name = "Skelett",  Anim = "skelet_run_anim",       Color = new Color(220, 220, 210, 255), Hp = 14,  Speed = 50,  Radius = 6,  Damage = 8,  Xp = 2,  MinWave = 3, Weight = 6 },
        new() { Name = "Imp",      Anim = "imp_run_anim",          Color = new Color(230, 90, 60, 255),   Hp = 6,   Speed = 100, Radius = 6,  Damage = 5,  Xp = 1,  MinWave = 4, Weight = 6 },
        new() { Name = "Ork",      Anim = "orc_warrior_run_anim",  Color = new Color(60, 140, 60, 255),   Hp = 30,  Speed = 45,  Radius = 7,  Damage = 12, Xp = 3,  MinWave = 5, Weight = 4 },
        new() { Name = "Chort",    Anim = "chort_run_anim",        Color = new Color(160, 60, 160, 255),  Hp = 25,  Speed = 70,  Radius = 7,  Damage = 10, Xp = 3,  MinWave = 6, Weight = 4 },
        new() { Name = "Riese",    Anim = "big_zombie_run_anim",   Color = new Color(40, 110, 40, 255),   Hp = 150, Speed = 35,  Radius = 13, Damage = 20, Xp = 15, MinWave = 4, Weight = 0, Elite = true },
    };

    public static EnemyDef Elite => Enemies[^1];

    public static class Anims
    {
        public static ushort PlayerIdle, PlayerRun, Knife, Arrow, Orb, Floor;
    }

    public static void Register(Animations anims)
    {
        Anims.PlayerIdle = anims.Register("knight_m_idle_anim", new Color(80, 140, 255, 255), 14);
        Anims.PlayerRun  = anims.Register("knight_m_run_anim",  new Color(80, 140, 255, 255), 14, 12);
        Anims.Knife      = anims.Register("weapon_knife",       new Color(255, 240, 120, 255), 4);
        Anims.Arrow      = anims.Register("weapon_arrow",       new Color(255, 200, 80, 255), 4);
        Anims.Orb        = anims.Register("coin_anim",          new Color(120, 230, 255, 255), 4, 10);
        Anims.Floor      = anims.Register("floor_1",            new Color(40, 36, 46, 255), 16);
        foreach (var e in Content.Enemies)
            e.AnimId = anims.Register(e.Anim, e.Color, e.Radius * 2, 10);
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
