# Strategio

A local territory game for 2–16 players. Pick a shape, turn it to fit and close off pockets of the board. With **The Plague** enabled, everyone must beat the black tiles together before anyone can win.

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

Each action spends the selected shape and one turn. Pick from your tray, rotate or flip, then click to build. The white outline marks a legal fit. Crosses mark a blocked move.

The deal limits the total number of tiles to the board area. If no shape from your remaining tray fits anywhere, even after rotation and reflection, you can build one square with a shape. This keeps every seat in play even at 4 × 4 with 16 players in classic mode. **Everyone builds in the final round.** The game ends after the last scheduled turn.

![Strategio match with the scores, playing grid and piece tray](Docs/Match.png)

## The Plague

A black piece gets one chance to appear **after every player action**, including passes, tactics and the final placement. The first lands at random. Each later piece shares an edge with a black square, with a **5% chance** of landing away from all black pieces. Each draw uses copies of the pooled starting trays with replacement. Players keep their own shapes.

Block all open edges to contain the Plague. A blocked draw tries smaller whole shapes. If the Plague cannot spread, it waits for an opening or a successful jump. A siege can open a gap. Black tiles are permanent. They cannot be removed, fortified, covered or used as part of a scoring wall. Click the black counter for the rules. A silver outline marks the newest piece.

**Each black square scores one point for the Plague alone**, even inside a captured or shared region. After the last growth attempt, compare all players' exact territory points combined with the black tile count.

- If the Plague equals or exceeds that total, the Plague wins. Nobody earns a player victory.
- If the players beat the Plague, the highest individual score wins. Tied leaders share first place.
- With the Plague switched off, only individual territory scores matter.

### Board size and balance

At the minimum size, four rounds give each player 12 tiles. Allowing another 12 for opposing draws leaves eight squares per player for paths and pockets. Automatic length aims for 72% combined coverage before the draw adjustment. Custom rounds range from four to the board area divided by six times the player count, rounded down. The game reserves space for every unspent player tile and at least one black square per remaining turn.

The Plague still places at most one shape per turn. It sometimes samples extra shapes from the starting decks and keeps the smallest. The odds account for match length, crowding and player count. They never depend on the score.

**When both sides exceed 10 squares**, the Plague favours smaller shapes as the shorter side grows, up to 20 squares across. If a siege removes at least two tiles, that response and the following response favour smaller shapes even more. Breaking a shield or removing a single tile does not trigger this effect. Consecutive effects never stack.

See the [Plague balance tests](Docs/Plague-balance.md) for the comparison across board sizes.

## Tactics

- **Siege** costs a shape at least as large as the rival piece. One of your tiles must share an edge with the target. Each player gets three sieges per match. A victim is protected for the rest of the round and until they have taken another turn.
- **Fortify** spends a shape to shield an entire friendly piece. One siege breaks the shield and leaves the piece in place. Shields cannot stack. Breaking a shield uses a siege and triggers the same protection.
- **Scout** spends a shape to see the territory map and scores. Other players can look away while the scout reviews the map. End scouting to hide it and hand over the board. During normal play the roster shows tile counts.
- **Pass** discards your selected shape. Placement is compulsory in the final round.
- **Request undo** asks another player to approve the last action on the shared device. Only one action can be taken back. This also rewinds its Plague response. Repeating the same action produces the same response. Scouting and finished results are final. Approval uses the honour system.

![Selecting a siege target with a five-tile sacrifice](Docs/Siege.png)

## Scoring

Each exposed tile earns a point. Empty cells that reach the board edge through horizontal or vertical moves are open. The remaining empty cells and fully enclosed tiles form regions. Each distinct boundary tile casts one vote for its owner.

The player with the most votes scores the empty cells in that region. **Tied leaders split those points equally.** Each leader also keeps their own enclosed tiles. Enclosed rival tiles score zero and still deny that space to the leaders. Stars on the map mark captured empties, stripes show a split and crosses indicate trapped tiles.

Fractions count exactly for ranking, with up to two decimals shown on screen. When the Plague is active, the collective score must first clear its black tile count.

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

To simulate the Plague, run `dotnet run -c Release --project Checks -- --plague --holdout`. Add `--longest` for maximum custom lengths. One bot always builds. The other passes on 10% of eligible turns to approximate the cost of spending shapes on tactics. Both pick a random starting square and scan for a legal placement. Across both lengths, the holdout runs play 10,880 games. Selected automatic-length results follow.

| Board | Players | Games per strategy | Plague wins against builders | Plague wins with occasional passes |
| --- | ---: | ---: | ---: | ---: |
| 8 × 8 | 2 | 320 | 35.6% | 48.4% |
| 16 × 16 | 4 | 320 | 27.5% | 51.9% |
| 25 × 25 | 5 | 320 | 14.7% | 50.9% |
| 23 × 23 | 16 | 320 | 18.1% | 36.2% |
| 8 × 64 | 16 | 320 | 22.2% | 42.5% |
| 64 × 64 | 2 | 80 | 0% | 25% |
| 64 × 64 | 16 | 80 | 6.2% | 55% |

These runs measure sensitivity to board size and lost building turns. Coordinated building was particularly strong on large boards. The bots do not plan containment or attacks. Human win rates may differ.

To compare opening positions in classic mode with the same simple bot, run `dotnet run -c Release --project Checks -- --balance`. Add `--holdout` for a second set of 1,024 seeds per configuration or `--compare` to compare match lengths. Bots sample placements and affordable sieges for their current shape, maximizing the immediate lead. They have access to full board scores and do not plan ahead. Shared wins count fractionally. Treat these numbers as a diagnostic alongside human playtesting.

## Project layout

- **Assets/Strategio** contains the match, scoring, interface and shared HLSL. The new scene uses the built-in render pipeline. The desktop and Unity players use the same C# game and drawing code.
- **Assets/scripts/Palette/RandomPolyomino.cs** is the original connected-shape generator. Both scenes use the same territory evaluator.
- **Desktop** contains the Windows host, shader wrapper, preview and packaging script. The desktop player runs without the Unity editor.
- **Tools/CheckUnity.ps1** compiles the new scripts against the Unity editor assemblies. Pass `-Editor` with the editor directory and optionally `-Assemblies` with the project's Library/ScriptAssemblies directory to check the original scripts too.
- **Tools/typeface.py** regenerates the bundled glyph atlas from the Fontsource DM Sans 6.0.1 and DM Serif Display 6.0.0 archives. The atlas is already included. Font and dependency notices are in the repository root.
