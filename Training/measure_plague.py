"""Run independent, seeded Plague matches using the phone's AI-vs-AI worker."""
import argparse
from pathlib import Path
import random

import torch

from phone import CANDIDATES, SIMULATIONS, SIDE, Champion, Game, HERE


def dimensions(text):
    try:
        w, h = map(int, text.lower().split("x"))
        if 8 <= w <= SIDE and 8 <= h <= SIDE:
            return w, h
    except ValueError:
        pass
    raise argparse.ArgumentTypeError(f"Use WxH with both sides between 8 and {SIDE}.")


def measure(worker, policy, w, h, games, seed):
    # A size gets the same deals regardless of order or the other sizes tested.
    rng = random.Random(seed + 100 * w + h)
    wins = ties = sieges = stalls = points = black = territory = moves = 0
    for _ in range(games):
        worker.act(policy, dict(op="start", width=w, height=h, plague=True, watch=True,
                                seed=rng.randrange(2**31), side=SIDE, k=CANDIDATES))
        while not worker.state["finished"]:
            previous = worker.state["turn"]
            worker.act(policy, dict(op="next"))
            # A single action can advance several scheduled turns after tactics.
            turns = worker.state["turn"] - previous
            moves += turns
            draws = {worker.state["ids"][i] for i in worker.state["lastBlack"]}
            stalls += turns - len(draws)
            sieges += worker.state["lastMove"]["kind"] == 1
        g = worker.state
        combined = g["combined"]
        if (g["winner"] == "plague") != (g["plagueScore"] >= combined):
            raise RuntimeError("Winner and combined scores disagree.")
        wins += g["winner"] == "plague"
        ties += g["plagueScore"] == combined
        black += g["black"]
        territory += g["plagueScore"] - g["black"]
        points += combined
    print(f"{w}x{h}  {wins}/{games} Plague wins ({wins/games:.1%}, {ties} on equal scores)  "
          f"per turn: team {points/moves:.3f}, Plague {(black+territory)/moves:.3f} "
          f"({black/moves:.3f} tiles + {territory/moves:.3f} territory)  "
          f"per game: sieges {sieges/games:.2f}, stalls {stalls/games:.3f}", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--checkpoint", type=Path, default=HERE / "runs/duels/best.pt")
    parser.add_argument("--games", type=int, default=250, help="Games per board size")
    parser.add_argument("--simulations", type=int, default=SIMULATIONS, help="Lookahead per action, 0 for raw policy")
    parser.add_argument("--seed", type=int, default=273984)
    parser.add_argument("--boards", nargs="+", type=dimensions,
                        default=[(8, 8), (10, 10), (12, 12), (16, 16), (20, 20)])
    args = parser.parse_args()
    if args.games < 1:
        parser.error("--games must be positive")
    if not 0 <= args.simulations <= 64:
        parser.error("Choose between 0 and 64 simulations.")
    torch.set_num_threads(1)
    policy = Champion(args.checkpoint)
    print(f"Policy step {policy.meta['step']}, seed {args.seed}, {args.simulations} simulations", flush=True)
    worker = Game(args.simulations)
    try:
        for w, h in args.boards:
            measure(worker, policy, w, h, args.games, args.seed)
    finally:
        worker.close()


if __name__ == "__main__":
    main()
