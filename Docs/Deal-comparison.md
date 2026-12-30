# Plague draws in Strategio 4.3

> These historical win rates used the sum of all player scores. Since 4.5, the Plague competes with the leading player and black tactics cost no future turns. See the [current rules](../README.md#the-plague).

In 4.2, a six-round tray offered sizes 1, 2, 3 and 3 to the Plague. A seven-round tray offered 1, 1, 2 and 3. That extra round cut the chance of a three-square draw in half before any board-size adjustments. In 4.3 the Plague picks among available sizes evenly before applying the existing smaller-shape preferences, then draws a matching piece from the starting trays. Four-round Plague deals now use 1, 3, 3 and 5, still totalling 12 tiles.

## Plague win rates

| Board | Players | Rounds | 4.2 | 4.3 |
| --- | ---: | ---: | ---: | ---: |
| 8 × 8 | 2 | 4 | 1.65% | 13.95% |
| 10 × 10 | 2 | 4 | 0.60% | 11.50% |
| 10 × 10 | 2 | 5 | 12.95% | 9.50% |
| 10 × 10 | 2 | 6 | 32.35% | 11.10% |
| 10 × 10 | 2 | 7 | 4.10% | 10.70% |
| 8 × 13 | 2 | 6 | 33.15% | 10.05% |
| 8 × 14 | 2 | 7 | 4.60% | 9.45% |
| 23 × 23 | 16 | 4 | 0.50% | 4.20% |
| 29 × 29 | 16 | 6 | 28.90% | 2.30% |
| 30 × 30 | 16 | 7 | 0.50% | 2.90% |

On 10 × 10 the difference between six and seven rounds fell from **28.25 to 0.40 percentage points**. With automatic rounds the same shift occurs between 8 × 13 and 8 × 14, and between 29 × 29 and 30 × 30 for sixteen players. All three comparisons show much smaller jumps. The Plague remains a relatively small threat to these sixteen-player builders. Four-round games became harder.

## Method and limits

Each cell in the last two columns covers 2,000 matches with seeds 50000–51999. Both versions use the same starting seat and bot procedure. All players pass on 10% of eligible turns. Otherwise they pick a starting square at random and scan for a legal build. They never attack, reinforce or scout. The 10 × 10 cases use explicit round counts. Other cases use automatic length.

These rates compare full versions, including the scoring changes. The same seed can produce different moves. The comparison measures sensitivity to the deal under a fixed style of play. Human games and trained self-play can give different results.

Run the 4.3 sample from the repository root with `dotnet run -c Release --project Checks -- --deals`. The 4.2 baseline used the same simulation with the game engine from [0854814](https://github.com/RPGSynth/Strategio/commit/0854814fa3b79bd03b9bfcda187d55816227f360).
