using System.Numerics;
using Arch.Core;

namespace SwarmArena.Core;

// Reine Daten-Structs. Keine Referenztypen, damit Arch sie dicht in Chunks packt.

public struct Position { public Vector2 Value; public Position(Vector2 v) => Value = v; }

public struct Velocity { public Vector2 Value; public Velocity(Vector2 v) => Value = v; }

public struct Enemy
{
    public byte Type;        // Index in EnemyDefs.All
    public float Hp;
    public float Speed;
    public float Radius;
    public float Damage;
    public float HitFlash;   // Sekunden, solange weiß geblitzt wird
    public float Squash;     // 1 direkt nach Treffer, klingt auf 0 ab
    public Vector2 Knock;    // Knockback-Geschwindigkeit, klingt ab
}

public struct Projectile
{
    public float Damage;
    public float Life;
    public float Radius;
    public int Pierce;       // wie viele Gegner zusätzlich durchschlagen werden
    public Entity LastHit;   // verhindert Mehrfachtreffer am selben Gegner
}

public struct XpOrb { public int Value; }

/// <summary>Was gezeichnet wird. Frame wird aus globaler Zeit + Offset berechnet,
/// dadurch braucht es kein Animations-Update pro Entity.</summary>
public struct Sprite
{
    public ushort Anim;
    public float AnimOffset;
    public bool FlipX;
}
