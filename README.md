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

Pick a shape from your tray, rotate or flip it, then click a square to **preview**. The white outline marks a legal fit. Crosses mark a blocked move. Click another square to reposition the preview. For a siege or fortification, choose the target first and preview your shape beside it.

Review the placement, target and skip cost, then click **Confirm** or press **Enter**. Choose **Cancel** or press **Esc** to return to the tray with the same shape, orientation and target. Previewing never spends a turn or reveals a new Plague draw. **Confirmed moves are final.**

Each action spends the selected shape. A siege or fortification also costs your next turn. Piercing a shield costs two future turns.

The deal limits the total number of tiles to the board area. If no shape from your remaining tray fits anywhere, even after rotation and reflection, you can build one square with a shape. This keeps every seat in play even at 4 × 4 with 16 players in classic mode. **Each player must build on their final scheduled turn unless they already owe a skip.** This also applies to a one-round match. The game ends as soon as the last scheduled turn is resolved.

![Strategio match with the playing grid, tile counts and piece tray](Docs/Match.png)

![A build preview showing the chosen squares, shape and confirmation controls](Docs/Preview.png)

## The Plague

**The Plague moves first** on every scheduled turn, including the first turn and any turns that players skip. It tries to place one black shape of **one to three tiles**. Each draw first picks among the eligible sizes with equal odds, then picks a whole shape of that size from the pooled starting trays with replacement. Extra copies of one size no longer make it more likely. Players keep their own shapes. No further draw occurs after the final turn.

The first piece can land anywhere. While any black piece survives, every new shape must share an edge with a black square. A blocked draw tries smaller shapes. Seal all open edges and the Plague must wait for a gap. Destroy its **last** piece and it can land anywhere again at the start of the next turn. Each black shape is a separate target. Click the black counter for the rules. A silver outline marks new growth.

**Each black square scores one point for the Plague alone**, even inside a captured or shared region. Black tiles also form walls and vote for territory. Add the Plague’s share of captured empty squares to its tile count. Compare that score with all players’ exact points combined at the end of the last turn.

- If the Plague equals or exceeds that total, the Plague wins. Nobody earns a player victory.
- If the players beat the Plague, the highest individual score wins. Tied leaders share first place.
- With the Plague switched off, only individual territory scores matter.

### Board size and balance

In a four-round Plague game each player gets shapes of sizes **1, 3, 3 and 5** in random order. That keeps the 12-tile total and allows three-tile outbreaks. Classic deals are unchanged. At 32 squares per player, allowing another 12 for opposing draws leaves eight squares per player for paths and pockets. Automatic length gives players roughly 36% board coverage before tactics. The Plague’s coverage depends on the eligible shapes, available space and attacks. Custom rounds range from four to the board area divided by six times the player count, rounded down. The game reserves space for every unspent player tile and at least one black square per remaining turn.

The Plague still places at most one shape per turn. It sometimes samples extra shapes from the starting decks and keeps the smallest. The odds account for match length, crowding and player count. They never depend on the score.

**When both sides exceed 10 squares**, the Plague favours smaller shapes as the shorter side grows, up to 20 squares across. If a siege removes at least two rival player tiles, the next two draws favour smaller shapes even more. Breaking a shield or removing a single tile does not trigger this effect. Consecutive effects never stack.

See the [matched 4.3 comparisons](Docs/Deal-comparison.md) for the effect of changing one round or one row. The [historical balance study](Docs/Plague-balance.md) covers earlier versions of the phone AI and the wide-board adjustment.

## Tactics

For both siege and fortification, the selected shape must fit on empty squares and share an edge with the target. Each skipped turn still starts with a Plague draw and costs no additional shape.

- **Siege** removes an unshielded rival or black shape of equal or smaller size. Your attacking shape stays on the board. Skip your next turn. Rivals can attack your other pieces immediately, even before you get another turn or while you owe skips. A shield protects only the piece you reinforced.
- **Fortify** sacrifices the selected shape beside one of your pieces or a black piece. The sacrificed shape disappears. Skip your next turn. Only the chosen piece gains a shield. It lasts until removed, and shields cannot stack.
- **Attack a shield** with an equal or larger shape. Select **Break shield** or **Pierce shield** before confirming. You keep your attacking piece in either case. **Break** removes just the shield and costs one future turn. The target survives and is immediately vulnerable to another attack. **Pierce shield** removes both shield and target and costs two future turns. You must have both turns left to choose it.
- A siege, shield break or fortification in the penultimate round costs your final turn. A piercing attack needs two later rounds. In the final round you can only build, even against the Plague. Existing skips resolve automatically.
- **Scout** spends a shape to see the territory map and scores. Other players can look away while the scout reviews the map. End scouting to hide it and hand over the board. During normal play the roster shows tile counts.
- **Pass** discards your selected shape. Pass and Scout are unavailable in the final round.

![Choosing whether to break a shield or destroy the protected piece](Docs/Siege.png)

## Scoring

**Intact walls separate territories.** Follow empty squares up, down, left and right. If you can reach the board edge, the space is open. Otherwise, those connected squares form a pocket. Diagonal gaps never join pockets. A shield protects a piece from an ordinary attack. Walls separate pockets with or without a shield.

**Only the outer wall votes.** Each distinct tile on that wall casts one vote for its owner. A tile touching several sides of the same pocket votes once. A divider can vote in both pockets. The player or Plague with the most votes claims the empty squares. **Tied leaders split them equally.** A breach that connects two pockets triggers a single vote over their new boundary.

A detached piece blocks the squares it occupies but cannot take the rest of the pocket. Touching a wall diagonally does not join it. A detached ring can win the space inside the ring without voting on the surrounding pocket.

Each tile can score at most one point. Exposed tiles score automatically. An enclosed tile bordering an empty pocket scores if its owner leads or ties in at least one pocket it borders. Fully buried tiles are judged separately for each piece. Only buried squares joined by an edge on the same piece form a group. Each distinct tile immediately around the group votes once, even if it is also buried. The group scores if its owner leads or ties. Black tiles always score for the Plague. Stars mark claimed spaces, stripes show splits and crosses mark trapped tiles worth zero.

Fractions count exactly for ranking, with up to two decimals shown on screen. When the Plague is active, the collective score must first exceed its full score.

| Action | Controls |
| --- | --- |
| Pick a shape | Click a tray slot or press 1–9 |
| Browse the tray | Page Up / Page Down or scroll over it |
| Rotate and mirror | Q / E and F |
| Preview or reposition | Left-click a square |
| Confirm preview | Enter or Confirm |
| Cancel preview | Esc or Cancel |
| Siege | Right-click a rival or black piece, then place beside it. X also selects Siege |
| Fortify | G, choose your own or a black piece, then place beside it |
| Pass | P, then confirm |
| Choose a shield attack | 1 to break or 2 to pierce, then confirm |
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

The player and notices are under **Builds/Strategio**. To verify rendering without starting a game, run the player with `--preview` followed by an output folder. This generates screenshots with a fixed seed and exercises window resizing. The checks project plays through 180 configurations across both modes, 200 minimum-board Plague games, 40 attempts at the original forced draw, 101 crowded games, and focused scoring, siege, shield, preview and input checks.

To simulate the Plague, run `dotnet run -c Release --project Checks -- --plague --holdout`. Add `--longest` for maximum custom lengths. One bot always builds. The other passes on 10% of eligible turns. Both pick a random starting square and scan for a legal placement. These tests isolate the cost of lost placements. To include real tactical play, use the [AI self-play measurement](Training/README.md#checkpoints-and-benchmarks).

To compare opening positions in classic mode with the same simple bot, run `dotnet run -c Release --project Checks -- --balance`. Add `--holdout` for a second set of 1,024 seeds per configuration or `--compare` to compare match lengths. Bots sample placements and affordable sieges for their current shape, maximizing the immediate lead. They have access to full board scores and do not plan ahead. Shared wins count fractionally. Treat these numbers as a diagnostic alongside human playtesting.

## Project layout

- **Assets/Strategio** contains the match, scoring, interface and shared HLSL. The new scene uses the built-in render pipeline. The desktop and Unity players use the same C# game and drawing code.
- **Assets/scripts/Palette/RandomPolyomino.cs** is the original connected-shape generator. Both scenes use the same territory evaluator.
- **Desktop** contains the Windows host, shader wrapper, preview and packaging script. The desktop player runs without the Unity editor.
- **Tools/CheckUnity.ps1** compiles the new scripts against the Unity editor assemblies. Pass `-Editor` with the editor directory and optionally `-Assemblies` with the project's Library/ScriptAssemblies directory to check the original scripts too.
- **Tools/typeface.py** regenerates the bundled glyph atlas from the Fontsource DM Sans 6.0.1 and DM Serif Display 6.0.0 archives. The atlas is already included. Font and dependency notices are in the repository root.
