using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using Raylib_cs;
using SwarmArena.Core;
using SwarmArena.Rendering;

namespace SwarmArena.Gameplay;

public enum GameState { Playing, Intermission, GameOver }

public sealed class Player
{
    public Vector2 Pos;
    public float Hp, MaxHp = 100, Speed = 150, Invuln, PickupRadius = 60;
    public float DamageMult = 1, AttackSpeedMult = 1;
    public int ExtraProjectiles, ExtraPierce;
    public int Level = 1, Xp, XpToNext = 12, PendingLevelUps;
    public bool Moving, FlipX;
    public const float Radius = 6;
}

/// <summary>
/// Spielzustand und alle Systeme. Hot Path: Chunk-Iteration über Arch-Queries,
/// SoA-Arrays für Gegner + Spatial Grid, strukturelle Änderungen gesammelt am Frame-Ende.
/// </summary>
public sealed class Game : IDisposable
{
    public const float ArenaW = 3000, ArenaH = 3000;
    private const int MaxNeighborChecks = 16;   // max. Überlappungen pro Gegner
    private const int MaxNeighborScans = 64;    // max. geprüfte Kandidaten pro Gegner (dichte Klumpen)
    private const int MaxOrbs = 6000;
    private const int MaxEnemies = 60000;

    private readonly World _world = World.Create();
    private readonly SpatialGrid _grid = new(ArenaW, ArenaH, 32);
    private readonly QueryDescription _enemyQ = new QueryDescription().WithAll<Position, Velocity, Enemy, Sprite>();
    private readonly QueryDescription _projQ = new QueryDescription().WithAll<Position, Velocity, Projectile, Sprite>();
    private readonly QueryDescription _orbQ = new QueryDescription().WithAll<Position, XpOrb, Sprite>();

    // SoA-Snapshot der Gegner, Index = Iterationsreihenfolge im Frame
    private Vector2[] _ePos = new Vector2[4096];
    private Vector2[] _ePush = new Vector2[4096];
    private float[] _eRad = new float[4096];
    private float[] _eHp = new float[4096];
    private float[] _eDmg = new float[4096];
    private Entity[] _eEnt = new Entity[4096];
    private Vector2[] _sPos = new Vector2[4096];   // zellensortierte Kopie für Separation
    private float[] _sRad = new float[4096];
    private readonly Action<int> _separateRow;
    private int _eCount;

    private readonly List<Entity> _toDestroy = new(8192);
    private readonly List<(Vector2 Pos, int Xp)> _orbSpawns = new(8192);

    private readonly Random _rng = new(1234);
    private readonly SpriteAtlas _atlas = new();
    private readonly Animations _anims = new();
    private readonly Hud _hud;

    public Player Player { get; private set; } = new();
    public readonly List<Weapon> Weapons = new(6);
    public GameState State;
    public int Wave;
    public float WaveTime, WaveDuration, Intermission;
    private float _spawnAccumulator;
    private float _time;

    // Debug/Stress
    public bool StressMode;
    public int StressTarget = 20000;
    public bool RenderEnemies = true, Separation = true;
    public int EnemyCount, ProjectileCount, OrbCount;
    public double SimMs, DrawMs;
    private readonly Stopwatch _sw = new();

    public LevelUpChoice LevelUp { get; }

    public Game(string assetsDir)
    {
        _separateRow = SeparateRow;   // Delegate einmal anlegen, nicht pro Frame
        Content.Register(_anims);
        _atlas.LoadFromFolder(assetsDir);
        _anims.Resolve(_atlas);
        _hud = new Hud(this, _atlas.Status);
        LevelUp = new LevelUpChoice(this, _rng);
        Reset();
    }

    public void Reset()
    {
        _world.Clear();
        Player = new Player { Pos = new Vector2(ArenaW / 2, ArenaH / 2) };
        Player.Hp = Player.MaxHp;
        Weapons.Clear();
        Weapons.Add(Weapon.Knife());
        Wave = 0;
        StartNextWave();
    }

    private void StartNextWave()
    {
        Wave++;
        WaveTime = 0;
        WaveDuration = MathF.Min(20 + 5 * (Wave - 1), 60);
        _spawnAccumulator = 0;
        State = GameState.Playing;
    }

    // ------------------------------------------------------------------ Update

    public void Update(float dt)
    {
        _sw.Restart();
        _time += dt;
        HandleDebugKeys();

        if (State == GameState.GameOver)
        {
            if (Raylib.IsKeyPressed(KeyboardKey.R)) Reset();
            CountEntities();
            SimMs = _sw.Elapsed.TotalMilliseconds;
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
        if (Separation) ComputeSeparation();
        UpdateProjectiles(dt);
        WritebackEnemies(dt);
        if (State == GameState.Playing) UpdateWeapons(dt);
        UpdateOrbs(dt);
        ApplyStructuralChanges();
        CountEntities();

        if (State == GameState.Playing && !StressMode && (WaveTime += dt) >= WaveDuration) EndWave();

        SimMs = _sw.Elapsed.TotalMilliseconds;
    }

    private void HandleDebugKeys()
    {
        if (Raylib.IsKeyPressed(KeyboardKey.F1)) SetStressMode(!StressMode);
        if (Raylib.IsKeyPressed(KeyboardKey.F2)) RenderEnemies = !RenderEnemies;
        if (Raylib.IsKeyPressed(KeyboardKey.F3)) Separation = !Separation;
        if (Raylib.IsKeyPressed(KeyboardKey.PageUp) || Raylib.IsKeyPressed(KeyboardKey.KpAdd))
            StressTarget = Math.Min(StressTarget + 5000, MaxEnemies);
        if (Raylib.IsKeyPressed(KeyboardKey.PageDown) || Raylib.IsKeyPressed(KeyboardKey.KpSubtract))
            StressTarget = Math.Max(StressTarget - 5000, 0);
    }

    public void SetStressMode(bool on)
    {
        StressMode = on;
        if (!on) _world.Destroy(in _enemyQ);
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
            p.Pos += dir * p.Speed * dt;
            if (dir.X != 0) p.FlipX = dir.X < 0;
        }
        p.Pos = Vector2.Clamp(p.Pos, new Vector2(16), new Vector2(ArenaW - 16, ArenaH - 16));
        if (p.Invuln > 0) p.Invuln -= dt;
    }

    private void UpdateSpawner(float dt)
    {
        if (StressMode)
        {
            int missing = Math.Min(StressTarget - EnemyCount, 5000); // max. 5000 pro Frame
            for (int i = 0; i < missing; i++) SpawnEnemy(PickEnemy(), RandomSpawnPos(200));
            return;
        }

        float ramp = 0.5f + WaveTime / WaveDuration;                // 0.5x → 1.5x innerhalb der Welle
        float rate = (3f + 2.5f * Wave) * ramp;                      // Gegner pro Sekunde
        _spawnAccumulator += rate * dt;
        while (_spawnAccumulator >= 1f)
        {
            _spawnAccumulator -= 1f;
            var def = Wave >= 4 && _rng.NextSingle() < 0.02f ? Content.Enemies[^1] : PickEnemy();
            SpawnEnemy(def, RandomSpawnPos(280));
        }
    }

    private EnemyDef PickEnemy()
    {
        int wave = StressMode ? 99 : Wave, total = 0;
        foreach (var e in Content.Enemies) if (!e.Elite && e.MinWave <= wave) total += e.Weight;
        int roll = _rng.Next(total);
        foreach (var e in Content.Enemies)
        {
            if (e.Elite || e.MinWave > wave) continue;
            if ((roll -= e.Weight) < 0) return e;
        }
        return Content.Enemies[0];
    }

    private Vector2 RandomSpawnPos(float minDistToPlayer)
    {
        for (int tries = 0; tries < 6; tries++)
        {
            var p = new Vector2(16 + _rng.NextSingle() * (ArenaW - 32), 16 + _rng.NextSingle() * (ArenaH - 32));
            if (Vector2.DistanceSquared(p, Player.Pos) >= minDistToPlayer * minDistToPlayer) return p;
        }
        float a = _rng.NextSingle() * MathF.Tau;
        var fallback = Player.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * minDistToPlayer;
        return Vector2.Clamp(fallback, new Vector2(16), new Vector2(ArenaW - 16, ArenaH - 16));
    }

    private void SpawnEnemy(EnemyDef def, Vector2 pos)
    {
        int idx = Array.IndexOf(Content.Enemies, def);
        float hpScale = StressMode ? 1f : 1f + 0.25f * (Wave - 1);
        _world.Create(
            new Position(pos),
            new Velocity(Vector2.Zero),
            new Enemy { Type = (byte)idx, Hp = def.Hp * hpScale, Speed = def.Speed * (0.9f + 0.2f * _rng.NextSingle()), Radius = def.Radius, Damage = def.Damage },
            new Sprite { Anim = def.AnimId, AnimOffset = _rng.NextSingle() * 4f });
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
        _grid.Build(new ReadOnlySpan<Vector2>(_ePos, 0, i));
    }

    private void EnsureCapacity(int n)
    {
        if (_ePos.Length >= n) return;
        int cap = Math.Max(n, _ePos.Length * 2);
        Array.Resize(ref _ePos, cap); Array.Resize(ref _ePush, cap); Array.Resize(ref _eRad, cap);
        Array.Resize(ref _eHp, cap); Array.Resize(ref _eDmg, cap); Array.Resize(ref _eEnt, cap);
    }

    /// <summary>
    /// Separation auf zellensortierten Kopien (sPos/sRad), damit Nachbarscans linear im Speicher laufen.
    /// Parallel über Grid-Zeilen: jede Zeile liest nur und schreibt ausschließlich _ePush ihrer eigenen Elemente.
    /// </summary>
    private void ComputeSeparation()
    {
        var items = _grid.Items;
        if (_sPos.Length < _eCount) { _sPos = new Vector2[_ePos.Length]; _sRad = new float[_ePos.Length]; }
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
                if (HitEnemies(ref pr, p)) _toDestroy.Add(ents[k]);
            }
        }
    }

    /// <returns>true, wenn das Projektil verbraucht ist.</returns>
    private bool HitEnemies(ref Projectile pr, Vector2 p)
    {
        int cx = _grid.CellX(p.X), cy = _grid.CellY(p.Y);
        for (int y = Math.Max(cy - 1, 0); y <= Math.Min(cy + 1, _grid.Rows - 1); y++)
        for (int x = Math.Max(cx - 1, 0); x <= Math.Min(cx + 1, _grid.Cols - 1); x++)
        {
            foreach (int j in _grid.Cell(x, y))
            {
                if (_eHp[j] - _eDmg[j] <= 0) continue;                 // in diesem Frame schon tot
                if (_eEnt[j] == pr.LastHit) continue;                  // Durchschlag: nicht zweimal denselben
                float min = pr.Radius + _eRad[j];
                if (Vector2.DistanceSquared(p, _ePos[j]) >= min * min) continue;
                _eDmg[j] += pr.Damage;
                pr.LastHit = _eEnt[j];
                if (--pr.Pierce < 0) return true;
            }
        }
        return false;
    }

    private void WritebackEnemies(float dt)
    {
        var player = Player;
        bool god = StressMode;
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
                Vector2 v = len > 0.001f ? toPlayer * (e.Speed / len) : Vector2.Zero;
                vel[k].Value = v;
                p += v * dt + _ePush[i] * 0.5f;
                p = Vector2.Clamp(p, new Vector2(8), new Vector2(ArenaW - 8, ArenaH - 8));
                if (v.X != 0) spr[k].FlipX = v.X < 0;

                if (_eDmg[i] > 0) { e.Hp -= _eDmg[i]; e.HitFlash = 0.08f; }
                else if (e.HitFlash > 0) e.HitFlash -= dt;

                if (e.Hp <= 0)
                {
                    _toDestroy.Add(ents[k]);
                    _orbSpawns.Add((p, Content.Enemies[e.Type].Xp));
                    continue;
                }

                if (!god && len < e.Radius + Player.Radius + 2) DamagePlayer(e.Damage);
            }
        }
        Debug.Assert(i == _eCount, "Iterationsreihenfolge hat sich zwischen Gather und Writeback geändert");
    }

    private void DamagePlayer(float dmg)
    {
        var p = Player;
        if (p.Invuln > 0 || State != GameState.Playing) return;
        p.Hp -= dmg;
        p.Invuln = 0.5f;
        if (p.Hp <= 0) { p.Hp = 0; State = GameState.GameOver; }
    }

    // ---- Waffen

    private void UpdateWeapons(float dt)
    {
        var pl = Player;
        foreach (var w in Weapons)
        {
            w.Timer -= dt * pl.AttackSpeedMult;
            if (w.Timer > 0) continue;
            int target = FindNearestEnemy(pl.Pos, w.Range);
            if (target < 0) { w.Timer = 0; continue; }
            w.Timer += w.Cooldown;
            if (w.Timer < 0) w.Timer = 0;

            Vector2 dir = Vector2.Normalize(_ePos[target] - pl.Pos);
            int count = w.Projectiles + pl.ExtraProjectiles;
            float baseAngle = MathF.Atan2(dir.Y, dir.X);
            float spread = w.SpreadDeg * (MathF.PI / 180f);
            for (int s = 0; s < count; s++)
            {
                float a = baseAngle + (s - (count - 1) * 0.5f) * spread;
                var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
                _world.Create(
                    new Position(pl.Pos),
                    new Velocity(d * w.ProjectileSpeed),
                    new Projectile { Damage = w.Damage * pl.DamageMult, Life = w.Life, Radius = 4, Pierce = w.Pierce + pl.ExtraPierce, LastHit = Entity.Null },
                    new Sprite { Anim = w.Anim });
            }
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
        float pickR2 = pl.PickupRadius * pl.PickupRadius;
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
                if (d2 < 100f) { GainXp(orb[k].Value); _toDestroy.Add(ents[k]); continue; }
                if (magnetAll || d2 < pickR2) p += d * (MathF.Max(380f, MathF.Sqrt(d2) * 4f) * dt / MathF.Sqrt(d2));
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
        float zoom = MathF.Max(1f, MathF.Round(screenH / 360f));
        var cam = new Camera2D(new Vector2(screenW / 2f, screenH / 2f), Player.Pos, 0f, zoom);
        Vector2 half = new Vector2(screenW, screenH) / (2f * zoom);
        Vector2 viewMin = Player.Pos - half - new Vector2(32), viewMax = Player.Pos + half + new Vector2(32);

        Raylib.ClearBackground(new Color(18, 16, 22, 255));
        Raylib.BeginMode2D(cam);

        DrawFloor(viewMin, viewMax);
        Raylib.DrawRectangleLinesEx(new Rectangle(0, 0, ArenaW, ArenaH), 3, new Color(120, 90, 70, 255));

        foreach (ref var chunk in _world.Query(in _orbQ))
        {
            var pos = chunk.GetSpan<Position>();
            var spr = chunk.GetSpan<Sprite>();
            for (int k = 0; k < chunk.Count; k++)
                if (InView(pos[k].Value, viewMin, viewMax)) DrawSprite(spr[k], pos[k].Value, Color.White, 0);
        }

        if (RenderEnemies)
        {
            foreach (ref var chunk in _world.Query(in _enemyQ))
            {
                var pos = chunk.GetSpan<Position>();
                var spr = chunk.GetSpan<Sprite>();
                var en = chunk.GetSpan<Enemy>();
                for (int k = 0; k < chunk.Count; k++)
                {
                    if (!InView(pos[k].Value, viewMin, viewMax)) continue;
                    var tint = en[k].HitFlash > 0 ? new Color(255, 90, 90, 255) : Color.White;
                    DrawSprite(spr[k], pos[k].Value, tint, 0);
                }
            }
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
                DrawSprite(spr[k], pos[k].Value, Color.White, rot);
            }
        }

        var pl = Player;
        bool blink = pl.Invuln > 0 && ((int)(_time * 20) & 1) == 0;
        var playerSprite = new Sprite { Anim = pl.Moving ? Content.Anims.PlayerRun : Content.Anims.PlayerIdle, FlipX = pl.FlipX };
        DrawSprite(playerSprite, pl.Pos - new Vector2(0, 6), blink ? new Color(255, 255, 255, 90) : Color.White, 0);

        Raylib.EndMode2D();
        _hud.Draw(screenW, screenH);
        DrawMs = _sw.Elapsed.TotalMilliseconds;
    }

    private static bool InView(Vector2 p, Vector2 min, Vector2 max) =>
        p.X >= min.X && p.Y >= min.Y && p.X <= max.X && p.Y <= max.Y;

    private void DrawSprite(in Sprite s, Vector2 pos, Color tint, float rotation)
    {
        var a = _anims[s.Anim];
        if (a.Frames.Length > 0)
        {
            int f = (int)(_time * a.Fps + s.AnimOffset) % a.Frames.Length;
            var src = a.Frames[f];
            var dest = new Rectangle(pos.X, pos.Y, src.Width, src.Height);
            var origin = new Vector2(src.Width / 2f, src.Height / 2f);
            if (s.FlipX) src.Width = -src.Width;
            Raylib.DrawTexturePro(_atlas.Texture, src, dest, origin, rotation, tint);
        }
        else
        {
            float sz = a.FallbackSize;
            var c = tint.R == 255 && tint.G == 255 && tint.B == 255 ? a.FallbackColor : tint;
            c.A = tint.A;
            Raylib.DrawRectangleV(pos - new Vector2(sz / 2), new Vector2(sz, sz), c);
        }
    }

    private void DrawFloor(Vector2 viewMin, Vector2 viewMax)
    {
        var floor = _anims[Content.Anims.Floor];
        int x0 = Math.Max(0, (int)(viewMin.X / 16)), y0 = Math.Max(0, (int)(viewMin.Y / 16));
        int x1 = Math.Min((int)(ArenaW / 16), (int)(viewMax.X / 16) + 1), y1 = Math.Min((int)(ArenaH / 16), (int)(viewMax.Y / 16) + 1);
        if (floor.Frames.Length == 0)
        {
            Raylib.DrawRectangleRec(new Rectangle(0, 0, ArenaW, ArenaH), floor.FallbackColor);
            var line = new Color(55, 50, 62, 255);
            for (int x = x0 - x0 % 4; x <= x1; x += 4) Raylib.DrawLineV(new Vector2(x * 16, y0 * 16), new Vector2(x * 16, y1 * 16), line);
            for (int y = y0 - y0 % 4; y <= y1; y += 4) Raylib.DrawLineV(new Vector2(x0 * 16, y * 16), new Vector2(x1 * 16, y * 16), line);
            return;
        }
        var src = floor.Frames[0];
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
            Raylib.DrawTextureRec(_atlas.Texture, src, new Vector2(x * 16, y * 16), Color.White);
    }

    public void Dispose()
    {
        _atlas.Dispose();
        _world.Dispose();
    }
}
