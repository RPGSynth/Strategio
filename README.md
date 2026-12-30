# Strategio

A local territory game for 2–16 players. Pick a shape, turn it to fit and close off pockets of the board. With **The Plague** enabled, everyone must beat the Plague’s territory score together before anyone can win.

![Strategio setup with the optional Plague and polished pieces on the brass-edged board](Docs/Setup.png)

## Start a match

Run **Strategio.exe** from the Windows build, or open **Assets/Scenes/Strategio.unity** in Unity 2022.3.50f1 and press Play. The original prototype is still in **Assets/Scenes/SampleScene.unity**.

- Choose 2–16 players and click the coloured tiles to change names. The Plague is a separate neutral opponent. Switch it on or off under the title. It starts on and the game remembers your choice.
- Set rows and columns independently up to 64. Use the buttons, scroll over a number, or click it and type. Tab moves between fields.
- With the Plague, both sides must be at least 8 squares long and the board needs at least **32 squares per player**. The other dimension adjusts automatically. Click **Fit** for the smallest square board. Two players need 8 × 8, four need 12 × 12 and sixteen need 23 × 23. Rectangles such as 8 × 64 also work for sixteen players. With the Plague off, the minimum is 4 × 4.
- Click the round count to set a match length. Automatic deals whole rounds based on board area. For a 75-piece match, use a 25 × 25 board, five players and Automatic. Each player gets 15 shapes.
- The player remembers your setup and sound preference on this device. Leaving a match clears the board.

## Play

Each player has a separate tray with the **same starting shapes**. The first player is drawn at the start. Turns proceed in roster order, wrapping to the top. Each round a different player opens, drawn from those who have yet to open in this cycle. When everyone has opened once, the draw resets. The **Next** label announces the handover, including back-to-back turns at round boundaries. On a rematch, the starting seat advances by one.

Each action spends the selected shape. A siege or fortification also costs your next turn. Pick from your tray, rotate or flip, then click to build. The white outline marks a legal fit. Crosses mark a blocked move.

The deal limits the total number of tiles to the board area. If no shape from your remaining tray fits anywhere, even after rotation and reflection, you can build one square with a shape. This keeps every seat in play even at 4 × 4 with 16 players in classic mode. In the final round you can still build, siege or fortify. There is no later turn to skip. The game ends after the last scheduled turn and its Plague response.

![Strategio match with the scores, playing grid and piece tray](Docs/Match.png)

## The Plague

One black shape of **one to three tiles** can appear each scheduled turn, including skips, passes and the final turn. The first lands at random. Each later piece shares an edge with a black square, with a **5% chance** of landing away from all black pieces. The Plague samples whole shapes of up to three tiles from the pooled starting trays with replacement. Players keep their own shapes.

Block all open edges to contain the Plague. A blocked draw tries smaller whole shapes. If the Plague cannot spread, it waits for an opening or a successful jump. A siege can open a gap. Each black shape is a separate target, even when it touches other black shapes. Remove one with a siege or protect it with a shield. Clearing the last piece lets the Plague seed again. Click the black counter for the rules. A silver outline marks the newest piece.

**Each black square scores one point for the Plague alone**, even inside a captured or shared region. Black tiles also form walls and vote for territory. Add the Plague’s share of captured empty squares to its tile count. Compare that score with all players’ exact points combined after the final response.

- If the Plague equals or exceeds that total, the Plague wins. Nobody earns a player victory.
- If the players beat the Plague, the highest individual score wins. Tied leaders share first place.
- With the Plague switched off, only individual territory scores matter.

### Board size and balance

At the minimum size, four rounds give each player 12 tiles. Allowing another 12 for opposing draws leaves eight squares per player for paths and pockets. Automatic length gives players roughly 36% board coverage before tactics. The Plague’s coverage depends on the eligible shapes, available space and attacks. Custom rounds range from four to the board area divided by six times the player count, rounded down. The game reserves space for every unspent player tile and at least one black square per remaining turn.

The Plague still places at most one shape per turn. It sometimes samples extra shapes from the starting decks and keeps the smallest. The odds account for match length, crowding and player count. They never depend on the score.

**When both sides exceed 10 squares**, the Plague favours smaller shapes as the shorter side grows, up to 20 squares across. If a siege removes at least two rival player tiles, that response and the following response favour smaller shapes even more. Breaking a shield or removing a single tile does not trigger this effect. Consecutive effects never stack.

The [earlier balance study](Docs/Plague-balance.md) explains the wide-board adjustment in version 3.1. The new growth cap, black territory and placement costs change those odds.

## Tactics

A siege or fortification places your selected shape on empty squares beside the target. Your piece stays in play. **Your next scheduled turn is skipped**, even if you open the next round immediately. The skip costs no second shape. Each skipped turn still gives the Plague one growth attempt, so the display can show several new black pieces after a single action.

- **Siege** removes a rival or black shape no larger than your new placement. Your new piece must share an edge with the target. There is no attack quota. A hit player is protected for the rest of the round and until their next scheduled turn. The Plague has no such protection.
- **Fortify** shields one of your pieces or a black piece. Place a shape of any size sharing an edge with the target. The next siege breaks the shield and leaves the target in place. Shields cannot stack.
- **Scout** spends a shape to see the territory map and scores. Other players can look away while the scout reviews the map. End scouting to hide it and hand over the board. During normal play the roster shows tile counts.
- **Pass** discards your selected shape. Pass and Scout are unavailable in the final round.
- **Request undo** asks another player to approve the last action on the shared device. Only one action can be taken back. This also rewinds any automatic skips and their Plague responses. Repeating the same action produces the same response. Scouting and finished results are final. Approval uses the honour system.

![Placing a five-tile shape beside a black piece to break its shield](Docs/Siege.png)

## Scoring

Each exposed tile earns a point. Empty cells that reach the board edge through horizontal or vertical moves are open. The remaining empty cells and fully enclosed tiles form regions. Each distinct boundary tile casts one vote for its owner.

The player or Plague with the most votes scores the empty cells in that region. **Tied leaders split those points equally.** Each leader also keeps their own enclosed tiles. Enclosed rival tiles score zero and still deny that space to the leaders. Stars on the map mark captured empties, stripes show a split and crosses indicate trapped tiles.

Fractions count exactly for ranking, with up to two decimals shown on screen. When the Plague is active, the collective score must first exceed its full score.

| Action | Controls |
| --- | --- |
| Pick a shape | Click a tray slot or press 1–9 |
| Browse the tray | Page Up / Page Down or scroll over it |
| Rotate and mirror | Q / E and F |
| Place | Left-click |
| Siege | Right-click a rival or black piece, then place beside it. X also selects Siege |
| Fortify | G, choose your own or a black piece, then place beside it |
| Pass | P, then confirm |
| Request undo | U or Ctrl+Z |
| Scout or close map | T or F8 |
| Identify a player's pieces | Hover over their score, or use N or # for numbers when zoomed in |
| Zoom, pan and fit | Wheel, middle-drag or arrow keys, R |
| Help, pause and fullscreen | F1, Esc, F11 |

## Train an AI

[Run the 1v1 self-play trainer](Training/README.md) to learn on randomized boards with and without the Plague. Both agents see scores and territory for free. The local dashboard shows a sampled match, learning curves and progress against a random builder. Training runs separately from the playable app.

[Watch AI vs AI or challenge the best saved policy on your phone](Training/README.md#watch-or-play-the-best-policy-on-a-phone). The dashboard supports 1v1 boards from 8 × 8 to 20 × 20, optional Plague play, touch previews and midgame policy refresh.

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

The player and notices are under **Builds/Strategio**. To verify rendering without starting a game, run the player with `--preview` followed by an output folder. This generates screenshots with a fixed seed and exercises window resizing. The checks project plays through 180 configurations across both modes, 200 minimum-board Plague games, 40 attempts at the original forced draw, 101 crowded games, and focused scoring, siege, shield, undo and input checks.

To simulate the Plague, run `dotnet run -c Release --project Checks -- --plague --holdout`. Add `--longest` for maximum custom lengths. One bot always builds. The other passes on 10% of eligible turns. Both pick a random starting square and scan for a legal placement. These tests isolate the cost of lost placements. To include real tactical play, use the [AI self-play measurement](Training/README.md#checkpoints-and-benchmarks).

To compare opening positions in classic mode with the same simple bot, run `dotnet run -c Release --project Checks -- --balance`. Add `--holdout` for a second set of 1,024 seeds per configuration or `--compare` to compare match lengths. Bots sample placements and affordable sieges for their current shape, maximizing the immediate lead. They have access to full board scores and do not plan ahead. Shared wins count fractionally. Treat these numbers as a diagnostic alongside human playtesting.

## Project layout

- **Assets/Strategio** contains the match, scoring, interface and shared HLSL. The new scene uses the built-in render pipeline. The desktop and Unity players use the same C# game and drawing code.
- **Assets/scripts/Palette/RandomPolyomino.cs** is the original connected-shape generator. Both scenes use the same territory evaluator.
- **Desktop** contains the Windows host, shader wrapper, preview and packaging script. The desktop player runs without the Unity editor.
- **Tools/CheckUnity.ps1** compiles the new scripts against the Unity editor assemblies. Pass `-Editor` with the editor directory and optionally `-Assemblies` with the project's Library/ScriptAssemblies directory to check the original scripts too.
- **Tools/typeface.py** regenerates the bundled glyph atlas from the Fontsource DM Sans 6.0.1 and DM Serif Display 6.0.0 archives. The atlas is already included. Font and dependency notices are in the repository root.
