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

| Taste | Funktion |
|---|---|
| WASD / Pfeile | Bewegen (Waffen feuern automatisch auf den nächsten Gegner) |
| 1 / 2 / 3 | Upgrade wählen (zwischen den Wellen) |
| F1 | Stress-Test an/aus (Spieler unverwundbar, Gegnerzahl wird gehalten) |
| Bild auf / ab | Stress-Ziel ±5000 (Standard 20 000, max. 60 000) |
| F2 | Gegner-Rendering an/aus (Simulation vs. Rendering messen) |
| F3 | Separation an/aus |
| F4 | FPS-Limit 60 an/aus |
| R | Neustart nach Game Over |

## Benchmark

```bash
dotnet run -c Release -- --bench 20000 --frames 600
```

Gibt durchschnittliche Sim-/Draw-Zeit und die Zahl der GC-Läufe aus.
Optional: `--nosep` (ohne Separation), `--screenshot bild.png` (landet im Arbeitsverzeichnis).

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
- Gegner-Typen mit eigenen Verhalten (Fernkampf, Charger), Spawn-Warnung
- Writeback/Projektile ebenfalls parallelisieren, falls nötig
