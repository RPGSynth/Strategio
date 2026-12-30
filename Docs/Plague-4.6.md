# Strategio 4.6 playtests

With the Plague enabled, each automatic deal reserves one black square per scheduled turn. The remaining squares are divided equally between the player trays. A 20 × 20 duel now has 50 rounds, with 150 tiles per player and 100 growth attempts. Before any move, both sides can see the full deal length. A shield absorbs exactly one conversion attempt. No player count or score slows growth.

## What actually fills the board?

The policy saved at step 72,000 played both seats in 256 seeded 20 × 20 duels per mode. The test used batched inference, 24 candidate choices and 16 search simulations per move. The policy had mostly trained on shorter games. These results describe that checkpoint.

| Mode | Mean final occupancy | Mean skipped turns per game | Plague victories |
|---|---:|---:|---:|
| Plague | 67.4% | 23.8 | 49/256 (19.1%) |
| Classic | 47.5% | 38.6 | — |

Only occupied squares count toward coverage. In the Plague duels, the board ended with an average of 174.7 player tiles and 95 black tiles. Taking a square from an existing wall changes its owner without filling a new space.

## What changes at larger tables?

The following separate benchmark uses a bot that compares builds and sieges by immediate territory and material. It never reinforces. Run `dotnet run -c Release --project Checks -- --geometry --holdout` from the repository root to reproduce it. These games use different seeds and strategies from the trained policy.

| Board | Players | Plague victories | Mean leader score | Mean Plague score |
|---|---:|---:|---:|---:|
| 8 × 8 | 2 | 66/256 | 15.23 | 12.04 |
| 20 × 20 | 2 | 228/256 | 73.96 | 88.21 |
| 20 × 20 | 3 | 255/256 | 62.92 | 88.23 |
| 20 × 20 | 4 | 256/256 | 52.82 | 88.76 |
| 20 × 20 | 8 | 256/256 | 33.99 | 86.47 |
| 24 × 24 | 16 | 256/256 | 27.41 | 131.71 |

On 20 × 20, four players receive 75 tiles each while the Plague gets 100 growth attempts. A player needs territory, attacks on black or shield breaks to overcome that difference. Ties still go to the Plague. These results exceed the earlier 10% design target. The tests do not establish human win rates.
