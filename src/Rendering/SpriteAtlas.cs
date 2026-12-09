using System.Globalization;
using Raylib_cs;

namespace SwarmArena.Rendering;

/// <summary>
/// Ein Sprite-Atlas: PNG + Textliste "name x y w h" pro Zeile.
/// Unterstützt: 0x72-Pack (0x72_DungeonTilesetII_v*.png + tile_list_v*) und
/// eigene Atlanten (name.png + name.tiles, z. B. vom SpriteBaker).
/// </summary>
public sealed class SpriteAtlas : IDisposable
{
    public Texture2D Texture { get; private set; }
    public bool Loaded { get; private set; }
    public string Name { get; private set; } = "";
    private readonly Dictionary<string, Rectangle> _regions = new(StringComparer.Ordinal);

    public bool TryGet(string name, out Rectangle rect) => _regions.TryGetValue(name, out rect);

    /// <summary>Lädt alle Atlanten unter assetsDir. Status beschreibt, was gefunden wurde.</summary>
    public static List<SpriteAtlas> LoadAll(string assetsDir, out string status)
    {
        var list = new List<SpriteAtlas>();
        if (!Directory.Exists(assetsDir)) { status = $"Ordner fehlt: {assetsDir}"; return list; }

        string? png72 = Directory.EnumerateFiles(assetsDir, "0x72_DungeonTilesetII_v*.png", SearchOption.AllDirectories).OrderByDescending(p => p).FirstOrDefault();
        string? list72 = Directory.EnumerateFiles(assetsDir, "tile_list_v*", SearchOption.AllDirectories).OrderByDescending(p => p).FirstOrDefault();
        if (png72 != null && list72 != null) list.Add(Load(png72, list72, smooth: false));

        foreach (var tiles in Directory.EnumerateFiles(assetsDir, "*.tiles", SearchOption.AllDirectories))
        {
            var png = Path.ChangeExtension(tiles, ".png");
            if (File.Exists(png)) list.Add(Load(png, tiles, smooth: !File.ReadLines(tiles).FirstOrDefault()?.StartsWith("#pixel") ?? true));
        }
        list.RemoveAll(a => !a.Loaded);
        status = list.Count == 0 ? "Kein Atlas gefunden, Platzhalter aktiv" : "Atlanten: " + string.Join(", ", list.Select(a => a.Name));
        return list;
    }

    private static SpriteAtlas Load(string png, string listFile, bool smooth)
    {
        var a = new SpriteAtlas { Name = Path.GetFileNameWithoutExtension(png) };
        var inv = CultureInfo.InvariantCulture;
        foreach (var raw in File.ReadLines(listFile))
        {
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5 || raw.StartsWith("#")) continue;
            a._regions[parts[0]] = new Rectangle(float.Parse(parts[1], inv), float.Parse(parts[2], inv),
                                                 float.Parse(parts[3], inv), float.Parse(parts[4], inv));
        }
        var tex = Raylib.LoadTexture(png);
        if (smooth)
        {
            // Gerenderte 3D-Sprites: Mipmaps + trilinear, damit sie beim Rauszoomen nicht flimmern
            Raylib.GenTextureMipmaps(ref tex);
            Raylib.SetTextureFilter(tex, TextureFilter.Trilinear);
        }
        else Raylib.SetTextureFilter(tex, TextureFilter.Point);
        a.Texture = tex;
        a.Loaded = tex.Id != 0 && a._regions.Count > 0;
        return a;
    }

    public void Dispose()
    {
        if (Texture.Id != 0) Raylib.UnloadTexture(Texture);
    }
}
