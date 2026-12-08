using System.Globalization;
using Raylib_cs;

namespace SwarmArena.Rendering;

/// <summary>
/// Lädt einen Sprite-Atlas: eine PNG plus eine Textliste "name x y w h" pro Zeile
/// (Format der tile_list aus dem 0x72-Pack). Ein anderes Pack braucht nur eine andere Liste.
/// Fehlt der Atlas, bleibt <see cref="Loaded"/> false und der Renderer zeichnet farbige Platzhalter.
/// </summary>
public sealed class SpriteAtlas : IDisposable
{
    public Texture2D Texture { get; private set; }
    public bool Loaded { get; private set; }
    public string Status { get; private set; } = "kein Atlas";
    private readonly Dictionary<string, Rectangle> _regions = new(StringComparer.Ordinal);

    public bool TryGet(string name, out Rectangle rect) => _regions.TryGetValue(name, out rect);

    public void LoadFromFolder(string assetsDir)
    {
        if (!Directory.Exists(assetsDir)) { Status = $"Ordner fehlt: {assetsDir}"; return; }

        string? png = Directory.EnumerateFiles(assetsDir, "0x72_DungeonTilesetII_v*.png", SearchOption.AllDirectories)
            .OrderByDescending(p => p).FirstOrDefault();
        string? list = Directory.EnumerateFiles(assetsDir, "tile_list_v*", SearchOption.AllDirectories)
            .OrderByDescending(p => p).FirstOrDefault();

        if (png is null || list is null)
        {
            Status = "0x72-Atlas nicht gefunden, Platzhalter aktiv (siehe assets/README.md)";
            return;
        }

        foreach (var raw in File.ReadLines(list))
        {
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5) continue;
            var inv = CultureInfo.InvariantCulture;
            _regions[parts[0]] = new Rectangle(
                float.Parse(parts[1], inv), float.Parse(parts[2], inv),
                float.Parse(parts[3], inv), float.Parse(parts[4], inv));
        }

        Texture = Raylib.LoadTexture(png);
        Raylib.SetTextureFilter(Texture, TextureFilter.Point);
        Loaded = Texture.Id != 0 && _regions.Count > 0;
        Status = Loaded ? $"Atlas: {Path.GetFileName(png)} ({_regions.Count} Regionen)" : "Atlas konnte nicht geladen werden";
    }

    public void Dispose()
    {
        if (Texture.Id != 0) Raylib.UnloadTexture(Texture);
    }
}
