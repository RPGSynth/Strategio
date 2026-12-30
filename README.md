# Strategio

A local territory game for 1–16 players. Pick a shape, turn it to fit and close off pockets of the board before someone else claims them.

![Strategio setup with four colours of polished pieces on the brass-edged board](Docs/Setup.png)

## Start a match

Run **Strategio.exe** from the Windows build, or open **Assets/Scenes/Strategio.unity** in Unity 2022.3.50f1 and press Play. The original prototype is still in **Assets/Scenes/SampleScene.unity**.

- Set columns and rows independently from 4 to 64. Use the buttons, scroll over a number, or click it and type. Tab moves between fields.
- Choose one player for solo play, or share the screen with up to 16 players. Click the coloured tiles to change names.
- Click the round count to set a match length. Automatic deals whole rounds based on board area. For the original 75-piece deal, use a 25 × 25 board, five players and Automatic.
- The player remembers your setup and sound preference on this device. Leaving a match clears the board.

## Play

Select any shape from the shared tray and click to place it. A white outline shows a legal move. Crosses mark blocked tiles. The next player gets a playable selection automatically when one exists. You can also spend a shape to remove a whole piece, or pass.

Each exposed tile earns a point. Empty cells that reach the board edge through horizontal or vertical moves are open. The remaining empty cells and fully enclosed tiles form regions. The player with the most distinct boundary tiles scores the enclosed empty cells and their own tiles inside. Tied regions and captured rival tiles score zero.

Live scores and the territory map are free to inspect. Passing is a separate action. The match ends when the board fills or the tray runs out. Highest score wins and tied leaders share victory.

![Strategio match with the scores, playing grid and piece tray](Docs/Match.png)

| Action | Controls |
| --- | --- |
| Pick a shape | Click a tray slot or press 1–9 |
| Browse the tray | Page Up / Page Down or scroll over it |
| Rotate and mirror | Q / E and F |
| Place | Left-click |
| Remove a piece | Right-click the piece or choose Remove a piece |
| Pass | P, then confirm |
| Undo a turn | U or Ctrl+Z |
| Inspect territory | T or F8 |
| Identify a player's pieces | Hover over their score, or use N or # for numbers when zoomed in |
| Zoom, pan and fit | Wheel, middle-drag or arrow keys, R |
| Help, pause and fullscreen | F1, Esc, F11 |

## Build on Windows

The Windows player uses .NET 8, WinForms and Direct3D 11. Install a .NET 8-compatible SDK and the Windows SDK with fxc.exe. Run these commands in PowerShell at the repository root.

```powershell
dotnet run -c Release --project Checks
dotnet run -c Release --project Desktop
```

To create the self-contained Windows x64 build, run the following command.

```powershell
.\Desktop\Publish.ps1
```

The player and notices are under **Builds/Strategio**. To verify rendering without starting a game, run the player with `--preview` followed by an output folder. This generates screenshots with a fixed seed and exercises window resizing. The checks project plays through 96 games and tests scoring, undo and UI input.

## Project layout

- **Assets/Strategio** contains the match, scoring, interface and shared HLSL. The new scene uses the built-in render pipeline. The desktop and Unity players use the same C# game and drawing code.
- **Assets/scripts/Palette/RandomPolyomino.cs** is the original connected-shape generator. Both scenes use the same territory evaluator.
- **Desktop** contains the Windows host, shader wrapper, preview and packaging script. The desktop player runs without the Unity editor.
- **Tools/CheckUnity.ps1** compiles the new scripts against the Unity editor assemblies. Pass `-Editor` with the editor directory and optionally `-Assemblies` with the project's Library/ScriptAssemblies directory to check the original scripts too.
- **Tools/typeface.py** regenerates the bundled glyph atlas from the Fontsource DM Sans 6.0.1 and DM Serif Display 6.0.0 archives. The atlas is already included. Font and dependency notices are in the repository root.
