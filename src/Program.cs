using Raylib_cs;
using SwarmArena.Gameplay;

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
        bool capped = false;

        using var game = new Game(Path.Combine(AppContext.BaseDirectory, "assets"));
        if (bench > 0) { game.StressTarget = bench; game.SetStressMode(true); }
        if (args.Contains("--nosep")) game.Separation = false;

        int frame = 0;
        double simSum = 0, drawSum = 0, frameSum = 0;
        while (!Raylib.WindowShouldClose())
        {
            if (Raylib.IsKeyPressed(KeyboardKey.F4)) { capped = !capped; Raylib.SetTargetFPS(capped ? 60 : 0); }
            float dt = bench > 0 ? 1f / 60f : MathF.Min(Raylib.GetFrameTime(), 1f / 20f);

            game.Update(dt);
            Raylib.BeginDrawing();
            game.Draw(Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
            Raylib.EndDrawing();
            frame++;

            if (screenshot != null && frame == Math.Min(300, benchFrames)) Raylib.TakeScreenshot(screenshot);
            if (bench > 0)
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
