using Raylib_cs;

namespace SwarmArena.Rendering;

public sealed class Animation
{
    public required string Name;
    public Rectangle[] Frames = Array.Empty<Rectangle>();
    public Texture2D Texture;   // Atlas, in dem die Frames liegen
    public float Fps = 8f;
    public Color FallbackColor = Color.Magenta;
    public float FallbackSize = 12f;
    /// <summary>1 = ein Bildsatz, gespiegelt für links. 8 = acht Richtungsvarianten
    /// als aufeinanderfolgende IDs (0 = Süden/zur Kamera, dann im Uhrzeigersinn).</summary>
    public int Directions = 1;
    public bool Smooth;      // bilinear statt Pixel-Art (für gebackene 3D-Sprites)
    public float Scale = 1f; // Zeichengröße relativ zur Atlas-Pixelgröße
}

/// <summary>
/// Registry aller Animationen. Entities speichern nur eine ushort-ID.
/// Frames werden aus dem Atlas aufgelöst: "{basis}_f0", "{basis}_f1", ...
/// </summary>
public sealed class Animations
{
    private readonly List<Animation> _all = new();
    public Animation this[ushort id] => _all[id];

    public ushort Register(string baseName, Color fallback, float fallbackSize, float fps = 8f, float scale = 1f)
    {
        _all.Add(new Animation { Name = baseName, FallbackColor = fallback, FallbackSize = fallbackSize, Fps = fps, Scale = scale });
        return (ushort)(_all.Count - 1);
    }

    /// <summary>Registriert "{base}_d0" … "{base}_d7" als 8 aufeinanderfolgende IDs, gibt die erste zurück.</summary>
    public ushort RegisterDirectional(string baseName, Color fallback, float fallbackSize, float fps, float scale)
    {
        ushort first = 0;
        for (int d = 0; d < 8; d++)
        {
            var id = Register($"{baseName}_d{d}", fallback, fallbackSize, fps);
            _all[id].Directions = 8;
            _all[id].Smooth = true;
            _all[id].Scale = scale;
            if (d == 0) first = id;
        }
        return first;
    }

    /// <summary>Wählt bei Richtungs-Animationen die passende Variante zur Blickrichtung.</summary>
    public ushort ForDirection(ushort id, System.Numerics.Vector2 facing)
    {
        if (_all[id].Directions != 8 || facing == System.Numerics.Vector2.Zero) return id;
        // 0 = nach unten (+Y), im Uhrzeigersinn aus Kamerasicht: 1 = unten-links, 2 = links, ...
        float a = MathF.Atan2(-facing.X, facing.Y);              // 0 bei +Y
        int d = ((int)MathF.Round(a / (MathF.PI / 4f)) + 8) % 8;
        return (ushort)(id + d);
    }

    /// <summary>Nach dem Laden der Atlanten aufrufen. Probiert Kandidatennamen ("a|b") und Atlanten der Reihe nach.</summary>
    public void Resolve(IReadOnlyList<SpriteAtlas> atlases)
    {
        foreach (var a in _all)
        {
            foreach (var candidate in a.Name.Split('|'))
            {
                foreach (var atlas in atlases)
                {
                    var frames = new List<Rectangle>();
                    if (atlas.TryGet(candidate, out var single)) frames.Add(single);
                    else
                        for (int f = 0; atlas.TryGet($"{candidate}_f{f}", out var r); f++) frames.Add(r);
                    if (frames.Count == 0) continue;
                    a.Frames = frames.ToArray();
                    a.Texture = atlas.Texture;
                    goto next;
                }
            }
            next:;
        }
    }

    public bool Has(ushort id) => _all[id].Frames.Length > 0;
}
