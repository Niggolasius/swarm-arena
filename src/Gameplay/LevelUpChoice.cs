using Raylib_cs;

namespace SwarmArena.Gameplay;

/// <summary>Zwischen den Wellen: pro Level-up 3 zufällige Upgrades, Auswahl mit 1/2/3.
/// Platzhalter für den späteren Shop.</summary>
public sealed class LevelUpChoice
{
    private sealed record Upgrade(string Text, Func<Game, bool> Available, Action<Game> Apply);

    private static readonly Upgrade[] All =
    {
        new("+25% Schaden",           _ => true, g => g.Player.DamageMult += 0.25f),
        new("+20% Angriffstempo",     _ => true, g => g.Player.AttackSpeedMult += 0.20f),
        new("+1 Projektil",           _ => true, g => g.Player.ExtraProjectiles++),
        new("+1 Durchschlag",         _ => true, g => g.Player.ExtraPierce++),
        new("+12% Lauftempo",         _ => true, g => g.Player.Speed *= 1.12f),
        new("+25 Max-HP und heilen",  _ => true, g => { g.Player.MaxHp += 25; g.Player.Hp = g.Player.MaxHp; }),
        new("+40% Sammelradius",      _ => true, g => g.Player.PickupRadius *= 1.4f),
        new("Neue Waffe: Bogen",      g => g.Weapons.Count < 6, g => g.Weapons.Add(Weapon.Bow())),
        new("Neue Waffe: Wurfmesser", g => g.Weapons.Count < 6, g => g.Weapons.Add(Weapon.Knife())),
    };

    private readonly Game _game;
    private readonly Random _rng;
    private readonly Upgrade[] _offer = new Upgrade[3];
    private readonly List<Upgrade> _pool = new();
    private bool _hasOffer;
    public bool HasOffer => _hasOffer;

    public LevelUpChoice(Game game, Random rng) { _game = game; _rng = rng; }

    private void Roll()
    {
        _hasOffer = true;
        _pool.Clear();
        foreach (var u in All) if (u.Available(_game)) _pool.Add(u);
        for (int i = 0; i < 3; i++)
        {
            int k = _rng.Next(i, _pool.Count);
            (_pool[i], _pool[k]) = (_pool[k], _pool[i]);
            _offer[i] = _pool[i];
        }
    }

    public void Update()
    {
        if (!_hasOffer) Roll();
        int pick = Raylib.IsKeyPressed(KeyboardKey.One) ? 0 : Raylib.IsKeyPressed(KeyboardKey.Two) ? 1 : Raylib.IsKeyPressed(KeyboardKey.Three) ? 2 : -1;
        if (pick < 0) return;
        _offer[pick].Apply(_game);
        _game.Player.PendingLevelUps--;
        _hasOffer = false;
    }

    public void Draw(int w, int h)
    {
        int bw = 420, bh = 210, x = (w - bw) / 2, y = (h - bh) / 2;
        Raylib.DrawRectangle(x, y, bw, bh, new Color(20, 18, 28, 235));
        Raylib.DrawRectangleLines(x, y, bw, bh, new Color(200, 170, 90, 255));
        Raylib.DrawText($"Level-up! ({_game.Player.PendingLevelUps} offen)", x + 20, y + 16, 24, Color.Gold);
        for (int i = 0; i < 3; i++)
            Raylib.DrawText($"[{i + 1}]  {_offer[i].Text}", x + 30, y + 64 + i * 44, 22, Color.RayWhite);
    }
}
