using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using Raylib_cs;
using SwarmArena.Audio;
using SwarmArena.Core;
using SwarmArena.Rendering;

namespace SwarmArena.Gameplay;

public enum GameState { Playing, Intermission, GameOver }

/// <summary>Werte aus Level-ups. Basiswerte kommen aus <see cref="Tuning"/>.</summary>
public sealed class Player
{
    public Vector2 Pos, Facing = new(0, 1);
    public float Hp, Invuln, HurtFlash;
    public float DamageMult = 1, AttackSpeedMult = 1, SpeedMult = 1, PickupMult = 1, BonusHp;
    public int ExtraProjectiles, ExtraPierce;
    public int Level = 1, Xp, XpToNext = 12, PendingLevelUps;
    public bool Moving;
    public const float Radius = 6;
}

/// <summary>
/// Spielzustand und alle Systeme. Hot Path: Chunk-Iteration über Arch-Queries,
/// SoA-Arrays für Gegner + Spatial Grid, strukturelle Änderungen gesammelt am Frame-Ende.
/// </summary>
public sealed class Game : IDisposable
{
    public const float MaxArena = 8000f;
    private const int MaxNeighborChecks = 16;   // max. Überlappungen pro Gegner
    private const int MaxNeighborScans = 64;    // max. geprüfte Kandidaten pro Gegner (dichte Klumpen)
    private const int MaxOrbs = 6000;
    public const int MaxEnemiesHard = 100000;
    private const int MaxKillFxPerFrame = 60;   // volle Todeseffekte pro Frame, Rest nur Partikel-light
    private const int MaxHitFxPerFrame = 80;

    public readonly Tuning T = new();
    private readonly World _world = World.Create();
    private readonly SpatialGrid _grid = new(MaxArena, MaxArena, 32);
    private readonly QueryDescription _enemyQ = new QueryDescription().WithAll<Position, Velocity, Enemy, Sprite>();
    private readonly QueryDescription _projQ = new QueryDescription().WithAll<Position, Velocity, Projectile, Sprite>();
    private readonly QueryDescription _orbQ = new QueryDescription().WithAll<Position, XpOrb, Sprite>();

    // SoA-Snapshot der Gegner, Index = Iterationsreihenfolge im Frame
    private Vector2[] _ePos = new Vector2[4096];
    private Vector2[] _ePush = new Vector2[4096];
    private Vector2[] _eKnock = new Vector2[4096];
    private float[] _eRad = new float[4096];
    private float[] _eHp = new float[4096];
    private float[] _eDmg = new float[4096];
    private byte[] _eCrit = new byte[4096];
    private Entity[] _eEnt = new Entity[4096];
    private Vector2[] _sPos = new Vector2[4096];   // zellensortierte Kopie für Separation
    private float[] _sRad = new float[4096];
    private int _eCount;
    private readonly Action<int> _separateRow;

    private readonly List<Entity> _toDestroy = new(8192);
    private readonly List<(Vector2 Pos, int Xp)> _orbSpawns = new(8192);

    private readonly Random _rng = new(1234);
    private List<SpriteAtlas> _atlases = new();
    private string _atlasStatus = "";
    private readonly Animations _anims = new();
    private readonly Effects _fx = new();
    private readonly Sfx _sfx;
    private readonly Hud _hud;
    private Shader _flashShader;
    private bool _flashShaderOk;

    public Player Player { get; private set; } = new();
    public readonly List<Weapon> Weapons = new(6);
    public GameState State;
    public int Wave;
    public float WaveTime, WaveDuration, Intermission;
    private float _spawnAccumulator, _time, _pickupCombo, _pickupComboTimer;
    private int _killFxThisFrame, _hitFxThisFrame;

    public bool StressMode;
    public int EnemyCount, ProjectileCount, OrbCount, KillsTotal;
    public int ParticleCount => _fx.ParticleCount;
    public int CorpseCount => _fx.CorpseCount;
    public double SimMs, DrawMs;
    private readonly Stopwatch _sw = new();
    private bool _stepOnce;

    // Kamera
    public Camera2D Camera;
    private Vector2 _camPos;
    public bool PointerOverUi;   // vom Panel gesetzt
    public int UiLeft;           // Breite des offenen Panels, HUD rückt nach rechts

    public LevelUpChoice LevelUp { get; }
    public string AtlasStatus => _atlasStatus;
    public float ArenaW => T.ArenaSize;
    public float ArenaH => T.ArenaSize;

    public Game(string assetsDir, bool loadTuning = true)
    {
        _separateRow = SeparateRow;   // Delegate einmal anlegen, nicht pro Frame
        if (loadTuning) T.Load();
        Content.Register(_anims);
        _atlases = SpriteAtlas.LoadAll(assetsDir, out _atlasStatus);
        _anims.Resolve(_atlases);
        Content.Use(T.ArtStyle, _anims);
        _sfx = new Sfx();
        _hud = new Hud(this);
        LevelUp = new LevelUpChoice(this, _rng);
        _flashShader = Raylib.LoadShaderFromMemory(null, FlashFs);
        Effects.InitShadowTex();
        _flashShaderOk = Raylib.IsShaderValid(_flashShader);
        Reset();
    }

    // Weiße Silhouette: Farbe = Weiß, Alpha = Textur-Alpha × Vertex-Alpha
    private const string FlashFs = """
        #version 330
        in vec2 fragTexCoord;
        in vec4 fragColor;
        uniform sampler2D texture0;
        out vec4 finalColor;
        void main() {
            vec4 t = texture(texture0, fragTexCoord);
            finalColor = vec4(1.0, 1.0, 1.0, t.a * fragColor.a);
        }
        """;

    public void Reset()
    {
        _world.Clear();
        _fx.Clear();
        Player = new Player { Pos = new Vector2(ArenaW / 2, ArenaH / 2) };
        Player.Hp = MaxHp;
        _camPos = Player.Pos;
        Weapons.Clear();
        Weapons.Add(Weapon.Knife());
        Wave = 0;
        KillsTotal = 0;
        StartNextWave();
    }

    public float MaxHp => T.PlayerMaxHp + Player.BonusHp;

    private void StartNextWave()
    {
        Wave++;
        WaveTime = 0;
        WaveDuration = MathF.Min(T.WaveBaseDuration + T.WaveDurationPerWave * (Wave - 1), 120);
        _spawnAccumulator = 0;
        State = GameState.Playing;
    }

    // ------------------------------------------------------------------ Debug-Aktionen (Panel)

    public void SetStressMode(bool on)
    {
        StressMode = on;
        if (!on) _world.Destroy(in _enemyQ);
    }

    public void KillAllEnemies()
    {
        // Echte Tode mit allen Effekten: jedem Gegner tödlichen Schaden geben
        foreach (ref var chunk in _world.Query(in _enemyQ))
        {
            var en = chunk.GetSpan<Enemy>();
            for (int k = 0; k < chunk.Count; k++) { en[k].Hp = -1; }
        }
    }

    public void ClearEnemies() => _world.Destroy(in _enemyQ);

    /// <summary>Grafikstil live wechseln. Gegner-IDs hängen am Stil, deshalb werden Gegner und Effekte geleert.</summary>
    public void SetArtStyle(int style)
    {
        T.ArtStyle = style;
        _world.Destroy(in _enemyQ);
        _world.Destroy(in _orbQ);
        _fx.Clear();
        Content.Use(style, _anims);
        foreach (var w in Weapons) w.Anim = w.Name == "Bogen" ? Content.Anims.Arrow : Content.Anims.Knife;
    }
    public void ClearEffects() => _fx.Clear();
    public void SkipWave() { if (State == GameState.Playing) EndWave(); }
    public void GiveLevel() { Player.PendingLevelUps++; Player.Level++; }
    public void Heal() => Player.Hp = MaxHp;
    public void Step() => _stepOnce = true;

    public void SpawnRing(int count, float radius)
    {
        for (int i = 0; i < count; i++)
        {
            float a = i / (float)count * MathF.Tau;
            var p = Player.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (radius + _rng.NextSingle() * 40f);
            SpawnEnemy(PickEnemy(T.BrushType), ClampArena(p));
        }
    }

    public void SpawnAt(Vector2 center, int count, float radius, int type)
    {
        for (int i = 0; i < count && EnemyCount + i < MaxEnemiesHard; i++)
        {
            float a = _rng.NextSingle() * MathF.Tau, r = MathF.Sqrt(_rng.NextSingle()) * radius;
            SpawnEnemy(PickEnemy(type), ClampArena(center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r));
        }
    }

    // ------------------------------------------------------------------ Update

    public void Update(float realDt)
    {
        _sw.Restart();
        _sfx.BeginFrame();
        _killFxThisFrame = _hitFxThisFrame = 0;
        HandleInput(realDt);

        bool paused = T.Paused && !_stepOnce;
        float dt = paused ? 0f : (_stepOnce ? 1f / 60f : realDt * T.TimeScale);
        _stepOnce = false;

        if (dt > 0f) Simulate(dt);
        UpdateCamera(realDt);

        SimMs = _sw.Elapsed.TotalMilliseconds;
    }

    private void Simulate(float dt)
    {
        _time += dt;

        if (State == GameState.GameOver)
        {
            _fx.Update(dt);
            CountEntities();
            return;
        }

        if (State == GameState.Intermission)
        {
            if (Player.PendingLevelUps > 0) LevelUp.Update();
            else if ((Intermission -= dt) <= 0) StartNextWave();
        }

        UpdatePlayer(dt);
        if (State == GameState.Playing) UpdateSpawner(dt);

        GatherEnemies();
        if (T.Separation) ComputeSeparation();
        UpdateProjectiles(dt);
        WritebackEnemies(dt);
        if (State == GameState.Playing) UpdateWeapons(dt);
        UpdateOrbs(dt);
        ApplyStructuralChanges();
        _fx.Update(dt);
        CountEntities();

        if (State == GameState.Playing && !StressMode && !T.Sandbox && (WaveTime += dt) >= WaveDuration) EndWave();
    }

    private void HandleInput(float realDt)
    {
        if (Raylib.IsKeyPressed(KeyboardKey.F1)) SetStressMode(!StressMode);
        if (Raylib.IsKeyPressed(KeyboardKey.F2)) T.RenderEnemies = !T.RenderEnemies;
        if (Raylib.IsKeyPressed(KeyboardKey.F3)) T.Separation = !T.Separation;
        if (Raylib.IsKeyPressed(KeyboardKey.P)) T.Paused = !T.Paused;
        if (Raylib.IsKeyPressed(KeyboardKey.Period)) Step();
        if (Raylib.IsKeyPressed(KeyboardKey.K)) KillAllEnemies();
        if (Raylib.IsKeyPressed(KeyboardKey.C)) T.FollowPlayer = !T.FollowPlayer;
        if (Raylib.IsKeyPressed(KeyboardKey.H)) T.ShowHud = !T.ShowHud;
        if (State == GameState.GameOver && Raylib.IsKeyPressed(KeyboardKey.R)) Reset();
        if (Raylib.IsKeyPressed(KeyboardKey.PageUp) || Raylib.IsKeyPressed(KeyboardKey.KpAdd))
            T.StressTarget = Math.Min(T.StressTarget + 5000, MaxEnemiesHard);
        if (Raylib.IsKeyPressed(KeyboardKey.PageDown) || Raylib.IsKeyPressed(KeyboardKey.KpSubtract))
            T.StressTarget = Math.Max(T.StressTarget - 5000, 0);

        if (PointerOverUi) return;

        // Zoom am Mauszeiger
        float wheel = Raylib.GetMouseWheelMove();
        if (wheel != 0)
        {
            var before = Raylib.GetScreenToWorld2D(Raylib.GetMousePosition(), Camera);
            T.Zoom = Math.Clamp(T.Zoom * MathF.Pow(1.15f, wheel), 0.1f, 12f);
            if (!T.FollowPlayer)
            {
                Camera.Zoom = T.Zoom;
                var after = Raylib.GetScreenToWorld2D(Raylib.GetMousePosition(), Camera);
                _camPos += before - after;
            }
        }

        // Kamera ziehen (rechte/mittlere Maustaste) → freie Kamera
        if (Raylib.IsMouseButtonDown(MouseButton.Right) || Raylib.IsMouseButtonDown(MouseButton.Middle))
        {
            var d = Raylib.GetMouseDelta();
            if (d != Vector2.Zero) { T.FollowPlayer = false; _camPos -= d / Camera.Zoom; }
        }

        // Spawn-Pinsel: Linksklick, mit Shift gedrückt halten = Dauerfeuer
        bool shift = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);
        if (Raylib.IsMouseButtonPressed(MouseButton.Left) || (shift && Raylib.IsMouseButtonDown(MouseButton.Left)))
        {
            var world = Raylib.GetScreenToWorld2D(Raylib.GetMousePosition(), Camera);
            int n = shift ? Math.Max(1, (int)(T.BrushCount * realDt * 10f)) : T.BrushCount;
            SpawnAt(world, n, T.BrushRadius, T.BrushType);
        }
    }

    private void UpdateCamera(float realDt)
    {
        if (T.FollowPlayer)
            _camPos = Vector2.Lerp(_camPos, Player.Pos, 1f - MathF.Exp(-12f * realDt));
        Camera = new Camera2D(new Vector2(Raylib.GetScreenWidth() / 2f, Raylib.GetScreenHeight() / 2f), _camPos, 0f, T.Zoom);
    }

    private void EndWave()
    {
        _world.Destroy(in _enemyQ);
        _world.Destroy(in _projQ);
        State = GameState.Intermission;
        Intermission = 3f;
    }

    private void UpdatePlayer(float dt)
    {
        var p = Player;
        Vector2 dir = Vector2.Zero;
        if (Raylib.IsKeyDown(KeyboardKey.W) || Raylib.IsKeyDown(KeyboardKey.Up)) dir.Y -= 1;
        if (Raylib.IsKeyDown(KeyboardKey.S) || Raylib.IsKeyDown(KeyboardKey.Down)) dir.Y += 1;
        if (Raylib.IsKeyDown(KeyboardKey.A) || Raylib.IsKeyDown(KeyboardKey.Left)) dir.X -= 1;
        if (Raylib.IsKeyDown(KeyboardKey.D) || Raylib.IsKeyDown(KeyboardKey.Right)) dir.X += 1;
        p.Moving = dir != Vector2.Zero;
        if (p.Moving)
        {
            dir = Vector2.Normalize(dir);
            p.Pos += dir * T.PlayerSpeed * p.SpeedMult * dt;
            p.Facing = dir;
        }
        p.Pos = Vector2.Clamp(p.Pos, new Vector2(16), new Vector2(ArenaW - 16, ArenaH - 16));
        if (p.Hp > MaxHp) p.Hp = MaxHp;
        if (p.Invuln > 0) p.Invuln -= dt;
        if (p.HurtFlash > 0) p.HurtFlash -= dt;
        if ((_pickupComboTimer -= dt) <= 0) _pickupCombo = 0;
    }

    private void UpdateSpawner(float dt)
    {
        if (StressMode)
        {
            int missing = Math.Min(T.StressTarget - EnemyCount, 5000); // max. 5000 pro Frame
            for (int i = 0; i < missing; i++) SpawnEnemy(PickEnemy(-1), RandomSpawnPos(200));
            return;
        }
        if (T.Sandbox) return;

        float ramp = 0.5f + WaveTime / WaveDuration;                         // 0.5x → 1.5x innerhalb der Welle
        float rate = (T.SpawnBase + T.SpawnPerWave * (Wave - 1)) * ramp * T.SpawnRateMult;
        _spawnAccumulator += rate * dt;
        while (_spawnAccumulator >= 1f && EnemyCount < T.MaxEnemies)
        {
            _spawnAccumulator -= T.SpawnGroupSize;
            var center = RandomSpawnPos(T.SpawnMinDistance);
            for (int g = 0; g < T.SpawnGroupSize; g++)
            {
                var def = Wave >= 4 && _rng.NextSingle() < T.EliteChance ? Content.Elite : PickEnemy(-1);
                var off = new Vector2(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f) * (12f * MathF.Sqrt(T.SpawnGroupSize));
                SpawnEnemy(def, ClampArena(center + off));
            }
        }
        if (_spawnAccumulator > 1f) _spawnAccumulator = 1f;   // kein Nachhol-Schwall wenn am Deckel
    }

    /// <summary>type -1 = gewichtet nach Welle, sonst fester Index in Content.Enemies.</summary>
    private EnemyDef PickEnemy(int type)
    {
        if (type >= 0 && type < Content.Enemies.Length) return Content.Enemies[type];
        int wave = StressMode || T.Sandbox || type == -2 ? 99 : Wave, total = 0;
        foreach (var e in Content.Enemies) if (!e.Elite && e.MinWave <= wave) total += e.Weight;
        int roll = _rng.Next(Math.Max(total, 1));
        foreach (var e in Content.Enemies)
        {
            if (e.Elite || e.MinWave > wave) continue;
            if ((roll -= e.Weight) < 0) return e;
        }
        return Content.Enemies[0];
    }

    private Vector2 ClampArena(Vector2 p) => Vector2.Clamp(p, new Vector2(16), new Vector2(ArenaW - 16, ArenaH - 16));

    private Vector2 RandomSpawnPos(float minDistToPlayer)
    {
        for (int tries = 0; tries < 6; tries++)
        {
            var p = new Vector2(16 + _rng.NextSingle() * (ArenaW - 32), 16 + _rng.NextSingle() * (ArenaH - 32));
            if (Vector2.DistanceSquared(p, Player.Pos) >= minDistToPlayer * minDistToPlayer) return p;
        }
        float a = _rng.NextSingle() * MathF.Tau;
        return ClampArena(Player.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * minDistToPlayer);
    }

    private void SpawnEnemy(EnemyDef def, Vector2 pos)
    {
        int idx = Array.IndexOf(Content.Enemies, def);
        float hpScale = T.EnemyHpMult * (StressMode || T.Sandbox ? 1f : 1f + T.EnemyHpPerWave * (Wave - 1));
        _world.Create(
            new Position(pos),
            new Velocity(Vector2.Zero),
            new Enemy { Type = (byte)idx, Hp = def.Hp * hpScale, Speed = def.Speed * (0.9f + 0.2f * _rng.NextSingle()), Radius = def.Radius, Damage = def.Damage },
            new Sprite { Anim = def.AnimId, AnimOffset = _rng.NextSingle() * 8f });
    }

    // ---- Gegner: Snapshot → Grid → Separation → Treffer → Rückschreiben

    private void GatherEnemies()
    {
        int n = _world.CountEntities(in _enemyQ);
        EnsureCapacity(n);
        int i = 0;
        foreach (ref var chunk in _world.Query(in _enemyQ))
        {
            var pos = chunk.GetSpan<Position>();
            var en = chunk.GetSpan<Enemy>();
            var ents = chunk.Entities;
            for (int k = 0; k < chunk.Count; k++, i++)
            {
                _ePos[i] = pos[k].Value;
                _eRad[i] = en[k].Radius;
                _eHp[i] = en[k].Hp;
                _eEnt[i] = ents[k];
            }
        }
        _eCount = i;
        Array.Clear(_eDmg, 0, i);
        Array.Clear(_ePush, 0, i);
        Array.Clear(_eKnock, 0, i);
        Array.Clear(_eCrit, 0, i);
        _grid.Build(new ReadOnlySpan<Vector2>(_ePos, 0, i));
    }

    private void EnsureCapacity(int n)
    {
        if (_ePos.Length >= n) return;
        int cap = Math.Max(n, _ePos.Length * 2);
        Array.Resize(ref _ePos, cap); Array.Resize(ref _ePush, cap); Array.Resize(ref _eRad, cap);
        Array.Resize(ref _eHp, cap); Array.Resize(ref _eDmg, cap); Array.Resize(ref _eEnt, cap);
        Array.Resize(ref _eKnock, cap); Array.Resize(ref _eCrit, cap);
        _sPos = new Vector2[cap]; _sRad = new float[cap];
    }

    /// <summary>
    /// Separation auf zellensortierten Kopien (sPos/sRad), damit Nachbarscans linear im Speicher laufen.
    /// Parallel über Grid-Zeilen: jede Zeile liest nur und schreibt ausschließlich _ePush ihrer eigenen Elemente.
    /// </summary>
    private void ComputeSeparation()
    {
        var items = _grid.Items;
        for (int s = 0; s < _eCount; s++)
        {
            int i = items[s];
            _sPos[s] = _ePos[i];
            _sRad[s] = _eRad[i];
        }
        if (_eCount > 2000) Parallel.For(0, _grid.Rows, _separateRow);
        else for (int y = 0; y < _grid.Rows; y++) SeparateRow(y);
    }

    private void SeparateRow(int cy)
    {
        var items = _grid.Items;
        var sPos = _sPos; var sRad = _sRad;
        for (int cx = 0; cx < _grid.Cols; cx++)
        {
            var (start, end) = _grid.Range(cx, cy);
            for (int s = start; s < end; s++)
            {
                Vector2 p = sPos[s];
                float r = sRad[s];
                int overlaps = 0, scanned = 0;
                Vector2 push = Vector2.Zero;

                for (int y = Math.Max(cy - 1, 0); y <= Math.Min(cy + 1, _grid.Rows - 1); y++)
                for (int x = Math.Max(cx - 1, 0); x <= Math.Min(cx + 1, _grid.Cols - 1); x++)
                {
                    var (a, b) = _grid.Range(x, y);
                    for (int t = a; t < b; t++)
                    {
                        if (t == s) continue;
                        if (++scanned > MaxNeighborScans) goto done;
                        Vector2 d = p - sPos[t];
                        float min = r + sRad[t];
                        float d2 = d.LengthSquared();
                        if (d2 >= min * min) continue;
                        if (d2 < 1e-4f)
                            push += new Vector2((s & 1) == 0 ? 0.5f : -0.5f, (s & 2) == 0 ? 0.5f : -0.5f);
                        else
                        {
                            float dist = MathF.Sqrt(d2);
                            push += d * ((min - dist) / dist);
                        }
                        if (++overlaps >= MaxNeighborChecks) goto done;
                    }
                }
                done:
                _ePush[items[s]] = push;
            }
        }
    }

    private void UpdateProjectiles(float dt)
    {
        foreach (ref var chunk in _world.Query(in _projQ))
        {
            var pos = chunk.GetSpan<Position>();
            var vel = chunk.GetSpan<Velocity>();
            var prj = chunk.GetSpan<Projectile>();
            var ents = chunk.Entities;
            for (int k = 0; k < chunk.Count; k++)
            {
                ref var pr = ref prj[k];
                ref var p = ref pos[k].Value;
                pr.Life -= dt;
                p += vel[k].Value * dt;
                if (pr.Life <= 0 || p.X < 0 || p.Y < 0 || p.X > ArenaW || p.Y > ArenaH)
                {
                    _toDestroy.Add(ents[k]);
                    continue;
                }
                if (HitEnemies(ref pr, p, vel[k].Value)) _toDestroy.Add(ents[k]);
            }
        }
    }

    /// <returns>true, wenn das Projektil verbraucht ist.</returns>
    private bool HitEnemies(ref Projectile pr, Vector2 p, Vector2 vel)
    {
        int cx = _grid.CellX(p.X), cy = _grid.CellY(p.Y);
        float radius = pr.Radius * T.ProjectileScale;
        for (int y = Math.Max(cy - 1, 0); y <= Math.Min(cy + 1, _grid.Rows - 1); y++)
        for (int x = Math.Max(cx - 1, 0); x <= Math.Min(cx + 1, _grid.Cols - 1); x++)
        {
            foreach (int j in _grid.Cell(x, y))
            {
                if (_eHp[j] - _eDmg[j] <= 0) continue;                 // in diesem Frame schon tot
                if (_eEnt[j] == pr.LastHit) continue;                  // Durchschlag: nicht zweimal denselben
                float min = radius + _eRad[j];
                if (Vector2.DistanceSquared(p, _ePos[j]) >= min * min) continue;

                bool crit = _rng.NextSingle() < T.CritChance;
                float dmg = pr.Damage * (crit ? T.CritMult : 1f);
                _eDmg[j] += dmg;
                var dir = vel.LengthSquared() > 0 ? Vector2.Normalize(vel) : Vector2.UnitX;
                _eKnock[j] += dir * T.Knockback * (crit ? 1.8f : 1f);
                if (crit) _eCrit[j] = 1;
                pr.LastHit = _eEnt[j];
                OnHit(_ePos[j], dir, dmg, crit, _eHp[j] - _eDmg[j] <= 0);
                if (--pr.Pierce < 0) return true;
            }
        }
        return false;
    }

    private void OnHit(Vector2 pos, Vector2 dir, float dmg, bool crit, bool lethal)
    {
        if (_hitFxThisFrame++ >= MaxHitFxPerFrame) return;
        _fx.Burst(pos - dir * 4f, dir, T.SparksPerHit * (crit ? 2 : 1), T.ParticleSpeed * 0.9f, 0.16f, T.ParticleSize * 0.8f,
                  crit ? new Color(255, 220, 80, 255) : new Color(255, 245, 210, 255), 70f);
        if (T.DamageNumbers) _fx.Number(pos, dmg, crit ? (byte)2 : lethal ? (byte)1 : (byte)0, T.NumberMergePx / MathF.Max(Camera.Zoom, 0.05f), T.NumberMergeTime);
        if (!lethal && T.Sound) _sfx.Play(crit ? SfxId.Crit : SfxId.Hit, T.Volume * (crit ? 0.8f : 0.45f), 1f, T.PitchVariance);
    }

    private void WritebackEnemies(float dt)
    {
        var player = Player;
        bool canHurt = !StressMode && !T.GodMode && T.EnemiesDealDamage;
        float speedMult = T.FreezeEnemies ? 0f : T.EnemySpeedMult;
        float knockDecay = MathF.Exp(-T.KnockbackDecay * dt);
        float sep = T.SeparationStrength;
        float flashDecay = dt;
        int i = 0;
        foreach (ref var chunk in _world.Query(in _enemyQ))
        {
            var pos = chunk.GetSpan<Position>();
            var vel = chunk.GetSpan<Velocity>();
            var en = chunk.GetSpan<Enemy>();
            var spr = chunk.GetSpan<Sprite>();
            var ents = chunk.Entities;
            for (int k = 0; k < chunk.Count; k++, i++)
            {
                ref var e = ref en[k];
                ref var p = ref pos[k].Value;

                Vector2 toPlayer = player.Pos - p;
                float len = toPlayer.Length();
                Vector2 v = len > 0.001f ? toPlayer * (e.Speed * speedMult / len) : Vector2.Zero;
                e.Knock = e.Knock * knockDecay + _eKnock[i];
                // Solange der Knockback stark ist, läuft der Gegner nicht gegen ihn an
                float stagger = Math.Clamp(e.Knock.Length() / 60f, 0f, 1f);
                vel[k].Value = v;
                p += (v * (1f - stagger) + e.Knock) * dt + _ePush[i] * sep;
                p = Vector2.Clamp(p, new Vector2(8), new Vector2(ArenaW - 8, ArenaH - 8));
                if (v.X != 0) spr[k].FlipX = v.X < 0;

                if (_eDmg[i] > 0)
                {
                    e.Hp -= _eDmg[i];
                    e.HitFlash = T.HitFlashTime;
                    e.Squash = 1f;
                }
                else
                {
                    if (e.HitFlash > 0) e.HitFlash -= flashDecay;
                    if (e.Squash > 0) e.Squash = MathF.Max(0, e.Squash - dt * 7f);
                }

                if (e.Hp <= 0)
                {
                    _toDestroy.Add(ents[k]);
                    _orbSpawns.Add((p, Content.Enemies[e.Type].Xp));
                    OnKill(in e, in spr[k], p, e.Knock, _eCrit[i] != 0);
                    continue;
                }

                if (canHurt && len < e.Radius + Player.Radius + 2) DamagePlayer(e.Damage * T.EnemyDamageMult, -toPlayer);
            }
        }
        Debug.Assert(i == _eCount, "Iterationsreihenfolge hat sich zwischen Gather und Writeback geändert");
    }

    private void OnKill(in Enemy e, in Sprite s, Vector2 pos, Vector2 knock, bool crit)
    {
        KillsTotal++;
        var def = Content.Enemies[e.Type];
        var dir = knock.LengthSquared() > 1f ? Vector2.Normalize(knock) : Vector2.Normalize(pos - Player.Pos + new Vector2(0.01f));
        bool full = _killFxThisFrame++ < MaxKillFxPerFrame;
        int particles = full ? T.ParticlesPerKill : Math.Min(3, T.ParticlesPerKill);
        float boost = crit ? 1.5f : 1f;
        // Hauptwolke in Schussrichtung + kleiner Ring
        _fx.Burst(pos, dir, particles, T.ParticleSpeed * boost, T.ParticleLife, T.ParticleSize, def.Color, 100f);
        if (full) _fx.Burst(pos, dir, particles / 3, T.ParticleSpeed * 0.5f, T.ParticleLife * 0.7f, T.ParticleSize * 0.7f, new Color(255, 250, 235, 255));

        // KayKit: getroffene Pose (letzter Hit-Frame) fliegt weg, Blick zum Schützen
        bool hasHit = def.HitAnimId != ushort.MaxValue && _anims.Has(def.HitAnimId);
        var anim = _anims[_anims.ForDirection(hasHit ? def.HitAnimId : s.Anim, -dir)];
        float frame = hasHit ? anim.Frames.Length - 1 : _time * anim.Fps * T.AnimSpeedMult + s.AnimOffset;
        _fx.Kill(pos, dir, anim, frame, s.FlipX,
                 crit ? Math.Max(T.DeathPieces, 2) : T.DeathPieces,
                 T.CorpseSpeed * boost, T.CorpseUpSpeed * boost, T.CorpseSpin, T.CorpseLife);

        if (full && T.Sound) _sfx.Play(SfxId.Kill, T.Volume * (crit ? 1f : 0.7f), def.Elite ? 0.7f : 1f, T.PitchVariance);
    }

    private void DamagePlayer(float dmg, Vector2 fromDir)
    {
        var p = Player;
        if (p.Invuln > 0 || State != GameState.Playing) return;
        p.Hp -= dmg;
        p.Invuln = T.InvulnTime;
        p.HurtFlash = 0.25f;
        if (T.Sound) _sfx.Play(SfxId.PlayerHurt, T.Volume * 0.8f);
        _fx.Burst(p.Pos, fromDir, 10, 180f, 0.35f, 3f, new Color(220, 40, 40, 255));
        if (p.Hp <= 0) { p.Hp = 0; State = GameState.GameOver; }
    }

    // ---- Waffen

    private void UpdateWeapons(float dt)
    {
        var pl = Player;
        foreach (var w in Weapons)
        {
            w.Timer -= dt * pl.AttackSpeedMult * T.FireRateMult;
            if (w.Timer > 0) continue;
            float range = w.Range * T.RangeMult;
            int target = FindNearestEnemy(pl.Pos, range);
            if (target < 0) { w.Timer = 0; continue; }
            w.Timer += w.Cooldown;
            if (w.Timer < 0) w.Timer = 0;

            Vector2 dir = Vector2.Normalize(_ePos[target] - pl.Pos + new Vector2(0.001f));
            int count = w.Projectiles + pl.ExtraProjectiles + T.ExtraProjectiles;
            float baseAngle = MathF.Atan2(dir.Y, dir.X);
            float spread = w.SpreadDeg * (MathF.PI / 180f);
            float speed = w.ProjectileSpeed * T.ProjectileSpeedMult;
            for (int s = 0; s < count; s++)
            {
                float a = baseAngle + (s - (count - 1) * 0.5f) * spread;
                var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
                _world.Create(
                    new Position(pl.Pos + d * 6f),
                    new Velocity(d * speed),
                    new Projectile { Damage = w.Damage * pl.DamageMult * T.DamageMult, Life = range / speed * 1.15f, Radius = 4,
                                     Pierce = w.Pierce + pl.ExtraPierce + T.ExtraPierce, LastHit = Entity.Null },
                    new Sprite { Anim = w.Name == "Bogen" ? Content.Anims.Arrow : Content.Anims.Knife });
            }
            pl.Facing = dir;
            _fx.Burst(pl.Pos + dir * 8f, dir, 3, 120f, 0.08f, 2f, new Color(255, 240, 200, 255), 40f);
            if (T.Sound) _sfx.Play(SfxId.Shoot, T.Volume * 0.25f, 1f, T.PitchVariance);
        }
    }

    /// <summary>Ring-Suche im Grid: bricht ab, sobald kein näherer Treffer mehr möglich ist.</summary>
    private int FindNearestEnemy(Vector2 from, float range)
    {
        int best = -1;
        float bestD2 = range * range;
        int cx = _grid.CellX(from.X), cy = _grid.CellY(from.Y);
        int maxRing = (int)MathF.Ceiling(range / _grid.CellSize);
        for (int ring = 0; ring <= maxRing; ring++)
        {
            float ringMin = (ring - 1) * _grid.CellSize;
            if (best >= 0 && ringMin > 0 && ringMin * ringMin > bestD2) break;
            for (int y = cy - ring; y <= cy + ring; y++)
            {
                if (y < 0 || y >= _grid.Rows) continue;
                bool edgeRow = y == cy - ring || y == cy + ring;
                for (int x = cx - ring; x <= cx + ring; x += edgeRow ? 1 : Math.Max(2 * ring, 1))
                {
                    if (x < 0 || x >= _grid.Cols) continue;
                    foreach (int j in _grid.Cell(x, y))
                    {
                        if (_eHp[j] - _eDmg[j] <= 0) continue;
                        float d2 = Vector2.DistanceSquared(from, _ePos[j]);
                        if (d2 < bestD2) { bestD2 = d2; best = j; }
                    }
                }
            }
        }
        return best;
    }

    // ---- XP

    private void UpdateOrbs(float dt)
    {
        var pl = Player;
        bool magnetAll = State == GameState.Intermission;
        float pickR = T.PickupRadius * pl.PickupMult;
        float pickR2 = pickR * pickR;
        foreach (ref var chunk in _world.Query(in _orbQ))
        {
            var pos = chunk.GetSpan<Position>();
            var orb = chunk.GetSpan<XpOrb>();
            var ents = chunk.Entities;
            for (int k = 0; k < chunk.Count; k++)
            {
                ref var p = ref pos[k].Value;
                Vector2 d = pl.Pos - p;
                float d2 = d.LengthSquared();
                if (d2 < 100f)
                {
                    GainXp(orb[k].Value);
                    _toDestroy.Add(ents[k]);
                    // Pitch steigt bei schnellen Folge-Pickups
                    _pickupCombo = MathF.Min(_pickupCombo + 1, 24);
                    _pickupComboTimer = 0.4f;
                    if (T.Sound) _sfx.Play(SfxId.Pickup, T.Volume * 0.3f, 1f + _pickupCombo * 0.04f);
                    continue;
                }
                if (magnetAll || d2 < pickR2)
                {
                    float dist = MathF.Sqrt(d2);
                    p += d * (MathF.Max(380f, dist * 4f) * dt / dist);
                }
            }
        }
    }

    private void GainXp(int amount)
    {
        var p = Player;
        p.Xp += amount;
        while (p.Xp >= p.XpToNext)
        {
            p.Xp -= p.XpToNext;
            p.Level++;
            p.XpToNext = 12 + (p.Level - 1) * 8;
            p.PendingLevelUps++;
            if (T.Sound) _sfx.Play(SfxId.LevelUp, T.Volume * 0.5f);
        }
    }

    private void ApplyStructuralChanges()
    {
        foreach (var e in _toDestroy)
            if (_world.IsAlive(e)) _world.Destroy(e);
        _toDestroy.Clear();

        int orbs = _world.CountEntities(in _orbQ);
        foreach (var (pos, xp) in _orbSpawns)
        {
            if (orbs++ >= MaxOrbs) { GainXp(xp); continue; }   // Deckel: XP direkt gutschreiben
            _world.Create(new Position(pos), new XpOrb { Value = xp }, new Sprite { Anim = Content.Anims.Orb, AnimOffset = _rng.NextSingle() * 4f });
        }
        _orbSpawns.Clear();
    }

    private void CountEntities()
    {
        EnemyCount = _world.CountEntities(in _enemyQ);
        ProjectileCount = _world.CountEntities(in _projQ);
        OrbCount = _world.CountEntities(in _orbQ);
    }

    // ------------------------------------------------------------------ Draw

    public void Draw(int screenW, int screenH)
    {
        _sw.Restart();
        var cam = Camera;
        Vector2 half = new Vector2(screenW, screenH) / (2f * cam.Zoom);
        Vector2 margin = new(48);
        Vector2 viewMin = cam.Target - half - margin, viewMax = cam.Target + half + margin;
        float animT = _time * T.AnimSpeedMult;

        Raylib.ClearBackground(new Color(18, 16, 22, 255));
        Raylib.BeginMode2D(cam);

        DrawFloor(viewMin, viewMax);
        if (!Content.UsingAshen) Raylib.DrawRectangleLinesEx(new Rectangle(0, 0, ArenaW, ArenaH), 3, new Color(120, 90, 70, 255));
        if (T.ShowGrid) DrawGridOverlay(viewMin, viewMax);

        // Schatten-Pass (Formen-Textur)
        _fx.DrawCorpseShadows(viewMin, viewMax, T.SpriteScale);

        // Atlas-Pass: Orbs, Leichen, Gegner, Projektile
        foreach (ref var chunk in _world.Query(in _orbQ))
        {
            var pos = chunk.GetSpan<Position>();
            var spr = chunk.GetSpan<Sprite>();
            for (int k = 0; k < chunk.Count; k++)
                if (InView(pos[k].Value, viewMin, viewMax)) DrawSprite(spr[k].Anim, pos[k].Value, animT, spr[k].AnimOffset, false, Color.White, 0, 1f, 1f);
        }

        _fx.DrawCorpses(viewMin, viewMax, T.SpriteScale);

        if (T.RenderEnemies)
        {
            DrawEnemies(viewMin, viewMax, animT);
        }

        foreach (ref var chunk in _world.Query(in _projQ))
        {
            var pos = chunk.GetSpan<Position>();
            var vel = chunk.GetSpan<Velocity>();
            var spr = chunk.GetSpan<Sprite>();
            for (int k = 0; k < chunk.Count; k++)
            {
                if (!InView(pos[k].Value, viewMin, viewMax)) continue;
                var v = vel[k].Value;
                float rot = MathF.Atan2(v.Y, v.X) * (180f / MathF.PI) + 90f;   // Messer-Sprite zeigt nach oben
                DrawSprite(spr[k].Anim, pos[k].Value, 0, 0, false, Color.White, rot, T.ProjectileScale, T.ProjectileScale);
            }
        }

        DrawPlayer(animT);

        // Formen-Pass: Partikel, Debug
        _fx.DrawParticles(viewMin, viewMax);
        if (T.ShowHitboxes) DrawHitboxes(viewMin, viewMax);

        Raylib.EndMode2D();

        if (T.DamageNumbers) _fx.DrawNumbers(cam, T.DamageNumberScale);
        if (Player.HurtFlash > 0)
            Raylib.DrawRectangle(0, 0, screenW, screenH, new Color((byte)200, (byte)0, (byte)0, (byte)(90 * Player.HurtFlash / 0.25f)));
        if (T.ShowHud) _hud.Draw(screenW, screenH);
        DrawMs = _sw.Elapsed.TotalMilliseconds;
    }

    private struct DrawCmd
    {
        public Vector2 Pos;
        public float Rot, Sx, Sy, Offset, Flash;
        public ushort Anim;
        public short Frame;
        public bool Flip;
    }
    private DrawCmd[] _cmds = new DrawCmd[4096], _sorted = new DrawCmd[4096];
    private int[] _bucket = new int[4097];

    /// <summary>
    /// Sammelt sichtbare Gegner, sortiert sie per Counting Sort nach Y (hinten zuerst, O(n))
    /// und zeichnet sie. Danach optional der Weiß-Blitz-Pass über dieselbe Liste.
    /// </summary>
    private void DrawEnemies(Vector2 viewMin, Vector2 viewMax, float animT)
    {
        float bob = T.WalkBob, wobble = T.WalkWobble, sq = T.Squash * 0.35f, scale = T.SpriteScale;
        float flashTime = MathF.Max(T.HitFlashTime, 0.0001f);
        var defs = Content.Enemies;
        float moving = T.FreezeEnemies ? 0f : 1f;
        int n = 0;
        foreach (ref var chunk in _world.Query(in _enemyQ))
        {
            var pos = chunk.GetSpan<Position>();
            var vel = chunk.GetSpan<Velocity>();
            var spr = chunk.GetSpan<Sprite>();
            var en = chunk.GetSpan<Enemy>();
            for (int k = 0; k < chunk.Count; k++)
            {
                ref var e = ref en[k];
                var p = pos[k].Value;
                if (!InView(p, viewMin, viewMax)) continue;
                if (n == _cmds.Length) { Array.Resize(ref _cmds, n * 2); _sorted = new DrawCmd[n * 2]; }

                float phase = animT * 10f + spr[k].AnimOffset * 3f;
                var def = defs[e.Type];
                int frame = -1;
                ushort baseAnim = spr[k].Anim;
                if (e.Squash > 0 && def.HitAnimId != ushort.MaxValue)
                {   // Treffer-Reaktion: Hit-Animation läuft einmal durch, solange Squash abklingt
                    baseAnim = def.HitAnimId;
                    frame = (int)((1f - e.Squash) * 4f);
                }
                ref var c = ref _cmds[n++];
                c.Pos = p + new Vector2(0, -MathF.Abs(MathF.Sin(phase)) * bob * moving);
                c.Rot = MathF.Sin(phase) * wobble * moving;
                c.Sx = scale * (1f + sq * e.Squash);              // Squash & Stretch: breit + flach beim Treffer
                c.Sy = scale * (1f - sq * 0.7f * e.Squash);
                c.Anim = _anims.ForDirection(baseAnim, e.Squash > 0 && e.Knock != Vector2.Zero ? -e.Knock : vel[k].Value);
                c.Frame = (short)frame;
                c.Flip = spr[k].FlipX;
                c.Offset = spr[k].AnimOffset;
                c.Flash = e.HitFlash > 0 ? Math.Clamp(e.HitFlash / flashTime, 0f, 1f) : 0f;
            }
        }

        // Counting Sort nach Y in max. 4096 Buckets über den sichtbaren Bereich
        float y0 = viewMin.Y, yRange = MathF.Max(viewMax.Y - viewMin.Y, 1f);
        int buckets = 4096;
        Array.Clear(_bucket);
        for (int i = 0; i < n; i++) _bucket[Bucket(_cmds[i].Pos.Y) + 1]++;
        for (int b = 0; b < buckets; b++) _bucket[b + 1] += _bucket[b];
        for (int i = 0; i < n; i++) _sorted[_bucket[Bucket(_cmds[i].Pos.Y)]++] = _cmds[i];

        if (Content.UsingAshen && T.Shadows)
        {   // Klarschnitt: Licht oben links -> Schatten-Ellipse leicht nach unten rechts versetzt, unter allen Figuren
            var sc = new Color(13, 11, 16, 97);
            for (int i = 0; i < n; i++)
            {
                ref var c = ref _sorted[i];
                var a = _anims[c.Anim]; if (a.Frames.Length == 0) continue;
                var f = a.Frames[0]; float feet = c.Pos.Y + f.Height * a.Scale * scale * 0.5f;
                float r = MathF.Max(3f, f.Width * a.Scale * scale * 0.3f);
                Effects.DrawShadow(c.Pos.X + 2, feet + 1, r, MathF.Max(1f, r * 0.4f), sc);
            }
        }
        for (int i = 0; i < n; i++)
        {
            ref var c = ref _sorted[i];
            DrawSprite(c.Anim, c.Pos, animT, c.Offset, c.Flip, Color.White, c.Rot, c.Sx, c.Sy, c.Frame);
        }
        if (_flashShaderOk)
        {
            Raylib.BeginShaderMode(_flashShader);
            for (int i = 0; i < n; i++)
            {
                ref var c = ref _sorted[i];
                if (c.Flash <= 0) continue;
                DrawSprite(c.Anim, c.Pos, animT, c.Offset, c.Flip, new Color((byte)255, (byte)255, (byte)255, (byte)(255 * c.Flash)), c.Rot, c.Sx, c.Sy, c.Frame);
            }
            Raylib.EndShaderMode();
        }

        int Bucket(float y) => Math.Clamp((int)((y - y0) / yRange * (buckets - 1)), 0, buckets - 1);
    }

    private void DrawPlayer(float animT)
    {
        var pl = Player;
        bool blink = pl.Invuln > 0 && ((int)(_time * 20) & 1) == 0;
        ushort idle = Content.Anims.PlayerIdle, run = Content.Anims.PlayerRun;
        if (Content.UsingKayKit)
        {
            int h = Math.Clamp(T.Hero, 0, Content.HeroNames.Length - 1);
            idle = Content.Anims.HeroIdle[h]; run = Content.Anims.HeroRun[h];
        }
        ushort anim = _anims.ForDirection(pl.Moving ? run : idle, pl.Facing);
        if (Content.UsingAshen && T.Shadows && _anims[anim].Frames.Length > 0)
        {
            var a = _anims[anim]; var f = a.Frames[0]; float feet = pl.Pos.Y - 6 + f.Height * a.Scale * T.SpriteScale * 0.5f, r = f.Width * a.Scale * T.SpriteScale * 0.3f;
            Effects.DrawShadow(pl.Pos.X + 2, feet + 1, r, MathF.Max(1f, r * 0.4f), new Color(13, 11, 16, 97));
        }
        DrawSprite(anim, pl.Pos - new Vector2(0, 6), animT, 0, pl.Facing.X < 0, blink ? new Color(255, 255, 255, 90) : Color.White, 0, T.SpriteScale, T.SpriteScale);
    }

    private static bool InView(Vector2 p, Vector2 min, Vector2 max) =>
        p.X >= min.X && p.Y >= min.Y && p.X <= max.X && p.Y <= max.Y;

    private void DrawSprite(ushort animId, Vector2 pos, float animT, float offset, bool flip, Color tint, float rotation, float sx, float sy, int frame = -1)
    {
        var a = _anims[animId];
        if (a.Frames.Length > 0)
        {
            int f = frame >= 0 ? Math.Min(frame, a.Frames.Length - 1) : (int)(animT * a.Fps + offset) % a.Frames.Length;
            var src = a.Frames[f];
            float w = src.Width * a.Scale * sx, h = src.Height * a.Scale * sy;
            // Füße bleiben am Boden: Ursprung unten-mittig, Position = Mitte der ungestauchten Figur
            float h0 = src.Height * a.Scale * T.SpriteScale;
            var dest = new Rectangle(pos.X, pos.Y + h0 * 0.5f, w, h);
            var origin = new Vector2(w / 2f, h);
            if (flip && a.Directions == 1) src.Width = -src.Width;
            Raylib.DrawTexturePro(a.Texture, src, dest, origin, rotation, tint);
        }
        else
        {
            float w = a.FallbackSize * sx, h = a.FallbackSize * sy;
            var c = tint.R == 255 && tint.G == 255 && tint.B == 255 && tint.A == 255 ? a.FallbackColor : tint;
            Raylib.DrawRectanglePro(new Rectangle(pos.X, pos.Y, w, h), new Vector2(w / 2, h / 2), rotation, c);
        }
    }

    private void DrawFloor(Vector2 viewMin, Vector2 viewMax)
    {
        var floor = _anims[Content.UsingAshen ? Content.Anims.AshenFloors[Math.Clamp(T.Floor, 0, Content.FloorNames.Length - 1)] : Content.Anims.Floor];
        if (Content.UsingAshen && floor.Frames.Length > 0)
        {   // Flachboden A: eine große kachelbare Fläche, am Arenarand abgeschnitten
            var fs = floor.Frames[0]; float t = fs.Width * floor.Scale;
            int tx0 = Math.Max(0, (int)(viewMin.X / t)), ty0 = Math.Max(0, (int)(viewMin.Y / t));
            int tx1 = Math.Min((int)MathF.Ceiling(ArenaW / t), (int)(viewMax.X / t) + 1), ty1 = Math.Min((int)MathF.Ceiling(ArenaH / t), (int)(viewMax.Y / t) + 1);
            for (int ty = ty0; ty < ty1; ty++)
            for (int tx = tx0; tx < tx1; tx++)
            {
                float w = MathF.Min(t, ArenaW - tx * t), h = MathF.Min(t, ArenaH - ty * t);
                Raylib.DrawTexturePro(floor.Texture, new Rectangle(fs.X, fs.Y, w / floor.Scale, h / floor.Scale), new Rectangle(tx * t, ty * t, w, h), Vector2.Zero, 0, Color.White);
            }
            DrawWalls(viewMin, viewMax);
            return;
        }
        int x0 = Math.Max(0, (int)(viewMin.X / 16)), y0 = Math.Max(0, (int)(viewMin.Y / 16));
        int x1 = Math.Min((int)(ArenaW / 16), (int)(viewMax.X / 16) + 1), y1 = Math.Min((int)(ArenaH / 16), (int)(viewMax.Y / 16) + 1);
        long tiles = (long)(x1 - x0) * (y1 - y0);
        if (floor.Frames.Length == 0 || tiles > 40000)   // weit rausgezoomt: einfarbig statt zehntausender Kacheln
        {
            Raylib.DrawRectangleRec(new Rectangle(0, 0, ArenaW, ArenaH), new Color(48, 42, 52, 255));
            if (tiles > 40000) return;
            var line = new Color(55, 50, 62, 255);
            for (int x = x0 - x0 % 4; x <= x1; x += 4) Raylib.DrawLineV(new Vector2(x * 16, y0 * 16), new Vector2(x * 16, y1 * 16), line);
            for (int y = y0 - y0 % 4; y <= y1; y += 4) Raylib.DrawLineV(new Vector2(x0 * 16, y * 16), new Vector2(x1 * 16, y * 16), line);
            return;
        }
        var src = floor.Frames[0];
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
            Raylib.DrawTextureRec(floor.Texture, src, new Vector2(x * 16, y * 16), Color.White);
    }

    /// <summary>Klarschnitt-Wand rund um die Arena: Oberseite + 10 px Frontfläche, Schlagschatten nach unten rechts.</summary>
    private void DrawWalls(Vector2 viewMin, Vector2 viewMax)
    {
        var wall = _anims[Content.Anims.Wall];
        if (wall.Frames.Length == 0) return;
        var src = wall.Frames[0]; const float T = 24f, Face = 10f;
        var ol = new Color(13, 11, 16, 255); var face = new Color(72, 68, 85, 255); var shadow = new Color(13, 11, 16, 80);
        // Schatten des oberen Rands fällt auf den Boden (unten rechts)
        Raylib.DrawRectangleRec(new Rectangle(3, 0, ArenaW - 3, 3), shadow);
        Raylib.DrawRectangleRec(new Rectangle(0, 3, 3, ArenaH - 3), shadow);
        void Tile(float x, float y)
        {
            if (x + T < viewMin.X || y + T < viewMin.Y || x > viewMax.X || y > viewMax.Y) return;
            Raylib.DrawTexturePro(wall.Texture, src, new Rectangle(x, y, T, T), Vector2.Zero, 0, Color.White);
        }
        int n = (int)MathF.Ceiling(ArenaW / T) + 2, m = (int)MathF.Ceiling(ArenaH / T) + 2;
        for (int i = -1; i < n; i++) { Tile(i * T, -T - Face); Tile(i * T, ArenaH); }
        for (int j = -1; j < m; j++) { Tile(-T, j * T - Face); Tile(ArenaW, j * T - Face); }
        // Frontfläche der oberen Wand + Konturen
        Raylib.DrawRectangleRec(new Rectangle(-T, -Face, ArenaW + 2 * T, Face), face);
        Raylib.DrawRectangleRec(new Rectangle(-T, -Face - 1, ArenaW + 2 * T, 1), ol);
        Raylib.DrawRectangleRec(new Rectangle(-T, -1, ArenaW + 2 * T, 1), ol);
        Raylib.DrawRectangleRec(new Rectangle(0, -Face, 1, ArenaH + Face), ol);
        Raylib.DrawRectangleRec(new Rectangle(ArenaW - 1, -Face, 1, ArenaH + Face), ol);
        Raylib.DrawRectangleRec(new Rectangle(-T, ArenaH, ArenaW + 2 * T, 1), ol);
    }

    private void DrawGridOverlay(Vector2 viewMin, Vector2 viewMax)
    {
        float cs = _grid.CellSize;
        var c = new Color(0, 255, 120, 40);
        float x0 = MathF.Max(0, MathF.Floor(viewMin.X / cs) * cs), y0 = MathF.Max(0, MathF.Floor(viewMin.Y / cs) * cs);
        float x1 = MathF.Min(ArenaW, viewMax.X), y1 = MathF.Min(ArenaH, viewMax.Y);
        if ((x1 - x0) / cs * ((y1 - y0) / cs) > 20000) return;
        for (float x = x0; x <= x1; x += cs) Raylib.DrawLineV(new Vector2(x, y0), new Vector2(x, y1), c);
        for (float y = y0; y <= y1; y += cs) Raylib.DrawLineV(new Vector2(x0, y), new Vector2(x1, y), c);
    }

    private void DrawHitboxes(Vector2 viewMin, Vector2 viewMax)
    {
        foreach (ref var chunk in _world.Query(in _enemyQ))
        {
            var pos = chunk.GetSpan<Position>();
            var en = chunk.GetSpan<Enemy>();
            for (int k = 0; k < chunk.Count; k++)
                if (InView(pos[k].Value, viewMin, viewMax)) Raylib.DrawCircleLinesV(pos[k].Value, en[k].Radius, new Color(255, 80, 80, 200));
        }
        Raylib.DrawCircleLinesV(Player.Pos, Player.Radius, Color.Green);
        Raylib.DrawCircleLinesV(Player.Pos, T.PickupRadius * Player.PickupMult, new Color(90, 200, 255, 120));
        if (Weapons.Count > 0) Raylib.DrawCircleLinesV(Player.Pos, Weapons[0].Range * T.RangeMult, new Color(255, 220, 80, 90));
    }

    public void Dispose()
    {
        if (_flashShaderOk) Raylib.UnloadShader(_flashShader);
        _sfx.Dispose();
        foreach (var a in _atlases) a.Dispose();
        _world.Dispose();
    }
}
