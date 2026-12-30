# Strategio

A local territory game for 1–16 players. Pick a shape, turn it to fit and close off pockets of the board before someone else claims them.

![Strategio setup with four colours of polished pieces on the brass-edged board](Docs/Setup.png)

## Start a match

Run **Strategio.exe** from the Windows build, or open **Assets/Scenes/Strategio.unity** in Unity 2022.3.50f1 and press Play. The original prototype is still in **Assets/Scenes/SampleScene.unity**.

- Set columns and rows independently from 4 to 64. Use the buttons, scroll over a number, or click it and type. Tab moves between fields.
- Choose one player for solo play, or share the screen with up to 16 players. Click the coloured tiles to change names.
- Click the round count to set a match length. Automatic deals whole rounds based on board area. For a 75-piece match, use a 25 × 25 board, five players and Automatic. Each player gets 15 shapes. On small boards you can click the suggested size for a longer game.
- The player remembers your setup and sound preference on this device. Leaving a match clears the board.

## Play

Each player has a separate tray with the **same starting shapes**. The first player is drawn at the start. Turns proceed in roster order, wrapping to the top. Each round a different player opens, drawn from those who have yet to open in this cycle. When everyone has opened once, the draw resets. The **Next** label announces the handover, including back-to-back turns at round boundaries. On a rematch, the starting seat advances by one.

Each action spends the selected shape and one turn. Pick from your tray, rotate or flip, then click to build. The white outline marks a legal fit. Crosses mark a blocked move.

The deal limits the total number of tiles to the board area. If no shape from your remaining tray fits anywhere, even after rotation and reflection, you can build one square with a shape. This keeps every seat in play even at 4 × 4 with 16 players. **Everyone builds in the final round.** The game ends after the last scheduled turn.

![Strategio match with the scores, playing grid and piece tray](Docs/Match.png)

## Tactics

- **Siege** costs a shape at least as large as the rival piece. One of your tiles must share an edge with the target. Each player gets three sieges per match. A victim is protected for the rest of the round and until they have taken another turn.
- **Fortify** spends a shape to shield an entire friendly piece. One siege breaks the shield and leaves the piece in place. Shields cannot stack. Breaking a shield uses a siege and triggers the same protection.
- **Scout** spends a shape to see the territory map and scores. Other players can look away while the scout reviews the map. End scouting to hide it and hand over the board. During normal play the roster shows tile counts.
- **Pass** discards your selected shape. Placement is compulsory in the final round.
- **Request undo** asks another player to approve the last action on the shared device. Only one action can be taken back. Scouting and finished multiplayer results are final. Approval uses the honour system.
- **Solo** has a free score map and unlimited undo, including after the last placement. Siege and fortification are multiplayer actions.

![Selecting a siege target with a five-tile sacrifice](Docs/Siege.png)

## Scoring

Each exposed tile earns a point. Empty cells that reach the board edge through horizontal or vertical moves are open. The remaining empty cells and fully enclosed tiles form regions. Each distinct boundary tile casts one vote for its owner.

The player with the most votes scores the empty cells in that region. **Tied leaders split those points equally.** Each leader also keeps their own enclosed tiles. Enclosed rival tiles score zero and still deny that space to the leaders. Stars on the map mark captured empties, stripes show a split and crosses indicate trapped tiles.

Highest score wins. Fractions count exactly for ranking, with up to two decimals shown on screen. Players tied for first share the win.

| Action | Controls |
| --- | --- |
| Pick a shape | Click a tray slot or press 1–9 |
| Browse the tray | Page Up / Page Down or scroll over it |
| Rotate and mirror | Q / E and F |
| Place | Left-click |
| Siege | Right-click an enemy piece or use X to aim |
| Fortify | G, then click a friendly piece |
| Pass | P, then confirm |
| Request undo | U or Ctrl+Z |
| Scout or close map | T or F8 |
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

The player and notices are under **Builds/Strategio**. To verify rendering without starting a game, run the player with `--preview` followed by an output folder. This generates screenshots with a fixed seed and exercises window resizing. The checks project plays through 96 configurations, 40 attempts at the original forced draw, 101 crowded games, and focused scoring, siege, shield, undo and input checks.

To compare opening positions with the same simple bot, run `dotnet run -c Release --project Checks -- --balance`. Add `--holdout` for a second set of 1,024 seeds per configuration or `--compare` to compare match lengths. Bots sample placements and affordable sieges for their current shape, maximizing the immediate lead. They have access to full board scores and do not plan ahead. Shared wins count fractionally. Treat these numbers as a diagnostic alongside human playtesting.

## Project layout

- **Assets/Strategio** contains the match, scoring, interface and shared HLSL. The new scene uses the built-in render pipeline. The desktop and Unity players use the same C# game and drawing code.
- **Assets/scripts/Palette/RandomPolyomino.cs** is the original connected-shape generator. Both scenes use the same territory evaluator.
- **Desktop** contains the Windows host, shader wrapper, preview and packaging script. The desktop player runs without the Unity editor.
- **Tools/CheckUnity.ps1** compiles the new scripts against the Unity editor assemblies. Pass `-Editor` with the editor directory and optionally `-Assemblies` with the project's Library/ScriptAssemblies directory to check the original scripts too.
- **Tools/typeface.py** regenerates the bundled glyph atlas from the Fontsource DM Sans 6.0.1 and DM Serif Display 6.0.0 archives. The atlas is already included. Font and dependency notices are in the repository root.
