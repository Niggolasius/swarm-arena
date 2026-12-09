using Raylib_cs;
using SwarmArena.Gameplay;
using SwarmArena.UI;

namespace SwarmArena;

public static class Program
{
    /// <summary>
    /// Start: dotnet run
    /// Benchmark: dotnet run -c Release -- --bench 20000 [--frames 600] [--nosep] [--screenshot bild.png]
    /// (Screenshots landen im Arbeitsverzeichnis.)
    /// </summary>
    public static void Main(string[] args)
    {
        int bench = ArgInt(args, "--bench", 0);
        int benchFrames = ArgInt(args, "--frames", 600);
        string? screenshot = ArgStr(args, "--screenshot");

        Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint);
        Raylib.InitWindow(1280, 720, "Swarm Arena (Prototyp)");
        Raylib.SetExitKey(KeyboardKey.Null);
        Raylib.SetWindowState(ConfigFlags.MaximizedWindow);
        bool capped = false;

        using var game = new Game(Path.Combine(AppContext.BaseDirectory, "assets"), loadTuning: bench == 0);
        var panel = new TuningPanel(game) { Open = bench == 0 };
        if (bench > 0) { game.T.StressTarget = bench; game.SetStressMode(true); game.T.Sound = false; }
        if (args.Contains("--nosep")) game.T.Separation = false;
        if (args.Contains("--killall")) game.T.DamageMult = 50f;   // Bench mit vielen Kills/Effekten
        int styleArg = ArgInt(args, "--style", -1);
        if (styleArg >= 0) game.SetArtStyle(styleArg);
        int floorArg = ArgInt(args, "--floor", -1);
        if (floorArg >= 0) game.T.Floor = floorArg;
        if (args.Contains("--noshadow")) game.T.Shadows = false;
        bool fxDemo = args.Contains("--fxdemo");                   // Effekt-Szene für Screenshots/Tests
        if (fxDemo)
        {
            game.SetStressMode(false);
            game.T.Sandbox = true; game.T.GodMode = true; game.T.Sound = false;
            game.T.ExtraProjectiles = 6; game.T.FireRateMult = 5f; game.T.ExtraPierce = 2;
            game.SpawnRing(900, 140);
            panel.Open = args.Contains("--panel");
        }
        int shotFrame = ArgInt(args, "--shotframe", Math.Min(300, benchFrames));

        int frame = 0;
        double simSum = 0, drawSum = 0, frameSum = 0;
        while (!Raylib.WindowShouldClose())
        {
            if (Raylib.IsKeyPressed(KeyboardKey.F4)) { capped = !capped; Raylib.SetTargetFPS(capped ? 60 : 0); }
            float dt = bench > 0 || fxDemo ? 1f / 60f : MathF.Min(Raylib.GetFrameTime(), 1f / 20f);

            panel.UpdateInput();
            game.Update(dt);
            Raylib.BeginDrawing();
            game.Draw(Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
            panel.Draw(Raylib.GetScreenHeight());
            Raylib.EndDrawing();
            frame++;

            if (screenshot != null && frame == shotFrame) Raylib.TakeScreenshot(screenshot);
            if (bench > 0 || fxDemo)
            {
                if (frame > 60) { simSum += game.SimMs; drawSum += game.DrawMs; frameSum += Raylib.GetFrameTime() * 1000; }
                if (frame >= benchFrames)
                {
                    int n = frame - 60;
                    Console.WriteLine($"Benchmark {bench} Gegner, {n} Frames: Sim {simSum / n:0.00} ms, Draw {drawSum / n:0.00} ms, " +
                                      $"Frame {frameSum / n:0.00} ms, Gegner am Ende {game.EnemyCount}, Projektile {game.ProjectileCount}, Orbs {game.OrbCount}, " +
                                      $"GC gen0 {GC.CollectionCount(0)}");
                    break;
                }
            }
        }
        Raylib.CloseWindow();
    }

    private static int ArgInt(string[] a, string key, int def)
    {
        int i = Array.IndexOf(a, key);
        return i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out var v) ? v : def;
    }

    private static string? ArgStr(string[] a, string key)
    {
        int i = Array.IndexOf(a, key);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }
}
