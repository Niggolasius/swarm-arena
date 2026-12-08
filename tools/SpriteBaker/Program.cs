using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Raylib_cs;

// Sprite-Baker: rendert KayKit-3D-Figuren (GLB) aus 8 Richtungen in einen Sprite-Atlas.
// Aufruf (aus dem Repo-Root):
//   dotnet run -c Release --project tools/SpriteBaker -- art/kaykit assets/kaykit
// Ausgabe: assets/kaykit/kaykit.png + kaykit.tiles (Format "name x y w h" wie die 0x72-tile_list)

unsafe
{
    string src = args.Length > 0 ? args[0] : "art/kaykit";
    string dst = args.Length > 1 ? args[1] : "assets/kaykit";
    Directory.CreateDirectory(dst);

    // ---------------------------------------------------------------- Konfiguration
    const int Cell = 64;            // Endgröße einer Zelle in Pixeln
    const int Super = 4;            // Supersampling-Faktor (Kantenglättung)
    const float Elevation = 38f;    // Kamerawinkel über dem Boden (Grad)
    string[] characters = { "Knight", "Barbarian", "Mage", "Rogue", "Ranger",
                            "Skeleton_Minion", "Skeleton_Warrior", "Skeleton_Rogue", "Skeleton_Mage" };
    // (Animationsname im GLB, Kurzname im Atlas, Anzahl Frames, Schleife?)
    (string Clip, string Short, int Frames)[] clips =
    {
        ("Idle_A", "idle", 6),
        ("Running_A", "run", 8),
        ("Walking_A", "walk", 8),
        ("Hit_A", "hit", 4),
    };

    Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
    Raylib.SetConfigFlags(ConfigFlags.HiddenWindow);
    Raylib.InitWindow(320, 240, "SpriteBaker");

    // ---------------------------------------------------------------- Animationen laden + auf Modell-Knochen umsortieren
    // Die Animations-GLBs haben eine andere Knochenreihenfolge als die Figuren. raylib ordnet nur per Index zu,
    // deshalb wird hier per Knochenname neu sortiert.
    var animFiles = Directory.GetFiles(Path.Combine(src, "animations"), "*.glb");
    var clipSource = new Dictionary<string, (ModelAnimation Anim, string[] Bones)>();
    foreach (var f in animFiles)
    {
        var rig = Raylib.LoadModel(f);
        var names = new string[rig.Skeleton.BoneCount];
        for (int b = 0; b < names.Length; b++) names[b] = new string((sbyte*)rig.Skeleton.Bones[b].Name);
        int n = 0;
        var anims = Raylib.LoadModelAnimations(f, ref n);
        for (int i = 0; i < n; i++)
        {
            // Raylib-cs 8.1 deklariert Name als char[32], die native Struktur hält dort einen Zeiger.
            string name = new string(*(sbyte**)&anims[i].Name);
            clipSource[name] = (anims[i], names);
        }
    }
    Console.WriteLine($"Animationen: {string.Join(", ", clipSource.Keys)}");

    // Unveränderte Kopie aller Posen (Quell-Reihenfolge), wird pro Figur neu einsortiert
    var pristine = new Dictionary<string, Transform[][]>();
    foreach (var (key, (anim, bones)) in clipSource)
    {
        var copy = new Transform[anim.KeyFrameCount][];
        for (int f = 0; f < copy.Length; f++)
        {
            copy[f] = new Transform[bones.Length];
            for (int bi = 0; bi < bones.Length; bi++) copy[f][bi] = anim.KeyframePoses[f][bi];
        }
        pristine[key] = copy;
    }

    var renderTarget = Raylib.LoadRenderTexture(Cell * Super, Cell * Super);
    var shader = Raylib.LoadShaderFromMemory(VertexShader, FragmentShader);
    int lightDirLoc = Raylib.GetShaderLocation(shader, "lightDir");

    // Einheitlicher Maßstab: Ortho-Höhe aus der größten Figur
    float orthoHeight = 0;
    foreach (var c in characters)
    {
        var m = Raylib.LoadModel(Path.Combine(src, "characters", c + ".glb"));
        var bb = Raylib.GetModelBoundingBox(m);
        orthoHeight = MathF.Max(orthoHeight, (bb.Max.Y - bb.Min.Y));
        Raylib.UnloadModel(m);
    }
    orthoHeight *= 1.02f;
    Console.WriteLine($"Ortho-Höhe {orthoHeight:0.00}");

    var frames = new List<(string Name, Image Img)>();
    foreach (var charName in characters)
    {
        var model = Raylib.LoadModel(Path.Combine(src, "characters", charName + ".glb"));
        for (int m = 0; m < model.MaterialCount; m++) model.Materials[m].Shader = shader;
        var modelBones = new string[model.Skeleton.BoneCount];
        for (int b = 0; b < modelBones.Length; b++) modelBones[b] = new string((sbyte*)model.Skeleton.Bones[b].Name);

        foreach (var (clip, shortName, frameCount) in clips)
        {
            if (!clipSource.TryGetValue(clip, out var source)) { Console.WriteLine($"  fehlt: {clip}"); continue; }
            var anim = source.Anim;
            Retarget(anim, pristine[clip], source.Bones, modelBones);

            for (int dir = 0; dir < 8; dir++)
            {
                // Richtung d: Blick nach (−sin(d·45°), cos(d·45°)) in Bildschirmkoordinaten (0 = zur Kamera)
                float a = dir * MathF.PI / 4f;
                float fx = -MathF.Sin(a), fz = MathF.Cos(a);
                float yaw = MathF.Atan2(fx, fz);
                model.Transform = Raymath.MatrixRotateY(yaw);

                for (int f = 0; f < frameCount; f++)
                {
                    float key = (anim.KeyFrameCount - 1) * (f / (float)frameCount);
                    Raylib.UpdateModelAnimation(model, anim, key);

                    float elev = Elevation * MathF.PI / 180f;
                    var target = new Vector3(0, orthoHeight * 0.40f, 0);
                    var camPos = target + new Vector3(0, MathF.Sin(elev), MathF.Cos(elev)) * 10f;
                    var cam = new Camera3D(camPos, target, Vector3.UnitY, orthoHeight, CameraProjection.Orthographic);

                    var light = Vector3.Normalize(new Vector3(-0.5f, 1f, 0.7f));
                    Raylib.SetShaderValue(shader, lightDirLoc, light, ShaderUniformDataType.Vec3);

                    Raylib.BeginTextureMode(renderTarget);
                    Raylib.ClearBackground(new Color(0, 0, 0, 0));
                    Raylib.BeginMode3D(cam);
                    Raylib.DrawModel(model, Vector3.Zero, 1f, Color.White);
                    Raylib.EndMode3D();
                    Raylib.EndTextureMode();

                    var img = Raylib.LoadImageFromTexture(renderTarget.Texture);
                    Raylib.ImageFlipVertical(ref img);
                    Raylib.ImageResize(ref img, Cell, Cell);
                    Outline(ref img, new Color(20, 16, 24, 255));
                    frames.Add(($"{charName.ToLowerInvariant()}_{shortName}_d{dir}_f{f}", img));
                }
            }
        }
        Console.WriteLine($"{charName}: fertig ({frames.Count} Frames gesamt)");
        Raylib.UnloadModel(model);
    }

    // ---------------------------------------------------------------- Atlas packen
    int cols = 4096 / Cell;
    int rows = (frames.Count + cols - 1) / cols;
    var atlas = Raylib.GenImageColor(cols * Cell, rows * Cell, new Color(0, 0, 0, 0));
    var sb = new StringBuilder();
    for (int i = 0; i < frames.Count; i++)
    {
        int x = i % cols * Cell, y = i / cols * Cell;
        Raylib.ImageDraw(ref atlas, frames[i].Img, new Rectangle(0, 0, Cell, Cell), new Rectangle(x, y, Cell, Cell), Color.White);
        sb.Append(frames[i].Name).Append(' ').Append(x).Append(' ').Append(y).Append(' ').Append(Cell).Append(' ').Append(Cell).Append('\n');
        Raylib.UnloadImage(frames[i].Img);
    }
    Raylib.ExportImage(atlas, Path.Combine(dst, "kaykit.png"));
    File.WriteAllText(Path.Combine(dst, "kaykit.tiles"), sb.ToString());
    File.WriteAllText(Path.Combine(dst, "LICENSE.txt"),
        "KayKit Adventurers 2.0 + Skeletons 1.1 von Kay Lousberg (www.kaylousberg.com)\nLizenz: CC0 1.0\nGerendert mit tools/SpriteBaker aus art/kaykit.\n");
    Console.WriteLine($"Atlas: {cols * Cell}x{rows * Cell}, {frames.Count} Frames → {dst}");
    Raylib.CloseWindow();
}

// Schreibt die Posen (Quell-Reihenfolge) in der Knochenreihenfolge des Modells in den nativen Puffer der Animation.
// Root-Bewegung (X/Z des Wurzelknochens) wird entfernt, damit die Figur auf der Stelle läuft.
static unsafe void Retarget(ModelAnimation anim, Transform[][] src, string[] srcBones, string[] modelBones)
{
    int bones = modelBones.Length;
    if (bones != srcBones.Length) throw new InvalidOperationException("Knochenanzahl passt nicht");
    var map = new int[bones];
    for (int b = 0; b < bones; b++)
    {
        map[b] = Array.IndexOf(srcBones, modelBones[b]);
        if (map[b] < 0) throw new InvalidOperationException($"Knochen {modelBones[b]} fehlt in der Animation");
    }
    for (int f = 0; f < anim.KeyFrameCount; f++)
    {
        var pose = anim.KeyframePoses[f];
        for (int b = 0; b < bones; b++) pose[b] = src[f][map[b]];
        int root = Array.IndexOf(modelBones, "root");
        if (root >= 0)
        {
            var r0 = pose[root];
            pose[root] = new Transform { Translation = new Vector3(0, r0.Translation.Y, 0), Rotation = r0.Rotation, Scale = r0.Scale };
        }
    }
}

// 1-Pixel-Outline um alle sichtbaren Pixel: macht die Figuren im Gewühl lesbar.
static unsafe void Outline(ref Image img, Color color)
{
    Raylib.ImageFormat(ref img, PixelFormat.UncompressedR8G8B8A8);
    int w = img.Width, h = img.Height;
    var px = (Color*)img.Data;
    var copy = new byte[w * h];
    for (int i = 0; i < w * h; i++) copy[i] = px[i].A;
    for (int y = 0; y < h; y++)
    for (int x = 0; x < w; x++)
    {
        int i = y * w + x;
        if (copy[i] > 100) continue;
        bool edge = (x > 0 && copy[i - 1] > 100) || (x < w - 1 && copy[i + 1] > 100)
                 || (y > 0 && copy[i - w] > 100) || (y < h - 1 && copy[i + w] > 100);
        if (edge) px[i] = color;
    }
}

partial class Program
{
    const string VertexShader = """
        #version 330
        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec3 vertexNormal;
        in vec4 vertexColor;
        uniform mat4 mvp;
        uniform mat4 matModel;
        uniform mat4 matNormal;
        out vec2 fragTexCoord;
        out vec3 fragNormal;
        void main() {
            fragTexCoord = vertexTexCoord;
            fragNormal = normalize(vec3(matNormal * vec4(vertexNormal, 0.0)));
            gl_Position = mvp * vec4(vertexPosition, 1.0);
        }
        """;

    // Weiches Toon-Licht: Grundhelligkeit + zwei Stufen Lambert, passt zum KayKit-Gradient-Look
    const string FragmentShader = """
        #version 330
        in vec2 fragTexCoord;
        in vec3 fragNormal;
        uniform sampler2D texture0;
        uniform vec4 colDiffuse;
        uniform vec3 lightDir;
        out vec4 finalColor;
        void main() {
            vec4 tex = texture(texture0, fragTexCoord) * colDiffuse;
            float ndl = max(dot(normalize(fragNormal), normalize(lightDir)), 0.0);
            float light = 0.62 + 0.48 * smoothstep(0.0, 0.6, ndl);
            finalColor = vec4(tex.rgb * light, tex.a);
        }
        """;
}
