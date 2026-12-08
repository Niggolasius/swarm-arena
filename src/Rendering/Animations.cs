using Raylib_cs;

namespace SwarmArena.Rendering;

public sealed class Animation
{
    public required string Name;
    public Rectangle[] Frames = Array.Empty<Rectangle>();
    public float Fps = 8f;
    public Color FallbackColor = Color.Magenta;
    public float FallbackSize = 12f;
}

/// <summary>
/// Registry aller Animationen. Entities speichern nur eine ushort-ID.
/// Frames werden aus dem Atlas aufgelöst: "{basis}_f0", "{basis}_f1", ...
/// </summary>
public sealed class Animations
{
    private readonly List<Animation> _all = new();
    public Animation this[ushort id] => _all[id];

    public ushort Register(string baseName, Color fallback, float fallbackSize, float fps = 8f)
    {
        _all.Add(new Animation { Name = baseName, FallbackColor = fallback, FallbackSize = fallbackSize, Fps = fps });
        return (ushort)(_all.Count - 1);
    }

    /// <summary>Nach dem Laden des Atlas aufrufen. Probiert Kandidatennamen der Reihe nach.</summary>
    public void Resolve(SpriteAtlas atlas)
    {
        if (!atlas.Loaded) return;
        foreach (var a in _all)
        {
            foreach (var candidate in a.Name.Split('|'))
            {
                var frames = new List<Rectangle>();
                if (atlas.TryGet(candidate, out var single)) frames.Add(single);
                else
                    for (int f = 0; atlas.TryGet($"{candidate}_f{f}", out var r); f++) frames.Add(r);
                if (frames.Count > 0) { a.Frames = frames.ToArray(); break; }
            }
        }
    }
}
