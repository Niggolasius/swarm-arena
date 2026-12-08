# Swarm Arena

Prototyp eines Arena-Survival-Spiels (eigenes Design) in C# mit
[Raylib-cs](https://github.com/ChrisDill/Raylib-cs) 8.1.0 und dem
[Arch](https://github.com/genaray/Arch) ECS 3.2.0, .NET 8.
Ziel: zehntausende Gegner ohne FPS-Einbruch.

## Starten

```bash
dotnet run -c Release
```

Voraussetzung: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).
Grafik: 0x72-Atlas liegt in `assets/0x72/` (CC0), Details in [assets/README.md](assets/README.md).

Windows-Build ohne installiertes .NET:

```bash
dotnet publish -c Release -r win-x64 --self-contained true -o publish/win-x64
```

## Steuerung

| Eingabe | Funktion |
|---|---|
| WASD / Pfeile | Bewegen (Waffen feuern automatisch auf den nächsten Gegner) |
| Tab | Regler-Panel (alle Werte live, Rechtsklick auf Slider = Standardwert) |
| Mausrad | Zoom am Mauszeiger |
| Rechte/mittlere Maus ziehen | Kamera frei bewegen, C = wieder dem Spieler folgen |
| Linksklick | Gegner am Mauszeiger spawnen (Typ/Anzahl/Radius im Panel), Shift halten = Dauer |
| P / . | Pause / Einzelbild weiter |
| K | Alle Gegner töten (mit allen Todeseffekten) |
| F1 | Stress-Test an/aus, Bild auf/ab = Ziel ±5000 |
| F2 / F3 | Gegner-Rendering / Separation an/aus |
| H | HUD an/aus |
| 1 / 2 / 3 | Upgrade wählen (zwischen den Wellen) |
| R | Neustart nach Game Over |

Einstellungen lassen sich im Panel unter „Datei“ als `tuning.json` neben der .exe speichern und werden beim Start geladen.

## Grafik

- **KayKit** (Standard): 3D-Figuren von Kay Lousberg (CC0), vorab in 8 Richtungen zu Sprites gerendert.
  Quellen in `art/kaykit/`, Atlas in `assets/kaykit/`. Neu backen (z. B. nach Änderungen an Kamera/Licht/Figuren):
  ```bash
  dotnet run -c Release --project tools/SpriteBaker -- art/kaykit assets/kaykit
  ```
  Einstellungen (Zellgröße, Kamerawinkel, Figuren, Animationen) stehen oben in `tools/SpriteBaker/Program.cs`.
- **0x72 DungeonTileset II** (CC0): Pixel-Variante, Boden, Messer, Münzen. Umschalten im Panel unter „Grafik“.

## Benchmark

```bash
dotnet run -c Release -- --bench 20000 --frames 600
```

Gibt durchschnittliche Sim-/Draw-Zeit und die Zahl der GC-Läufe aus.
Optional: `--nosep` (ohne Separation), `--fxdemo` (Effekt-Szene), `--screenshot bild.png --shotframe N` (landet im Arbeitsverzeichnis).

## Architektur

- **ECS (Arch)**: Gegner, Projektile und XP-Orbs sind Entities aus reinen Structs
  (`src/Core/Components.cs`). Systeme iterieren Chunks direkt (`GetSpan<T>()`), keine Lambdas.
- **Gegner-Pipeline pro Frame** (`src/Gameplay/Game.cs`):
  1. Gather: Positionen/Radius/HP in SoA-Arrays kopieren.
  2. Spatial Grid (`src/Core/SpatialGrid.cs`): Counting Sort, O(n), keine Allokationen.
  3. Separation: auf zellensortierten Kopien, parallel über Grid-Zeilen, Nachbarscans gedeckelt.
  4. Projektil-Treffer über das Grid, Schaden wird in einem Array gesammelt.
  5. Writeback: Bewegung, Schaden, Tod, Kontaktschaden, in derselben Iterationsreihenfolge.
- **Strukturelle Änderungen** (Destroy/Create) werden gesammelt und am Frame-Ende angewendet.
- **Rendering**: ein Atlas, eine Textur → Raylib bündelt alle Quads in wenige Draw-Calls.
  Frustum Culling, Animationsframe = f(globale Zeit, Offset), kein Update pro Entity.
- **HUD-Texte** werden nur 4× pro Sekunde neu gebaut.

## Gemessen (Cloud-VM, 4 vCPU, Software-Rendering llvmpipe)

| Gegner | Sim | Draw (CPU) | GC gen0 |
|---|---|---|---|
| 20 000 | ~3,0 ms | ~3,0 ms | 0 |
| 50 000 | ~8,1 ms | ~4,0 ms | 1 |

Auf echter Hardware mit GPU sollten die Werte deutlich besser sein; das ist noch nicht gemessen.

## Nächste Schritte

- Shop/Items zwischen den Wellen (aktuell: einfache Level-up-Auswahl als Platzhalter)
- Boden/Projektile im KayKit-Stil (aktuell noch 0x72-Pixel)
- Gegner-Typen mit eigenen Verhalten (Fernkampf, Charger), Spawn-Warnung
- Writeback/Projektile ebenfalls parallelisieren, falls nötig
