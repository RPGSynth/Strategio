# Plague balance in Strategio 4.0

> Version 4.5 compares the Plague with the highest individual score and removes all skip penalties for tactics targeting black pieces. The experiments below used the sum of all player scores.

> These results predate Strategio 4.1. The current [rules](../README.md#the-plague) change the timing and location of Plague growth, the cost of fortification and the choices against shields. Strategio 4.2 also separated adjacent pockets. Version 4.3 changed wall votes, buried scoring, hit immunity and how the Plague chooses a size. The percentages below apply to the older rules and checkpoints.

Each scheduled turn gives the Plague a chance to place one black shape of up to three tiles. It scores its black squares and can also win empty territory. A siege or shield places a shape and costs the player's next turn. Losing that turn often leaves the players unable to beat the Plague, even when the attack helps one of them lead the other.

## What lookahead changed on the phone

The same step 4,000 network played both seats on 125 fresh deals per size. Each deal was played twice with the same starting seed and a limit of 24 candidate actions per position. One run chose the highest policy score directly. The second used the phone game's 16 simulations per move. The two runs had the same game rules and weights. Once play diverged, later positions and sampled candidates could differ.

| Board | Plague wins without search | Plague wins with search | Sieges per game without search | Sieges per game with search |
| --- | ---: | ---: | ---: | ---: |
| 8 × 8 | 66/125 (52.8%) | 34/125 (27.2%) | 3.54 | 2.78 |
| 12 × 12 | 88/125 (70.4%) | 53/125 (42.4%) | 6.01 | 4.76 |
| 20 × 20 | 109/125 (87.2%) | 54/125 (43.2%) | 16.70 | 14.17 |

On 20 × 20, lookahead raised the players' combined average from 1.199 to 1.453 points per scheduled turn. The Plague also benefited, rising from 1.374 to 1.459 points per turn. Its latter score included 1.342 points in black tiles and 0.117 in captured territory. Five of its 54 wins came from equal totals.

These results describe one early checkpoint. Future networks and human players can behave differently. To repeat the comparison, use [the phone engine and dependencies](../Training/README.md#watch-or-play-the-best-policy-on-a-phone). Keep the same checkpoint for both runs. The measurement tool uses its own match worker and leaves active games and training alone.

```powershell
dotnet build Training/PhoneEngine -c Release
Copy-Item Training/runs/duels/best.pt Training/runs/comparison.pt
python Training/measure_plague.py --checkpoint Training/runs/comparison.pt --games 125 --seed 418320 --boards 20x20 12x12 8x8 --simulations 0
python Training/measure_plague.py --checkpoint Training/runs/comparison.pt --games 125 --seed 418320 --boards 20x20 12x12 8x8 --simulations 16
```

---

# Historical results for Strategio 3.1

The remaining sections describe the older rules and model format. Run their commands with the corresponding older source and checkpoints.

## Why the Plague won more often on wide boards

Automatic games give both sides roughly the same number of turns per unit of area. A larger board does leave more room to spread. With the step 29,000 policy playing both seats, ordinary Plague spreads on 20 × 20 boards had about 42 possible contact squares on average, up from 16 on 12 × 12. Even on 12 × 12, though, an entire game averaged fewer than 0.02 stalled draws in the independent comparison below.

The larger change came from **lost player material**. Each successful siege spends an attacking shape, removes the rival shape and still gives the Plague a response. In the original rules, average siege count increased from 0.88 per game at 12 × 12 to 3.49 at 20 × 20. The shapes spent and removed cost the team 4.42 and 21.53 tiles per game respectively, before territory scoring. Black growth stayed near 2.75 squares per turn on both boards. The players' combined territory fell from 2.91 to 2.63 points per turn.

To isolate the role of sieges, a separate test replayed 384 deals at 20 × 20 with the same model, ranking and legal candidate generation. Excluding siege choices from selection reduced Plague wins from 70.6% to 37.2%. This tests the effect of this policy's decisions. People and other policies can play differently.

## What changed

- The shorter edge determines how much room is available. If either side is 10 or less, growth is unchanged. Wider boards increasingly favour smaller pieces up to a shorter edge of 20.
- The additional draw bias scales down for more players and crowded custom deals. In very long games, the total expected extra samples from the new ordinary growth adjustment is capped because each player still has only three sieges.
- On eligible boards a siege removing two or more tiles strengthens the small-piece bias for that response and the following response. Overlapping effects never stack. A pass, a shield break or a single-tile removal cannot start the effect.
- Samples still come from the pooled starting shapes. Only one shape can land per action. The 5% jump chance, permanence, capacity reserve and collective scoring rule are unchanged. Nobody gets points back. An equal combined score still loses to the Plague.

## Independent comparison

Both seats used the same frozen step 29,000 network and the phone's highest-ranked action among up to 96 candidates. Each row used 1,024 new deals repeated with the same seeds under both rule sets. The figures come from batched float32 inference. A single-game CPU run can diverge on close action scores. These are spectator match results, separate from the trainer's random-builder benchmark and tree-search training games.

| Board | Plague wins before | Plague wins after | Mean black tiles before | Mean black tiles after |
| --- | ---: | ---: | ---: | ---: |
| 12 × 12 | 45.3% | 38.7% | 49.59 | 48.07 |
| 14 × 14 | 53.1% | 39.9% | 66.04 | 61.64 |
| 16 × 16 | 57.9% | 35.7% | 83.65 | 75.76 |
| 18 × 18 | 60.5% | 34.0% | 104.84 | 93.15 |
| 20 × 20 | 74.7% | 39.9% | 131.98 | 113.71 |
| 12 × 20 | 45.5% | 39.2% | 77.25 | 74.67 |

A second check replayed the original 2,000 phone games one at a time. The 8 × 8 and 10 × 10 results stayed at 16.4% and 26.4%. The 12 × 12 result moved from 44.0% to 39.5%, 16 × 16 from 58.8% to 34.8% and 20 × 20 from 76.4% to 42.4%. At 20 × 20 the new rules gave the same model room to attack more often. Recheck that behaviour as training continues.

A later champion at step 65,000 played the same 1,024 seeded deals per size on both versions. Its Plague loss rate moved from 78.9% to 42.1% at 20 × 20, from 40.8% to 22.6% at 16 × 16, and from 29.2% to 24.9% at 12 × 12. On 8 × 8 and 10 × 10, both versions yielded 12.2% and 19.3% respectively. The size of the effect depends on how the players handle sieges and territory.

The multiplayer checks use simpler bots, so expect different results. A bot that always builds can leave the Plague very little chance on large boards. In the mixed test with 10% passes, Plague wins ranged from 33.8% to 58.8% across the sampled 2–16 player setups. The broadest boards used only 80 games per setup.

## Repeat the checks

Use the [phone setup](../Training/README.md#watch-or-play-the-best-policy-on-a-phone) with a local checkpoint. The measurement tool holds the checkpoint fixed and runs its own engine. It does not start a server or touch training. To compare versions, use the same checkpoint and seed with each engine build. The step 29,000 weights stay local.

```powershell
dotnet build Training/PhoneEngine -c Release
python Training/measure_plague.py --games 1024 --seed 273984 --boards 12x12 14x14 16x16 18x18 20x20 12x20
dotnet run -c Release --project Checks -- --plague --holdout
```
