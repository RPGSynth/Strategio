# Plague balance in Strategio 4.5

> Historical results. [Version 4.6](Plague-4.6.md) uses longer automatic deals and gives the Plague one attempt on every player turn at all table sizes.

The Plague won **428 of 4,160 games (10.3%)** against a simple tactical bot on automatic deals. The main test covered 11 configurations with 256 games each. A second test covered 21 more configurations with 64 games each. These counts describe the mix of tests below. They do not predict a human win rate.

## What changed on the board

An unopposed Plague in a duel gets one square every player turn. Its size increases linearly. Territory can change suddenly when a single square closes a pocket or swings a vote. Black wins an exact tie with the leading player.

The geometry gives players two separate ways to fight back.

- **Control the edges.** Adding a square next to one black neighbour increases the outline of the black region by two edges. Next to two neighbours the outline stays the same. Next to three it shrinks by two. Board edges and player walls block expansion. A single empty square touching several black edges has only one chance in the draw. A narrow opening can steer the next growth.
- **Control the breach.** Closing every edge makes the nearest wall tile vulnerable. Distance is the sum of horizontal and vertical steps from the newest surviving black square. A shield buys one Plague attempt. Opening a gap before the next attempt saves the tile from immediate conversion. A single converted tile can split a shape, so a one-tile bridge is risky even when the shape is large.

## Why the schedule depends on the table

On automatic deals there are about 0.12 × board area player turns. With P players each gets about a P-th of those turns and three tiles per turn on average. If black grows on every turn, its raw material relative to one player is about P / 3. On 20 × 20 that means 48 attempts against 72 tiles per player in a duel, 36 at four players and 18 at eight. The board area cancels from this ratio. Larger boards still change how often players reach the boundary of the outbreak, and how much territory a breach can swing.

Duels keep one attempt per player turn. For three or more players the following empirical schedule is fixed before the first move. It never uses the score or the current size of the outbreak.

```text
T = players × rounds
rate = min(4.9, 0.6 + 1.25 × sqrt(players))
length factor = clamp((48 / T)^0.08, 0.8, 1.025)
attempts = min(T, round(rounds × rate × length factor))
scheduled through turn t = ceil(t × attempts / T)
```

Growth happens before the player acts whenever this last number increases. The first turn always qualifies. Skipped player turns count. A wipeout forces one seed on the next turn, even between scheduled attempts. It never adds a second tile on that turn or resets the schedule. A shield break uses one attempt. Waiting leaves a pending breach in place. Each black tile destroyed subtracts one from the standing tile count. A conversion adds one black tile and removes one player tile.

## Tactical benchmark

Each seat samples up to 48 actions and considers builds and attacks. It values immediate territory, diagonal walls and damage to the leading rival and the Plague. It charges a cost for a future skipped turn. It sees the public position and exact scores without seeing the future random draw. It never reinforces, passes or scouts. Separate game tests cover shield breaks and follow-up conversions.

| Board | Players | Scheduled attempts | Plague wins / 256 | Win rate | Mean attacks on black |
|---|---:|---:|---:|---:|---:|
| 8 × 8 | 2 | 8 | 5 | 2.0% | 3.19 |
| 10 × 10 | 2 | 12 | 2 | 0.8% | 4.78 |
| 12 × 12 | 2 | 18 | 17 | 6.6% | 5.71 |
| 14 × 14 | 2 | 24 | 43 | 16.8% | 6.59 |
| 16 × 16 | 2 | 30 | 21 | 8.2% | 7.48 |
| 18 × 18 | 2 | 38 | 32 | 12.5% | 8.71 |
| 20 × 20 | 2 | 48 | 26 | 10.2% | 9.94 |
| 20 × 20 | 3 | 44 | 31 | 12.1% | 9.27 |
| 20 × 20 | 4 | 37 | 35 | 13.7% | 8.75 |
| 20 × 20 | 8 | 25 | 16 | 6.3% | 8.26 |
| 24 × 24 | 16 | 19 | 31 | 12.1% | 8.03 |

With one attempt every player turn in the same multiplayer tests, black won 76, 208, 253 and 256 games respectively. Spacing attempts reduced the multiplayer win rate from 793/1,024 to 113/1,024.

The main test produced 259 wins in 2,816 games (9.2%). The extended test produced 169 in 1,344 (12.6%). The extended results varied widely. On 64 × 64 the Plague won 13/64 duels and 7/64 games with 16 players. On 40 × 40 it won 0/64 at four players and 15/64 at sixteen. The 8 × 64 rectangle at sixteen players gave 10/64. A larger sample and human play would help distinguish unusually hard setups from ordinary variation. Custom match lengths were outside these tests.

## Phone policy

The earlier policy from step 32,000 played 48 duels per board with 16 search simulations per move, using seed 273984. The Plague won 9 on 20 × 20, 19 on 8 × 8 and 17 on 14 × 14. The two AIs frequently attacked each other on 20 × 20 and removed no black tiles. Their weights predate the current rules. These matches measure the old policy's behaviour and are excluded from the tactical benchmark.

## Reproduce the tests

Run from the repository root with .NET 8. The phone measurement also needs the [training environment and the same checkpoint](../Training/README.md).

```powershell
dotnet run -c Release --project Checks -- --geometry --holdout
dotnet run -c Release --project Checks -- --geometry --extended
python Training/measure_plague.py --boards 20x20 8x8 14x14 --games 48 --simulations 16 --seed 273984
```
