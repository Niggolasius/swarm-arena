using System.Numerics;
using Raylib_cs;
using SwarmArena.Rendering;

namespace SwarmArena.Gameplay;

/// <summary>
/// Kurzlebige Effekte als feste SoA-Pools (kein ECS, keine Allokationen):
/// Partikel, wegfliegende Leichen, Schadenszahlen.
/// Entfernen per Swap-Remove, Reihenfolge ist egal.
/// </summary>
public sealed class Effects
{
    /// <summary>
    /// Weiße, weich umrandete Ellipse (64x24) für alle Schatten. Ein Quad pro Schatten statt
    /// DrawEllipse (36 Dreiecke) – bei tausenden Figuren der Unterschied zwischen 1 und 15 ms.
    /// </summary>
    public static Texture2D ShadowTex;

    public static void InitShadowTex()
    {
        const int W = 64, H = 24;
        var img = Raylib.GenImageColor(W, H, new Color(255, 255, 255, 0));
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float dx = (x + 0.5f - W / 2f) / (W / 2f), dy = (y + 0.5f - H / 2f) / (H / 2f);
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float a = Math.Clamp((1f - d) * 12f, 0f, 1f);   // ~1 px weicher Rand
                if (a > 0) Raylib.ImageDrawPixel(ref img, x, y, new Color((byte)255, (byte)255, (byte)255, (byte)(255 * a)));
            }
        ShadowTex = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        Raylib.SetTextureFilter(ShadowTex, TextureFilter.Bilinear);
    }

    /// <summary>Schatten-Ellipse mit Mittelpunkt (cx, cy) und Halbachsen rx, ry.</summary>
    public static void DrawShadow(float cx, float cy, float rx, float ry, Color c) =>
        Raylib.DrawTexturePro(ShadowTex, new Rectangle(0, 0, 64, 24), new Rectangle(cx - rx, cy - ry, rx * 2, ry * 2), Vector2.Zero, 0, c);

    // ---- Partikel
    private const int MaxParticles = 30000;
    private readonly Vector2[] _pPos = new Vector2[MaxParticles];
    private readonly Vector2[] _pVel = new Vector2[MaxParticles];
    private readonly float[] _pLife = new float[MaxParticles];
    private readonly float[] _pMaxLife = new float[MaxParticles];
    private readonly float[] _pSize = new float[MaxParticles];
    private readonly Color[] _pColor = new Color[MaxParticles];
    public int ParticleCount { get; private set; }

    // ---- Leichen / Stücke (Fake-Ragdoll mit Höhe z, Schwerkraft und Aufprall)
    private const int MaxCorpses = 6000;
    private readonly Vector2[] _cPos = new Vector2[MaxCorpses];
    private readonly Vector2[] _cVel = new Vector2[MaxCorpses];
    private readonly float[] _cZ = new float[MaxCorpses];
    private readonly float[] _cVz = new float[MaxCorpses];
    private readonly float[] _cRot = new float[MaxCorpses];
    private readonly float[] _cSpin = new float[MaxCorpses];
    private readonly float[] _cLife = new float[MaxCorpses];
    private readonly float[] _cMaxLife = new float[MaxCorpses];
    private readonly Rectangle[] _cSrc = new Rectangle[MaxCorpses];   // Atlas-Region (ganzer Frame oder Stück)
    private readonly Color[] _cColor = new Color[MaxCorpses];         // nur für Platzhalter
    private readonly bool[] _cFlip = new bool[MaxCorpses];
    private readonly Texture2D[] _cTex = new Texture2D[MaxCorpses];   // Id 0 = Platzhalter
    private readonly float[] _cScale = new float[MaxCorpses];
    public int CorpseCount { get; private set; }

    // ---- Schadenszahlen
    private const int MaxNumbers = 160;
    private readonly Vector2[] _nPos = new Vector2[MaxNumbers];
    private readonly Vector2[] _nVel = new Vector2[MaxNumbers];
    private readonly float[] _nLife = new float[MaxNumbers];
    private readonly int[] _nValue = new int[MaxNumbers];
    private readonly byte[] _nKind = new byte[MaxNumbers];   // 0 normal, 1 Kill, 2 Krit
    private int _numberCount, _nextOverwrite;
    private const float NumberLife = 0.55f;
    private static readonly string[] NumberStrings = BuildNumberStrings(10000);

    private readonly Random _rng = new(99);

    public void Clear() { ParticleCount = 0; CorpseCount = 0; _numberCount = 0; }

    // ------------------------------------------------------------ Spawnen

    public void Burst(Vector2 pos, Vector2 dir, int count, float speed, float life, float size, Color color, float coneDeg = 360f)
    {
        float baseA = MathF.Atan2(dir.Y, dir.X);
        float cone = coneDeg * (MathF.PI / 180f);
        for (int i = 0; i < count && ParticleCount < MaxParticles; i++)
        {
            int k = ParticleCount++;
            float a = coneDeg >= 360f ? _rng.NextSingle() * MathF.Tau : baseA + (_rng.NextSingle() - 0.5f) * cone;
            float s = speed * (0.35f + 0.9f * _rng.NextSingle());
            _pPos[k] = pos;
            _pVel[k] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * s;
            _pMaxLife[k] = _pLife[k] = life * (0.6f + 0.8f * _rng.NextSingle());
            _pSize[k] = size * (0.6f + 0.8f * _rng.NextSingle());
            _pColor[k] = Vary(color);
        }
    }

    /// <summary>
    /// Todeseffekt. pieces = 1: ganze Leiche fliegt als Ragdoll. pieces = 2/3: Sprite zerfällt in pieces×pieces Stücke.
    /// </summary>
    public void Kill(Vector2 pos, Vector2 dir, Animation anim, float animTime, bool flip, int pieces,
                     float speed, float upSpeed, float spinDeg, float life)
    {
        if (life <= 0) return;
        Rectangle frame;
        float drawScale = anim.Scale;
        if (anim.Frames.Length > 0) frame = anim.Frames[Math.Clamp((int)animTime, 0, int.MaxValue) % anim.Frames.Length];
        else { frame = new Rectangle(0, 0, anim.FallbackSize, anim.FallbackSize); drawScale = 1f; }

        pieces = Math.Clamp(pieces, 1, 4);
        float pw = frame.Width / pieces, ph = frame.Height / pieces;
        float baseA = MathF.Atan2(dir.Y, dir.X);
        for (int py = 0; py < pieces; py++)
        for (int px = 0; px < pieces; px++)
        {
            if (CorpseCount >= MaxCorpses) return;
            int k = CorpseCount++;
            // Stücke fliegen zusätzlich von der Mitte weg
            var local = new Vector2((px + 0.5f) * pw - frame.Width / 2, (py + 0.5f) * ph - frame.Height / 2) * drawScale;
            if (flip) local.X = -local.X;
            float spread = pieces > 1 ? 1.4f : 0.7f;
            float a = baseA + (_rng.NextSingle() - 0.5f) * spread;
            var v = new Vector2(MathF.Cos(a), MathF.Sin(a)) * speed * (0.7f + 0.6f * _rng.NextSingle());
            if (pieces > 1) v += Vector2.Normalize(local + new Vector2(0.01f)) * speed * 0.35f;
            _cPos[k] = pos + local;
            _cVel[k] = v;
            _cZ[k] = 4f;
            _cVz[k] = upSpeed * (0.7f + 0.6f * _rng.NextSingle());
            _cRot[k] = 0;
            _cSpin[k] = spinDeg * (v.X >= 0 ? 1 : -1) * (0.6f + 0.8f * _rng.NextSingle());
            _cMaxLife[k] = _cLife[k] = life * (0.85f + 0.3f * _rng.NextSingle());
            _cSrc[k] = new Rectangle(frame.X + px * pw, frame.Y + py * ph, pw, ph);
            _cColor[k] = anim.FallbackColor;
            _cFlip[k] = flip && anim.Directions == 1;
            _cTex[k] = anim.Frames.Length > 0 ? anim.Texture : default;
            _cScale[k] = drawScale;
        }
    }

    /// <summary>
    /// Schadenszahl. Liegt eine junge Zahl (jünger als mergeAge) innerhalb mergeRadius, wird addiert statt
    /// eine neue zu stapeln: aus "3 3 3 3" wird eine wachsende "12" mit neuem Pop.
    /// </summary>
    public void Number(Vector2 pos, float value, byte kind, float mergeRadius, float mergeAge)
    {
        int v = Math.Max(0, (int)MathF.Round(value));
        if (mergeRadius > 0)
        {
            float r2 = mergeRadius * mergeRadius, minLife = NumberLife - mergeAge;
            int best = -1; float bestD = r2;
            for (int i = 0; i < _numberCount; i++)
            {
                if (_nLife[i] < minLife) continue;
                float d = Vector2.DistanceSquared(_nPos[i], pos);
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best >= 0)
            {
                _nValue[best] += v;
                _nKind[best] = Math.Max(_nKind[best], kind);
                _nLife[best] = NumberLife;            // Pop erneut auslösen, Lebenszeit auffrischen
                return;
            }
        }
        int k = _numberCount < MaxNumbers ? _numberCount++ : _nextOverwrite++ % MaxNumbers;
        _nPos[k] = pos + new Vector2((_rng.NextSingle() - 0.5f) * 18f, -8f - _rng.NextSingle() * 8f);
        _nVel[k] = new Vector2((_rng.NextSingle() - 0.5f) * 40f, -90f - 40f * _rng.NextSingle());
        _nLife[k] = NumberLife;
        _nValue[k] = v;
        _nKind[k] = kind;
    }

    private static string NumberText(int v) => v < NumberStrings.Length ? NumberStrings[v] : v.ToString();

    // ------------------------------------------------------------ Update

    public void Update(float dt)
    {
        float drag = MathF.Exp(-6f * dt);
        for (int k = 0; k < ParticleCount;)
        {
            if ((_pLife[k] -= dt) <= 0) { RemoveParticle(k); continue; }
            _pPos[k] += _pVel[k] * dt;
            _pVel[k] *= drag;
            k++;
        }

        const float gravity = 900f;
        for (int k = 0; k < CorpseCount;)
        {
            if ((_cLife[k] -= dt) <= 0) { RemoveCorpse(k); continue; }
            bool airborne = _cZ[k] > 0 || _cVz[k] > 0;
            if (airborne)
            {
                _cVz[k] -= gravity * dt;
                _cZ[k] += _cVz[k] * dt;
                if (_cZ[k] <= 0)
                {   // Aufprall: abprallen, Reibung, Drehung bremst
                    _cZ[k] = 0;
                    _cVz[k] = -_cVz[k] * 0.38f;
                    if (_cVz[k] < 40f) _cVz[k] = 0;
                    _cVel[k] *= 0.55f;
                    _cSpin[k] *= 0.45f;
                }
                _cRot[k] += _cSpin[k] * dt;
            }
            else
            {   // liegt: rutscht aus
                _cVel[k] *= MathF.Exp(-10f * dt);
            }
            _cPos[k] += _cVel[k] * dt;
            k++;
        }

        for (int k = 0; k < _numberCount;)
        {
            if ((_nLife[k] -= dt) <= 0)
            {
                int last = --_numberCount;
                _nPos[k] = _nPos[last]; _nVel[k] = _nVel[last]; _nLife[k] = _nLife[last];
                _nValue[k] = _nValue[last]; _nKind[k] = _nKind[last];
                continue;
            }
            _nPos[k] += _nVel[k] * dt;
            _nVel[k].Y += 260f * dt;   // Schwerkraft: Zahl springt hoch und fällt
            k++;
        }
    }

    private void RemoveParticle(int k)
    {
        int last = --ParticleCount;
        _pPos[k] = _pPos[last]; _pVel[k] = _pVel[last]; _pLife[k] = _pLife[last];
        _pMaxLife[k] = _pMaxLife[last]; _pSize[k] = _pSize[last]; _pColor[k] = _pColor[last];
    }

    private void RemoveCorpse(int k)
    {
        int l = --CorpseCount;
        _cPos[k] = _cPos[l]; _cVel[k] = _cVel[l]; _cZ[k] = _cZ[l]; _cVz[k] = _cVz[l];
        _cRot[k] = _cRot[l]; _cSpin[k] = _cSpin[l]; _cLife[k] = _cLife[l]; _cMaxLife[k] = _cMaxLife[l];
        _cSrc[k] = _cSrc[l]; _cColor[k] = _cColor[l]; _cFlip[k] = _cFlip[l]; _cTex[k] = _cTex[l]; _cScale[k] = _cScale[l];
    }

    // ------------------------------------------------------------ Draw (innerhalb BeginMode2D)

    /// <summary>Schatten (Formen-Pass). Getrennt, damit die Textur nicht pro Leiche wechselt.</summary>
    public void DrawCorpseShadows(Vector2 viewMin, Vector2 viewMax, float scale)
    {
        for (int k = 0; k < CorpseCount; k++)
        {
            var p = _cPos[k];
            if (p.X < viewMin.X || p.Y < viewMin.Y || p.X > viewMax.X || p.Y > viewMax.Y) continue;
            float t = _cLife[k] / _cMaxLife[k];
            float w = MathF.Max(_cSrc[k].Width * _cScale[k], 4f) * scale * 0.7f * (1f - MathF.Min(_cZ[k], 60f) / 120f);
            byte alpha = (byte)(70 * MathF.Min(1f, t * 3f));
            DrawShadow(p.X, p.Y + _cSrc[k].Height * _cScale[k] * 0.3f * scale, w * 0.5f, w * 0.18f, new Color((byte)0, (byte)0, (byte)0, alpha));
        }
    }

    public void DrawCorpses(Vector2 viewMin, Vector2 viewMax, float scale)
    {
        for (int k = 0; k < CorpseCount; k++)
        {
            var p = _cPos[k];
            if (p.X < viewMin.X || p.Y < viewMin.Y || p.X > viewMax.X || p.Y > viewMax.Y) continue;
            float t = _cLife[k] / _cMaxLife[k];
            byte alpha = (byte)(255 * MathF.Min(1f, t * 3f));          // erst am Ende ausblenden
            byte shade = (byte)(140 + 115 * MathF.Min(1f, t * 1.5f));  // liegt → leicht dunkler
            var src = _cSrc[k];
            float sc = scale * _cScale[k];
            var dest = new Rectangle(p.X, p.Y - _cZ[k], src.Width * sc, src.Height * sc);
            var origin = new Vector2(dest.Width / 2, dest.Height / 2);
            if (_cTex[k].Id != 0)
            {
                if (_cFlip[k]) src.Width = -src.Width;
                Raylib.DrawTexturePro(_cTex[k], src, dest, origin, _cRot[k], new Color(shade, shade, shade, alpha));
            }
            else
            {
                var c = _cColor[k]; c.A = alpha;
                Raylib.DrawRectanglePro(dest, origin, _cRot[k], c);
            }
        }
    }

    public void DrawParticles(Vector2 viewMin, Vector2 viewMax)
    {
        for (int k = 0; k < ParticleCount; k++)
        {
            var p = _pPos[k];
            if (p.X < viewMin.X || p.Y < viewMin.Y || p.X > viewMax.X || p.Y > viewMax.Y) continue;
            float t = _pLife[k] / _pMaxLife[k];
            float sz = _pSize[k] * (0.4f + 0.6f * t);
            var c = _pColor[k];
            c.A = (byte)(c.A * MathF.Min(1f, t * 1.5f));
            Raylib.DrawRectangleV(p - new Vector2(sz / 2), new Vector2(sz, sz), c);
        }
    }

    /// <summary>Zahlen in Bildschirmkoordinaten, damit sie unabhängig vom Zoom scharf bleiben.</summary>
    public void DrawNumbers(Camera2D cam, float scale)
    {
        var font = Raylib.GetFontDefault();
        for (int k = 0; k < _numberCount; k++)
        {
            float age = NumberLife - _nLife[k];
            float pop = age < 0.08f ? 1f + 0.8f * (1f - age / 0.08f) : 1f;     // kurzer Pop beim Erscheinen
            float baseSize = _nKind[k] switch { 2 => 22f, 1 => 15f, _ => 11f } * scale * pop;
            var color = _nKind[k] switch
            {
                2 => new Color(255, 214, 60, 255),
                1 => new Color(255, 255, 255, 255),
                _ => new Color(235, 235, 235, 255),
            };
            color.A = (byte)(255 * MathF.Min(1f, _nLife[k] / 0.25f));
            var screen = Raylib.GetWorldToScreen2D(_nPos[k], cam);
            string s = NumberText(_nValue[k]);
            var size = Raylib.MeasureTextEx(font, s, baseSize, 1);
            var pos = screen - size / 2;
            Raylib.DrawTextEx(font, s, pos + new Vector2(2, 2), baseSize, 1, new Color((byte)0, (byte)0, (byte)0, (byte)(color.A * 0.7f)));
            Raylib.DrawTextEx(font, s, pos, baseSize, 1, color);
        }
    }

    private Color Vary(Color c)
    {
        float v = 0.75f + 0.5f * _rng.NextSingle();
        return new Color((byte)Math.Min(255, c.R * v), (byte)Math.Min(255, c.G * v), (byte)Math.Min(255, c.B * v), c.A);
    }

    private static string[] BuildNumberStrings(int n)
    {
        var a = new string[n];
        for (int i = 0; i < n; i++) a[i] = i.ToString();
        return a;
    }
}
