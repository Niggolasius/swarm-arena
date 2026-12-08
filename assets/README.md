# Assets

Das Spiel nutzt das **16x16 DungeonTileset II** von 0x72 (CC0, Public Domain):
https://0x72.itch.io/dungeontileset-ii

Atlas und `tile_list_v1.7` liegen bereits in `assets/0x72/`. Die Schritte unten
brauchst du nur für eine neuere Version des Packs.

## Einrichten

1. Pack auf itch.io herunterladen (Preis frei wählbar, 0 € geht).
2. ZIP entpacken und den Ordner hier ablegen, z. B. `assets/0x72/`.
3. Der Loader sucht rekursiv unter `assets/` nach
   - `0x72_DungeonTilesetII_v*.png` (der Atlas)
   - `tile_list_v*` (Textliste `name x y w h`)
4. Neu bauen (`dotnet run`). Unten links im Spiel steht, ob der Atlas geladen wurde.

Ohne die Dateien startet das Spiel mit farbigen Platzhaltern.

## Anderes Pack verwenden

Rendering kennt nur Animationsnamen (`Content.Register` in `src/Gameplay/Content.cs`)
und schlägt die Frames `{name}_f0`, `{name}_f1`, … in der Textliste nach.
Ein anderes Pack braucht also nur einen Atlas plus eine Liste im gleichen Format
und angepasste Namen in `Content.cs`.
