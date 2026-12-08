using System.Runtime.InteropServices;
using Raylib_cs;

namespace SwarmArena.Audio;

public enum SfxId { Hit, Kill, Crit, Shoot, Pickup, PlayerHurt, LevelUp }

/// <summary>
/// Prozedural erzeugte Sounds (keine Dateien nötig). Jeder Sound hat mehrere Aliase,
/// damit er sich überlappen kann. Pro Frame ist die Anzahl gleicher Sounds gedeckelt,
/// sonst wird es im Schwarm zur Geräuschwand.
/// </summary>
public sealed unsafe class Sfx : IDisposable
{
    private const int SampleRate = 44100;
    private const int Voices = 10;
    private readonly Sound[][] _sounds = new Sound[7][];
    private readonly int[] _next = new int[7];
    private readonly int[] _playedThisFrame = new int[7];
    private static readonly int[] MaxPerFrame = { 3, 3, 2, 1, 2, 1, 1 };
    private readonly Random _rng = new(5);
    public bool Ready { get; }

    public Sfx()
    {
        Raylib.InitAudioDevice();
        Ready = Raylib.IsAudioDeviceReady();
        if (!Ready) return;
        Create(SfxId.Hit, GenHit());
        Create(SfxId.Kill, GenKill());
        Create(SfxId.Crit, GenCrit());
        Create(SfxId.Shoot, GenShoot());
        Create(SfxId.Pickup, GenPickup());
        Create(SfxId.PlayerHurt, GenHurt());
        Create(SfxId.LevelUp, GenLevelUp());
    }

    public void BeginFrame() => Array.Clear(_playedThisFrame);

    public void Play(SfxId id, float volume, float pitch = 1f, float pitchVariance = 0f)
    {
        if (!Ready) return;
        int i = (int)id;
        if (_playedThisFrame[i]++ >= MaxPerFrame[i]) return;
        var voices = _sounds[i];
        var s = voices[_next[i]];
        _next[i] = (_next[i] + 1) % voices.Length;
        Raylib.SetSoundVolume(s, Math.Clamp(volume, 0f, 1f));
        Raylib.SetSoundPitch(s, pitch * (1f + (_rng.NextSingle() * 2f - 1f) * pitchVariance));
        Raylib.PlaySound(s);
    }

    private void Create(SfxId id, float[] samples)
    {
        var pcm = new short[samples.Length];
        for (int i = 0; i < samples.Length; i++) pcm[i] = (short)(Math.Clamp(samples[i], -1f, 1f) * 32767);
        Sound baseSound;
        fixed (short* p = pcm)
        {
            var wave = new Wave { FrameCount = (uint)pcm.Length, SampleRate = SampleRate, SampleSize = 16, Channels = 1, Data = p };
            baseSound = Raylib.LoadSoundFromWave(wave);   // kopiert die Daten
        }
        var arr = new Sound[Voices];
        arr[0] = baseSound;
        for (int v = 1; v < Voices; v++) arr[v] = Raylib.LoadSoundAlias(baseSound);
        _sounds[(int)id] = arr;
    }

    // ------------------------------------------------------------ Synthese

    private static float[] Buf(float seconds) => new float[(int)(seconds * SampleRate)];

    /// <summary>Dumpfer Schlag: Sinus mit schnellem Pitch-Abfall + kurzer Rauschanteil.</summary>
    private static float[] GenHit()
    {
        var b = Buf(0.09f); var rng = new Random(1); double ph = 0;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SampleRate, k = t / 0.09f;
            float f = 260f * MathF.Exp(-t * 40f) + 70f;
            ph += 2 * Math.PI * f / SampleRate;
            float body = (float)Math.Sin(ph) * MathF.Exp(-t * 35f);
            float noise = (rng.NextSingle() * 2 - 1) * MathF.Exp(-t * 120f) * 0.6f;
            b[i] = (body * 0.9f + noise) * (1f - k * 0.2f);
        }
        return b;
    }

    /// <summary>Kill: tieferer, längerer Thump + gefiltertes Knirschen.</summary>
    private static float[] GenKill()
    {
        var b = Buf(0.22f); var rng = new Random(2); double ph = 0; float lp = 0;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SampleRate;
            float f = 180f * MathF.Exp(-t * 22f) + 45f;
            ph += 2 * Math.PI * f / SampleRate;
            float body = MathF.Tanh((float)Math.Sin(ph) * 2.2f) * MathF.Exp(-t * 16f);
            lp += ((rng.NextSingle() * 2 - 1) - lp) * 0.25f;   // Tiefpass-Rauschen = Knirschen
            float crunch = lp * MathF.Exp(-t * 28f) * 1.4f;
            b[i] = body * 0.85f + crunch;
        }
        return b;
    }

    /// <summary>Krit: heller metallischer Anschlag über einem Thump.</summary>
    private static float[] GenCrit()
    {
        var b = Buf(0.25f); var rng = new Random(3); double ph = 0, ph2 = 0, ph3 = 0;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SampleRate;
            ph += 2 * Math.PI * (200f * MathF.Exp(-t * 30f) + 60f) / SampleRate;
            ph2 += 2 * Math.PI * 1830f / SampleRate;
            ph3 += 2 * Math.PI * 2710f / SampleRate;
            float thump = (float)Math.Sin(ph) * MathF.Exp(-t * 20f);
            float ring = ((float)Math.Sin(ph2) + 0.6f * (float)Math.Sin(ph3)) * MathF.Exp(-t * 18f) * 0.35f;
            float noise = (rng.NextSingle() * 2 - 1) * MathF.Exp(-t * 90f) * 0.5f;
            b[i] = thump * 0.8f + ring + noise;
        }
        return b;
    }

    private static float[] GenShoot()
    {
        var b = Buf(0.06f); var rng = new Random(4); float lp = 0;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SampleRate;
            lp += ((rng.NextSingle() * 2 - 1) - lp) * 0.5f;
            b[i] = lp * MathF.Exp(-t * 60f) * 0.5f;
        }
        return b;
    }

    private static float[] GenPickup()
    {
        var b = Buf(0.07f); double ph = 0;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SampleRate;
            ph += 2 * Math.PI * (1100f + 9000f * t) / SampleRate;
            b[i] = (float)Math.Sin(ph) * MathF.Exp(-t * 45f) * 0.45f;
        }
        return b;
    }

    private static float[] GenHurt()
    {
        var b = Buf(0.25f); var rng = new Random(6); double ph = 0;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SampleRate;
            ph += 2 * Math.PI * (210f - 300f * t) / SampleRate;
            float saw = (float)(ph / Math.PI % 2.0) - 1f;
            b[i] = (saw * 0.5f + (rng.NextSingle() * 2 - 1) * 0.3f) * MathF.Exp(-t * 10f);
        }
        return b;
    }

    private static float[] GenLevelUp()
    {
        var b = Buf(0.42f); double ph = 0;
        float[] notes = { 523.25f, 659.25f, 783.99f };
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)SampleRate;
            int n = Math.Min((int)(t / 0.12f), 2);
            float lt = t - n * 0.12f;
            ph += 2 * Math.PI * notes[n] / SampleRate;
            float sq = Math.Sin(ph) > 0 ? 1f : -1f;
            b[i] = sq * 0.22f * MathF.Exp(-lt * (n == 2 ? 6f : 14f));
        }
        return b;
    }

    public void Dispose()
    {
        if (!Ready) return;
        foreach (var arr in _sounds)
        {
            if (arr is null) continue;
            for (int v = 1; v < arr.Length; v++) Raylib.UnloadSoundAlias(arr[v]);
            Raylib.UnloadSound(arr[0]);
        }
        Raylib.CloseAudioDevice();
    }
}
