using Raylib_cs;

namespace SwarmArena.Gameplay;

/// <summary>HUD + Debug-Overlay. Texte werden nur 4x pro Sekunde neu gebaut,
/// damit im Frame keine Strings allokiert werden.</summary>
public sealed class Hud
{
    private readonly Game _g;
    private float _refresh;
    private string _debug = "", _wave = "", _stats = "";
    private double _simAcc, _drawAcc; private int _frames;

    public Hud(Game g) { _g = g; }

    public void Draw(int w, int h)
    {
        var g = _g; var p = g.Player; var t = g.T;
        _simAcc += g.SimMs; _drawAcc += g.DrawMs; _frames++;
        if ((_refresh -= Raylib.GetFrameTime()) <= 0)
        {
            _refresh = 0.25f;
            _debug = $"FPS {Raylib.GetFPS()}   Sim {_simAcc / _frames:0.00} ms   Draw {_drawAcc / _frames:0.00} ms\n" +
                     $"Gegner {g.EnemyCount}   Projektile {g.ProjectileCount}   Orbs {g.OrbCount}\n" +
                     $"Partikel {g.ParticleCount}   Leichen {g.CorpseCount}   Kills {g.KillsTotal}\n" +
                     $"Zoom {t.Zoom:0.00}   Tempo x{t.TimeScale:0.00}{(t.Paused ? "   PAUSE" : "")}";
            _wave = g.State switch
            {
                GameState.Playing when g.StressMode => $"STRESS-TEST ({t.StressTarget})",
                GameState.Playing when t.Sandbox => "SANDBOX",
                GameState.Playing => $"Welle {g.Wave}   {MathF.Max(0, g.WaveDuration - g.WaveTime):0}s",
                GameState.Intermission => $"Welle {g.Wave} geschafft",
                _ => "",
            };
            _stats = $"Lv {p.Level}   Waffen {g.Weapons.Count}   Schaden x{p.DamageMult * t.DamageMult:0.00}   Tempo x{p.AttackSpeedMult * t.FireRateMult:0.00}";
            _simAcc = _drawAcc = 0; _frames = 0;
        }

        int x0 = w - 380, l = g.UiLeft + 16;
        Raylib.DrawRectangle(l, 16, 220, 18, new Color(60, 20, 20, 255));
        Raylib.DrawRectangle(l, 16, (int)(220 * Math.Clamp(p.Hp / g.MaxHp, 0, 1)), 18, new Color(210, 50, 50, 255));
        Raylib.DrawText($"{(int)p.Hp}/{(int)g.MaxHp}", l + 6, 17, 16, Color.White);
        Raylib.DrawRectangle(l, 38, 220, 8, new Color(20, 40, 60, 255));
        Raylib.DrawRectangle(l, 38, (int)(220f * p.Xp / p.XpToNext), 8, new Color(90, 200, 255, 255));
        Raylib.DrawText(_stats, l, 52, 14, Color.LightGray);

        int ww = Raylib.MeasureText(_wave, 28);
        Raylib.DrawText(_wave, (w + g.UiLeft - ww) / 2, 14, 28, Color.RayWhite);

        Raylib.DrawRectangle(x0, 8, 372, 84, new Color(0, 0, 0, 150));
        Raylib.DrawText(_debug, x0 + 8, 14, 16, Color.Lime);

        Raylib.DrawText("Tab Regler | WASD | Mausrad Zoom | Rechte Maus Kamera ziehen, C folgen | Linksklick Gegner spawnen (Shift halten = Dauer)",
            l, h - 40, 14, new Color(150, 150, 150, 255));
        Raylib.DrawText("F1 Stress | P Pause | . Einzelbild | K alle töten | H HUD | " + g.AtlasStatus, l, h - 22, 14, new Color(150, 150, 150, 255));

        if (g.State == GameState.Intermission && g.LevelUp.HasOffer) g.LevelUp.Draw(w, h);
        if (g.State == GameState.GameOver)
        {
            const string txt = "Game Over - R fuer Neustart";
            Raylib.DrawText(txt, (w - Raylib.MeasureText(txt, 36)) / 2, h / 2 - 18, 36, Color.Red);
        }
    }
}
