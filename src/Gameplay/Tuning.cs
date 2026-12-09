using System.Reflection;
using System.Text.Json;

namespace SwarmArena.Gameplay;

/// <summary>
/// Alle live veränderbaren Werte an einer Stelle. Das Regler-Panel schreibt direkt hier hinein,
/// die Systeme lesen jeden Frame. Speichern/Laden als tuning.json neben der .exe.
/// </summary>
public sealed class Tuning
{
    // ---- Grafik
    public int ArtStyle = 0;              // 0 = Klarschnitt (Ashen Hollow), 1 = 0x72-Pixel, 2 = KayKit-3D
    public bool Shadows = true;
    public int Floor = 1;   // Klarschnitt-Boden, siehe Content.FloorNames           // Klarschnitt: Schatten nach unten rechts (Licht oben links)
    public int Hero;                      // Index in Content.HeroNames

    // ---- Spiel
    public float TimeScale = 1f;
    public bool Paused;
    public float ArenaSize = 3000f;
    public float Zoom = 2f;               // Mausrad
    public float WaveBaseDuration = 20f;
    public float WaveDurationPerWave = 5f;

    // ---- Spawning
    public float SpawnBase = 3f;          // Gegner pro Sekunde in Welle 1
    public float SpawnPerWave = 2.5f;     // + pro Welle
    public float SpawnRateMult = 1f;
    public int SpawnGroupSize = 1;        // Gegner pro Spawn-Ereignis (Rudel)
    public float SpawnMinDistance = 280f;
    public int MaxEnemies = 3000;         // Deckel im normalen Modus
    public float EliteChance = 0.02f;

    // ---- Gegner
    public float EnemySpeedMult = 1f;
    public float EnemyHpMult = 1f;
    public float EnemyHpPerWave = 0.25f;
    public float EnemyDamageMult = 1f;
    public bool Separation = true;
    public float SeparationStrength = 0.5f;

    // ---- Spieler
    public float PlayerSpeed = 150f;
    public float PlayerMaxHp = 100f;
    public bool GodMode;
    public float PickupRadius = 60f;
    public float InvulnTime = 0.5f;

    // ---- Waffen
    public float DamageMult = 1f;
    public float FireRateMult = 1f;
    public float ProjectileSpeedMult = 1f;
    public float RangeMult = 1f;
    public float ProjectileScale = 1f;
    public int ExtraProjectiles;
    public int ExtraPierce;
    public float CritChance = 0.1f;
    public float CritMult = 2.5f;

    // ---- Gamefeel: Treffer
    public float Knockback = 140f;        // px/s Impuls pro Treffer
    public float KnockbackDecay = 10f;
    public float HitFlashTime = 0.09f;
    public float Squash = 1f;
    public bool DamageNumbers = true;
    public float DamageNumberScale = 1f;
    public float NumberMergePx = 36f;      // Bildschirm-Pixel: Treffer in diesem Umkreis werden zu einer Zahl addiert (0 = aus)
    public float NumberMergeTime = 0.3f;   // so lange nimmt eine Zahl noch Treffer auf

    // ---- Gamefeel: Tod
    public int ParticlesPerKill = 14;
    public int DeathPieces = 1;           // 1 = Ragdoll am Stück, 2-3 = zerplatzt in Stücke
    public float CorpseUpSpeed = 220f;    // Höhe des Hochschleuderns
    public float ParticleSpeed = 220f;
    public float ParticleLife = 0.45f;
    public float ParticleSize = 3f;
    public int SparksPerHit = 4;
    public float CorpseLife = 0.6f;       // 0 = keine wegfliegenden Leichen
    public float CorpseSpeed = 260f;
    public float CorpseSpin = 900f;       // Grad/s

    // ---- Animation
    public float AnimSpeedMult = 1f;
    public float SpriteScale = 1f;
    public float WalkBob = 1.5f;          // px
    public float WalkWobble = 6f;         // Grad

    // ---- Sound
    public bool Sound = true;
    public float Volume = 0.6f;
    public float PitchVariance = 0.12f;

    // ---- Stress / Sandbox
    public int StressTarget = 20000;
    public bool RenderEnemies = true;
    public bool Sandbox;                  // keine Wellen, kein Auto-Spawn
    public bool FreezeEnemies;
    public bool EnemiesDealDamage = true;
    public int BrushCount = 50;           // Gegner pro Klick
    public float BrushRadius = 80f;
    public int BrushType = -1;            // -1 = zufällig gemischt

    // ---- Kamera / Debug
    public bool FollowPlayer = true;
    public bool ShowHitboxes;
    public bool ShowGrid;
    public bool ShowHud = true;

    // ------------------------------------------------------------ Persistenz

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, WriteIndented = true };
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "tuning.json");

    public void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));

    public bool Load()
    {
        if (!File.Exists(FilePath)) return false;
        try
        {
            var loaded = JsonSerializer.Deserialize<Tuning>(File.ReadAllText(FilePath), Json);
            if (loaded is null) return false;
            CopyFrom(loaded);
            return true;
        }
        catch (JsonException) { return false; }
    }

    public void ResetToDefaults() => CopyFrom(new Tuning());

    private void CopyFrom(Tuning other)
    {
        foreach (var f in typeof(Tuning).GetFields(BindingFlags.Public | BindingFlags.Instance))
            f.SetValue(this, f.GetValue(other));
    }
}
