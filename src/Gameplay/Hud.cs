using Raylib_cs;

namespace SwarmArena.Gameplay;

/// <summary>HUD + Debug-Overlay. Texte werden nur 4x pro Sekunde neu gebaut,
/// damit im Frame keine Strings allokiert werden.</summary>
public sealed class Hud
{
    private readonly Game _g;
    private readonly string _atlasStatus;
    private float _refresh;
    private string _debug = "", _wave = "", _stats = "";
    private double _simAcc, _drawAcc; private int _frames;

    public Hud(Game g, string atlasStatus) { _g = g; _atlasStatus = atlasStatus; }

    public void Draw(int w, int h)
    {
        var g = _g; var p = g.Player;
        _simAcc += g.SimMs; _drawAcc += g.DrawMs; _frames++;
        if ((_refresh -= Raylib.GetFrameTime()) <= 0)
        {
            _refresh = 0.25f;
            _debug = $"FPS {Raylib.GetFPS()}   Sim {_simAcc / _frames:0.00} ms   Draw {_drawAcc / _frames:0.00} ms\n" +
                     $"Gegner {g.EnemyCount}   Projektile {g.ProjectileCount}   XP-Orbs {g.OrbCount}\n" +
                     $"Stress {(g.StressMode ? $"AN (Ziel {g.StressTarget})" : "aus")}   Render {(g.RenderEnemies ? "an" : "aus")}   Separation {(g.Separation ? "an" : "aus")}";
            _wave = g.State switch
            {
                GameState.Playing when g.StressMode => "STRESS-TEST",
                GameState.Playing => $"Welle {g.Wave}   {MathF.Max(0, g.WaveDuration - g.WaveTime):0}s",
                GameState.Intermission => $"Welle {g.Wave} geschafft",
                _ => "",
            };
            _stats = $"Lv {p.Level}   Waffen {g.Weapons.Count}   Schaden x{p.DamageMult:0.00}   Tempo x{p.AttackSpeedMult:0.00}";
            _simAcc = _drawAcc = 0; _frames = 0;
        }

        // HP + XP
        Raylib.DrawRectangle(16, 16, 220, 18, new Color(60, 20, 20, 255));
        Raylib.DrawRectangle(16, 16, (int)(220 * p.Hp / p.MaxHp), 18, new Color(210, 50, 50, 255));
        Raylib.DrawText($"{(int)p.Hp}/{(int)p.MaxHp}", 22, 17, 16, Color.White);
        Raylib.DrawRectangle(16, 38, 220, 8, new Color(20, 40, 60, 255));
        Raylib.DrawRectangle(16, 38, (int)(220f * p.Xp / p.XpToNext), 8, new Color(90, 200, 255, 255));
        Raylib.DrawText(_stats, 16, 52, 14, Color.LightGray);

        int ww = Raylib.MeasureText(_wave, 28);
        Raylib.DrawText(_wave, (w - ww) / 2, 14, 28, Color.RayWhite);

        Raylib.DrawRectangle(w - 470, 8, 462, 70, new Color(0, 0, 0, 150));
        Raylib.DrawText(_debug, w - 462, 14, 16, Color.Lime);

        Raylib.DrawText("WASD bewegen | F1 Stress-Test | Bild auf/ab Stress-Ziel ±5000 | F2 Gegner-Render | F3 Separation | F4 FPS-Limit",
            16, h - 40, 14, new Color(150, 150, 150, 255));
        Raylib.DrawText(_atlasStatus, 16, h - 22, 14, new Color(150, 150, 150, 255));

        if (g.State == GameState.Intermission && g.LevelUp.HasOffer) g.LevelUp.Draw(w, h);
        if (g.State == GameState.GameOver)
        {
            const string t = "Game Over - R fuer Neustart";
            Raylib.DrawText(t, (w - Raylib.MeasureText(t, 36)) / 2, h / 2 - 18, 36, Color.Red);
        }
    }
}
