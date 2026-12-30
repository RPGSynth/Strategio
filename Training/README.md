# Strategio self-play

Strategio learns through **AlphaGo Zero–style self-play**. A policy and value network guides a full tree search on every decision. The reigning champion plays both seats, and a separate learner trains on those games before challenging the champion. The trainer runs separately from the desktop player and Unity and uses the same C# rules.

Whenever the Plague is enabled, it tries to add one black tile before each scheduled turn, including the opening turn and skipped turns. This applies at every player count. Each tile is a separate piece. The Plague wins if it matches or beats the highest individual player score immediately after the final turn.

Automatic deals budget three player tiles per turn and one more for the Plague when enabled. Divide the board area by eight for a duel with the Plague or by six for Classic, then round down for the round count. The trays split any remaining squares evenly, leaving at most one square unallocated in a duel. A 20×20 duel lasts 50 rounds with the Plague or 66 in Classic. On 8×8 the counts are eight and ten. This is a theoretical budget. Skips, attacks, conversions and other moves can leave squares open at the end.

The first black tile can land anywhere. The Plague grows into an empty square sharing an edge with a black tile. If players remove the last black tile, the Plague starts again on a random empty square before the next turn.

If every black tile is surrounded, the Plague targets the adjacent player tile closest to the newest surviving black tile. Distance counts horizontal and vertical steps. A seeded draw breaks ties. An unshielded target turns black. If this cuts a piece apart, each connected fragment becomes a separate piece. A shield absorbs the attempt and breaks, leaving the tile in place. If the Plague stays enclosed, it targets the same square on its next turn. Opening an edge lets it spread normally again.

## Start on Windows

Use a .NET 8 compatible SDK and Python with NumPy and PyTorch. The tested GPU environment used Python 3.12, NumPy 2.5.2 and PyTorch 2.11.0+cu128 on an RTX 4080 SUPER. Use a CUDA build of PyTorch for NVIDIA acceleration. The CPU path is useful for tests.

From the repository root, with the intended Python environment activated, use PowerShell.

```powershell
.\Training\Run.ps1 -Background
.\Training\Run.ps1 -Mode Status
.\Training\Run.ps1 -Mode Stop
```

The first command starts training and resumes from the latest checkpoint if one exists. The other two commands inspect progress and request a clean stop. Use `-Python 'C:\path\to\python.exe'` to select an interpreter explicitly. Without `-Background`, the trainer reports progress in the terminal and Ctrl+C requests a checkpoint.

### Board sizes and parallel play

For a two-hour run with no game-count cap on a CUDA PC, use the following command. The optional `-Pipeline` switch (`--pipeline` in Python) divides the 512 concurrent games between two simulator workers. One prepares the next positions while the GPU evaluates the other. Each decision still gets the full search budget of 16 simulations by default.

```powershell
.\Training\Run.ps1 -Background -Pipeline -Games 0 -Minutes 120
```

To sample all 15 square sizes from 16×16 through 30×30 uniformly, use the following settings. Both self-play and head-to-head matches draw from this range. On 30×30, a duel lasts 112 rounds with the Plague or 150 in Classic.

```powershell
.\Training\Run.ps1 -Background -Pipeline -MinSide 16 -MaxSide 30 -SquareOnly -Games 0 -Minutes 120
```

The launcher remembers the board range and shape when resuming or evaluating a saved run. Explicit arguments override these settings. Use `-SquareOnly:$false` to restore the mix of square and rectangular boards. To run until a manual stop, set both limits to zero. A running trainer keeps its current settings until a clean stop and relaunch.

### Read the dashboard

The [local dashboard](http://127.0.0.1:8756/) shows a sampled position, exact scores, search settings, model losses and head-to-head results. The footer identifies the policy playing both seats. Games, moves and updates are lifetime totals, including earlier training modes. Rate charts and the 30-second average start afresh at each launch. Every new decision supplies a search target. The trainer records `searched_moves` for searched decisions and `labelled_games` for completed games with targets.

**Recent outcomes** covers the interval between the oldest and newest of the last 200 log records under the current game rules and training mode. Its Plague win rate counts only games with the Plague enabled. A change of training mode starts a new window for outcomes and search counts while retaining the championship history.

The page polls every 1.6 seconds. Consecutive samples may come from different games. Closing the page leaves training running. To review a finished run, use `.\Training\Run.ps1 -Mode Monitor`.

### Windows launcher settings

| Setting | Default | Meaning |
| --- | ---: | --- |
| `-Games` | 1000000 | Lifetime target, checked after each batch. Use 0 for no game limit |
| `-Minutes` | 120 | Time limit per launch. Use 0 for no time limit |
| `-Actors` | 512 | Concurrent games across workers |
| `-Threads` | 12 | Maximum CPU parallelism per simulator |
| `-Sims` | 16 | Tree simulations on every decision |
| `-Pipeline` | Off | Two workers, each using half of an even actor count |
| `-EvalEvery` | 1000 | Move batches between championship challenges |
| `-SaveEvery` | 500 | Move batches between checkpoints |
| `-LogEvery` | 50 | Move batches between dashboard updates |
| `-Seed` | 3419 | Training seed. Resuming offsets random streams by the saved step |
| `-MinSide`, `-MaxSide` | 8, 20 | Inclusive width and height range |
| `-SquareOnly` | Off | Draw a single side length for each game and use it for both dimensions |
| `-Port` | 8756 | Dashboard bound to loopback, 0 to disable |
| `-Run` | Training/runs/duels | Local files for this experiment |

Use a different directory to start from scratch. Increase the lifetime target to keep training a completed network. A batch can cross the game target by up to one game per actor. No scheduled tasks are installed.

## Watch or play the best policy on a phone

Wait for the first trained champion to be saved as `best.pt`. The game server uses the same Python environment with one extra dependency. From the repository root on Windows, these commands start a local game and print your private address.

```powershell
python -m pip install "waitress>=3.0.2,<4"
.\Training\Phone.ps1
.\Training\Phone.ps1 -Mode Link
```

For remote play, start the game with the optional [Cloudflare Quick Tunnel](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/) flag. This sends the game traffic through Cloudflare and creates a temporary public address. Stop the local instance first if one is already running.

```powershell
.\Training\Phone.ps1 -Cloudflared 'C:\path\to\cloudflared.exe'
.\Training\Phone.ps1 -Mode Link
```

Open the **entire link**, including its private key, on the phone. Keep it private. Anyone with the key can play and see the dashboard. The address can take several minutes to resolve. If the browser opens the locked screen, paste the full link into the key box. The browser removes the key from the address bar after connecting and stores it on that device. The public page contains only the game interface. Game requests require the key, and the server has no routes for downloads, training controls, or weights.

- Press **Watch AI vs AI** to watch the best loaded policy play both sides. Azure and Crimson play a dedicated game on the PC at a pace you control. The trainer continues independently. See exact scores throughout a match, switch between the board and territory map, pause, advance one move or cycle playback from 0.5× to 4×. The game pauses when the page is hidden. After the result, the next match uses the same dimensions and Plague setting with a fresh deal and the latest benchmark leader. Press **Hold** to keep the result.
- Run `.\Training\Phone.ps1 -Mode Link -Watch` to print a private link that starts self-play automatically. In the dashboard, change board dimensions and Plague mode, then tap **Watch AI vs AI** again to start with those settings.
- For a fresh 30×30 match with the Plague, replace `?watch=1` in the private link with `?watch=1&size=30&plague=1`. Keep the key after the `#`. Choose a square size from 8 to 30 and use `plague=0` for Classic. Reloading the page resumes the match.
- For a human duel, choose each side from 8 to 30, switch the Plague on or off, then press **Play against Crimson**. The first player is randomized. Tap a shape, rotate or flip it, then tap the board to preview. Tap again to adjust. **Cancel** clears the preview without spending a shape or turn. **Confirm** makes the move final. The AI plays automatically.
- To attack or reinforce, open Tactics, preview your placement and tap a highlighted piece next to it. An attack keeps your new piece and removes a rival or black shape up to its size. Losing a piece leaves the player's other pieces open to attack immediately. Reinforcement sacrifices the adjacent shape for a permanent, non-stacking shield on one of your pieces or a black piece. On a shielded target, switch between **Break** and **Pierce** before confirming. Break removes the shield alone. Pierce destroys the shield and piece together.
- Every tactic uses the current turn. **Reinforcement spends the selected shape and keeps your next turn.** Attacks against black pieces also cost no future turns. Attacking a rival or breaking a rival's shield costs one future turn. Piercing a rival costs two future turns. In the penultimate round, only black pieces can be pierced.
- **Pass** and **Scout** preview the shape you will spend. Both cost this turn. Scout also shows exact scores and the territory map. The AI sees scores for free. In the final round each seat must build or serve an automatic skip.
- **Refresh policy** loads the reigning champion from `best.pt` without resetting the match. The next computer move uses the loaded weights. A new duel also reloads the champion. All sessions on this server share that policy. On the PC, both phone AIs run 16 Monte Carlo simulations per move over up to 24 choices at each position. The search uses the loaded policy and value estimates, samples hypothetical Plague draws and plays the most visited move. Only the chosen move affects the live board. The dashboard identifies the loaded champion by training step and highlights the refresh button when a challenger has taken the title.
- **Sync** recovers the current position if a connection drops. The last eight browser sessions are held in memory. Restarting the server clears them and rotates the key. It also changes the address for remote play.
- To close the game and tunnel, use `.\Training\Phone.ps1 -Mode Stop`. This leaves the trainer running. The server ends automatically after 12 hours by default. Set `-Hours` from 1 to 48 at launch. The PC must stay awake and connected. The game also works with a finished run.
- Use `-Run` for another experiment or `-Python` for a specific interpreter. The launcher accepts `-Packages` for an isolated Waitress install. The temporary link and service logs are in the run's ignored `phone` directory. Never commit this directory or share its files.

To verify the game locally, run the following tests with the phone dependencies available. They use isolated matches and temporary weights.

```powershell
dotnet build Training/PhoneEngine -c Release
python Training/PhoneEngine/test_duel.py
python Training/test_phone.py
```

## How learning works

- Each game randomizes the deal, opener, dimensions and Plague setting. By default, half of boards are deliberately square and the rest draw their dimensions independently. Use `--square-only` in Python or `-SquareOnly` in PowerShell to sample only squares. The default Plague probability is 50%. The simulator enforces the game's board limits, including a minimum side of 8 with Plague.
- Both seats use the same residual convolutional network. Inputs are relative to the acting player. They include the board and piece connections, territory ownership and splits, shields, all three scores and the leader's margin over the Plague scaled by the square root of the area, pending skips, turn order, the full shape inventories and the starting deal. A dedicated input identifies Plague mode. The opening position already includes the first black piece and its score.
- The policy sees the newest surviving black tile in global input 13 and the pending wall target after a shield break in input 20. Both positions count squares from one in row-major order and divide by the actual board area, excluding padding. Zero means the position is absent. A shield break leaves the newest tile unchanged.
- The agents never spend a turn or shape to scout. They can build in any orientation, siege, fortify or pass. The candidate generator samples up to 24 different legal choices per position. It cycles through distinct shapes and retains room for tactics. It samples normal attacks, reinforcements and piercing attacks separately for player and Plague targets. The observation includes each seat’s remaining skip count and distinguishes piercing from removing only a shield. The network processes both the newly placed shape and its target. The final round offers only placements. Each skipped slot starts with its own Plague draw and advances automatically, without creating an extra training decision.
- **Every decision starts a fresh Monte Carlo tree.** PUCT balances each move’s average return for the acting player against its policy prior and visit count. At the root of training games only, the search mixes 75% of the network prior with 25% Dirichlet noise (α = 0.3). Expanding an edge plays a move on an independent copy of the match, sampling upcoming Plague draws. The tree keeps one sample per edge and never receives the live future seed.
- The network alone evaluates nonterminal leaves. Finished games supply exact results. The value head predicts each seat’s outcome separately because turns can repeat and Plague games are nonzero-sum. A win is +1, a loss is −1 and a shared first place is 0 for both. When the Plague ties or beats the leader, both players receive −1.
- The policy learns the distribution of root visits on every decision. During the first half of a training game the actor samples moves in proportion to their visits. During the second half it plays the most visited move. Championship matches and phone games always choose the most visited move and omit exploration noise.
- A new run uses the learner for both seats until the first champion is saved. The champion’s weights then stay frozen for self-play until another network wins the title. The learner updates from replay once per move batch after it has enough examples. Each batch advances every active game by one decision.
- Only completed trajectories enter the 65,536-position replay buffer. AdamW with weight decay minimizes the sum of policy cross-entropy and mean squared value error. The dashboard tracks policy entropy as a diagnostic. Each .NET worker exchanges data with PyTorch through a fixed-size shared-memory buffer and pipe signals. GPU runs use BF16 autocasting and CUDA graph replay for inference and gradient computation. Losses and gradient norm are checked before each optimizer step.

## Checkpoints and championship matches

`latest.pt` stores the learner, optimizer, counters, configuration and metrics. The launcher saves every 500 batches by default, every 90 seconds if sooner, after each challenge and on a clean stop. Resuming starts fresh games and refills replay. Partially played matches and replay entries are transient. `best.pt` holds the reigning champion. Logs and weights stay outside Git.

Strategio 4.7 uses **rules revision 12** and keeps **checkpoint version 3**. Both the trainer and the phone server check the format before loading. Existing champions defend their title on the current rules. Their old benchmark percentages have no bearing on the result. A new run installs the first trained checkpoint at evaluation time as its initial champion. To start fresh, use a new folder for both programs, for example `-Run .\Training\runs\tactics`.

The Windows launcher schedules a challenge every 1,000 move batches by default. A newer unevaluated checkpoint also challenges on resume and at a normal finish. Self-play pauses briefly so both networks stay fixed. Championship positions and outcomes stay out of training and its game counters.

- The default series has 256 games on 128 new deals, half Classic and half Plague. Both AIs play both seats on every deal. Swapping seats preserves the opening player, board dimensions, starting pieces and random seeds. Smaller runs use the largest even number of games up to the actor count, with at least one pair. The Plague share follows `--plague-rate` rounded to whole pairs.
- Each AI controls its full search tree on its own turn, including simulated replies. The worker tracks the real acting seat even on repeated turns or skips. Both sides use the same search budget on every decision and play their most visited move, as on the phone.
- **The challenger takes the title if its wins exceed its losses against the champion.** A shared first place awards neither side a win. A Plague victory defeats both players. If outright wins are equal, the champion stays. The PC dashboard shows all four counts and the challenger's fraction of decisive games. Each series stands alone.
- The trainer publishes a winner by replacing `best.pt` atomically. The phone loads it on the next new game or when you tap **Refresh policy**. The latest challenger continues training even after a loss.

To measure the Plague against two copies of a fixed saved policy, run `python Training/measure_plague.py --games 250` with the phone engine built and the phone dependencies available. Use `--checkpoint` to select a different weights file and `--simulations 0` to compare against the raw policy on the same deals. The output separates black tiles from the Plague’s territory points. The [historical balance report](../Docs/Plague-balance.md) compares the two modes under earlier rules.

For a separate read-only series between `latest.pt` and `best.pt` after stopping the trainer, run the following command. Set `--eval-seed` to the recorded series seed to replay the same deals. This command never promotes a model.

```powershell
python Training/train.py --run Training/runs/duels --evaluate --actors 256 --sims 16 --min-side 8 --max-side 20 --eval-seed 950117
```

## Verification and customization

```powershell
dotnet run -c Release --project Checks
dotnet build -c Release Training
dotnet Training/bin/Release/net8.0/SelfPlay.dll --test
python Training/test_training.py
python Training/test_pipeline.py
python Training/train.py --help
```

Direct Python runs offer separate settings for search breadth, batch size, replay capacity, learning rate, evaluation frequency and Plague probability. Their defaults are smaller than the Windows launcher preset. For a small CPU smoke test, use a fresh directory.

```powershell
python Training/train.py --run Training/runs/smoke --cpu --actors 8 --sims 4 --batch 32 --games 40 --max-side 10 --port 0
```

For larger boards, increase the maximum side up to 64 and reduce actors, batch and replay as needed. The packed observation takes `384 + 64 × candidates + 12 × max_side²` bytes per position, before targets, pending matches and network activations. GPU compute and memory depend on the padded maximum side. The same network supports different board dimensions.
