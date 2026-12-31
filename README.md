# Strategio

A local territory game for 2–16 players. Pick a shape, turn it to fit and close off pockets of the board. With **The Plague** enabled, the leading player must also beat its score. The Plague wins ties.

![Strategio setup with the optional Plague and polished pieces on the brass-edged board](Docs/Setup.png)

## Start a match

Run **Strategio.exe** from the Windows build, or open **Assets/Scenes/Strategio.unity** in Unity 2022.3.50f1 and press Play. The original prototype is still in **Assets/Scenes/SampleScene.unity**.

- Choose 2–16 players and click the coloured tiles to change names. The Plague is a separate neutral opponent. Switch it on or off under the title. It starts on and the game remembers your choice.
- Set rows and columns independently up to 64. Use the buttons, scroll over a number, or click it and type. Tab moves between fields.
- With the Plague, both sides must be at least 8 squares long and the board needs at least **32 squares per player**. The other dimension adjusts automatically. Click **Fit** for the smallest square board. Two players need 8 × 8, four need 12 × 12 and sixteen need 23 × 23. Rectangles such as 8 × 64 also work for sixteen players. With the Plague off, the minimum is 4 × 4.
- Click the round count to set a match length. **Automatic** aims for 100% theoretical coverage and shows how many tiles the players and the Plague can add. For the original 75-piece match on 25 × 25, choose five players and set 15 rounds.
- The player remembers your setup and sound preference on this device. Leaving a match clears the board.

## Play

Each player has a separate tray with the **same starting shapes**. The first player is drawn at the start. Turns proceed in roster order, wrapping to the top. Each round a different player opens, drawn from those who have yet to open in this cycle. When everyone has opened once, the draw resets. The **Next** label announces the handover, including back-to-back turns at round boundaries. On a rematch, the starting seat advances by one.

Pick a shape from your tray, rotate or flip it, then click a square to **preview**. The white outline marks a legal fit. Crosses mark a blocked move. Click another square to reposition the preview. For a siege or fortification, choose the target first and preview your shape beside it.

Review the placement, target and skip cost, then click **Confirm** or press **Enter**. Choose **Cancel** or press **Esc** to return to the tray with the same shape, orientation and target. Previewing never spends a turn or reveals a new Plague draw. **Confirmed moves are final.**

Each action uses your current turn and the selected shape. **Fortifying costs no future turns**, whether you shield your own piece or a black piece. Only attacks on a rival cost future turns. Skip one for a siege or shield break, or two to pierce a shield.

The deal limits the total number of tiles to the board area. If no shape from your remaining tray fits anywhere, even after rotation and reflection, you can build one square with a shape. This keeps every seat in play even at 4 × 4 with 16 players in classic mode. **Each player must build on their final scheduled turn unless they already owe a skip.** This also applies to a one-round match. The game ends as soon as the last scheduled turn is resolved.

![Strategio match with the playing grid, tile counts and piece tray](Docs/Match.png)

![A build preview showing the chosen squares, shape and confirmation controls](Docs/Preview.png)

## The Plague

**The Plague moves first.** It adds **one black square before every scheduled player turn**, including the first turn and any skips, at every table size. The only exception is a shield absorbing a conversion attempt. There is no growth after the last turn.

1. **Seed.** The first black square lands on a random empty cell. Wiping out the last black piece triggers a new seed at the start of the next turn.
2. **Spread.** If any black square has an open edge, choose uniformly among the distinct empty squares next to black. Only horizontal and vertical neighbours count.
3. **Convert.** When every black edge is blocked, one bordering player square turns black. Choose the closest to the newest surviving black square by adding the horizontal and vertical distances. Equal distances are settled at random. A conversion can split a shape. Each connected remnant becomes its own piece.
4. **Break a shield.** A shield on the chosen piece absorbs the entire attempt. The shield breaks and the tile stays put. If the Plague is still surrounded on its next attempt, it targets the same square. Opening an edge lets it spread normally again.

Each black tile is a separate target. A silver outline marks new growth on desktop. Gold marks a conversion or a broken shield.

**Each black square scores one point for the Plague alone**, even inside a captured or shared region. Black tiles also form walls and vote for territory. Add the Plague’s share of captured empty squares to its tile count. At the end of the last turn, compare that score with the **highest individual player score**, including exact fractions.

- The Plague wins if it matches or beats the leader. With Azure on 26, Crimson on 90 and the Plague on 107, the Plague wins by 17.
- If the leader beats the Plague, the highest individual score wins. Tied leaders above the Plague share first place.
- With the Plague switched off, only individual territory scores matter.

### Board coverage and match length

Automatic deals reserve three player tiles per turn and one more for the Plague when enabled. Divide the board area by the player count, then by four with the Plague or three in Classic. Round down to whole rounds, with a minimum of one in Classic. Enlarge shapes equally across the trays to distribute spare squares. Only squares that cannot be divided equally among players remain unallocated. On the smallest Classic boards the game shrinks shapes so every player gets a turn.

| Automatic 20 × 20 game | Rounds | Tiles per player | Plague attempts | Maximum occupied |
|---|---:|---:|---:|---:|
| 2 players with Plague | 50 | 150 | 100 | 400 |
| 2 players in Classic | 66 | 200 | 0 | 400 |
| 3 players with Plague | 33 | 100 | 99 | 399 |
| 4 players with Plague | 25 | 75 | 100 | 400 |

These are upper bounds. Attacks, skips, shields, conversions, spent shapes and tight spaces can all leave gaps. Claimed empty territory counts toward the score without filling the board. The game still finishes after the last scheduled turn.

Custom Plague matches range from four rounds to the automatic length. Classic also permits longer custom matches by shrinking the shapes. The Plague competes with the leading player, so the fixed one-square pace makes large tables especially challenging. See the [4.6 playtests](Docs/Plague-4.6.md).

## Tactics

For both siege and fortification, the selected shape must fit on empty squares and share an edge with the target. Skipped turns cost no additional shape and still count toward Plague growth.

| Action | Effect | Future turns skipped for a player piece | Future turns skipped for a black piece |
| --- | --- | ---: | ---: |
| Siege | Remove the unshielded target | 1 | 0 |
| Break shield | Remove only the shield | 1 | 0 |
| Pierce shield | Remove the shield and the target | 2 | 0 |
| Fortify | Sacrifice your shape to shield the target | 0 | 0 |

- **Round one** gives everyone a turn before rivals can attack their pieces or shields. You can still attack the Plague and fortify a valid target. A one-round game is build-only.
- **Attack** a rival or black piece with an equal or larger shape. Your attacking shape stays on the board. If the target has a shield, choose **Break** or **Pierce** before confirming. A piece that loses its shield is immediately open to attack.
- **Fortify** one of your pieces or a black piece with any fitting shape. Your selected shape disappears. Only the target gains a shield. Shields last until broken and cannot stack. Other pieces can still be attacked while you owe skips.
- **Penultimate round** leaves too little time to pierce a rival's shield. You can fortify and still build on your last turn. **Final round** allows only building, even against the Plague. Existing skips resolve automatically.
- **Scout** spends a shape to see the territory map and scores. Other players can look away while the scout reviews the map. End scouting to hide it and hand over the board. During normal play the roster shows tile counts.
- **Pass** discards your selected shape. Pass and Scout are unavailable in the final round.

![Choosing whether to break a shield or destroy the protected piece](Docs/Siege.png)

## Scoring

**Intact walls separate territories.** Follow empty squares up, down, left and right. If you can reach the board edge, the space is open. Otherwise, those connected squares form a pocket. Diagonal gaps never join pockets. A shield protects a piece from an ordinary attack. Walls separate pockets with or without a shield.

**Only the outer wall votes.** Each distinct tile on that wall casts one vote for its owner. A tile touching several sides of the same pocket votes once. A divider can vote in both pockets. The player or Plague with the most votes claims the empty squares. **Tied leaders split them equally.** A breach that connects two pockets triggers a single vote over their new boundary.

A detached piece blocks the squares it occupies but cannot take the rest of the pocket. Touching a wall diagonally does not join it. A detached ring can win the space inside the ring without voting on the surrounding pocket.

Each tile can score at most one point. Exposed tiles score automatically. An enclosed tile bordering an empty pocket scores if its owner leads or ties in at least one pocket it borders. Fully buried tiles are judged separately for each piece. Only buried squares joined by an edge on the same piece form a group. Each distinct tile immediately around the group votes once, even if it is also buried. The group scores if its owner leads or ties. Black tiles always score for the Plague. Stars mark claimed spaces, stripes show splits and crosses mark trapped tiles worth zero.

Fractions count exactly for ranking, with up to two decimals shown on screen. The Plague wins an exact tie with the leading player.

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

[Run the 1v1 trainer](Training/README.md) for continuous AlphaZero self-play on randomized boards with and without the Plague. One network plays both sides, sees scores and territory for free, and searches every decision with 16 simulations by default. It learns from completed games and uses each update on the next batch of moves. The local dashboard shows a sampled match, learning curves and the current and saved training steps.

[Watch AI vs AI or play the latest saved policy on your phone](Training/README.md#watch-or-play-the-latest-policy-on-a-phone). The dashboard supports 1v1 boards from 8 × 8 to 30 × 30, optional Plague play, touch previews and midgame policy refresh.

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

To simulate the Plague, run `dotnet run -c Release --project Checks -- --plague --holdout`. One bot always builds. The other passes on 10% of eligible turns. Both pick a random starting square and scan for a legal placement. For a tactical comparison use `--geometry --holdout` or the [AI self-play measurement](Training/README.md#checkpoints-and-plague-measurements).

To compare opening positions in classic mode with the same simple bot, run `dotnet run -c Release --project Checks -- --balance`. Add `--holdout` for a second set of 1,024 seeds per configuration or `--compare` to compare match lengths. Bots sample placements and affordable sieges for their current shape, maximizing the immediate lead. They have access to full board scores and do not plan ahead. Shared wins count fractionally. Treat these numbers as a diagnostic alongside human playtesting.

## Project layout

- **Assets/Strategio** contains the match, scoring, interface and shared HLSL. The new scene uses the built-in render pipeline. The desktop and Unity players use the same C# game and drawing code.
- **Assets/scripts/Palette/RandomPolyomino.cs** is the original connected-shape generator. Both scenes use the same territory evaluator.
- **Desktop** contains the Windows host, shader wrapper, preview and packaging script. The desktop player runs without the Unity editor.
- **Tools/CheckUnity.ps1** compiles the new scripts against the Unity editor assemblies. Pass `-Editor` with the editor directory and optionally `-Assemblies` with the project's Library/ScriptAssemblies directory to check the original scripts too.
- **Tools/typeface.py** regenerates the bundled glyph atlas from the Fontsource DM Sans 6.0.1 and DM Serif Display 6.0.0 archives. The atlas is already included. Font and dependency notices are in the repository root.
