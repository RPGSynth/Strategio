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
    wins = ties = sieges = cleared = points = black = territory = turns = 0
    pierces = breaks = shields = reseeds = conversions = wall_breaks = 0
    for _ in range(games):
        worker.act(policy, dict(op="start", width=w, height=h, plague=True, watch=True,
                                seed=rng.randrange(2**31), side=SIDE, k=CANDIDATES))
        while True:
            g = worker.state
            # Growth precedes the active turn and each skipped slot. The opening
            # state contains the seed. A finished state can only add skipped draws.
            slots = len(g["skipped"]) + int(not g["finished"])
            turns += slots
            draws = {g["ids"][i] for i in g["lastBlack"]}
            if len(draws) + len(g["lastShieldBreaks"]) != slots or len(g["lastBlack"]) != len(draws):
                raise RuntimeError("Each scheduled turn must add one black tile or break a shield.")
            conversions += len(g["lastConversions"])
            wall_breaks += len(g["lastShieldBreaks"])
            if g["finished"]:
                break
            worker.act(policy, dict(op="next"))
            action = worker.state["lastMove"]
            sieges += action["kind"] in (1, 4)
            pierces += action["kind"] == 4
            breaks += action["absorbed"]
            shields += action["kind"] == 2
            reseeds += action["reseeded"]
        leader = max(g["scores"])
        if (g["winner"] == "plague") != (g["plagueScore"] >= leader):
            raise RuntimeError("Winner and leading score disagree.")
        wins += g["winner"] == "plague"
        ties += g["plagueScore"] == leader
        cleared += g["black"] == 0
        black += g["black"]
        territory += g["plagueScore"] - g["black"]
        points += leader
    print(f"{w}x{h}  {wins}/{games} Plague wins ({wins/games:.1%}, {ties} on equal scores)  "
          f"clear at finish {cleared}/{games}  "
          f"per turn: leader {points/turns:.3f}, Plague {(black+territory)/turns:.3f} "
          f"({black/turns:.3f} tiles + {territory/turns:.3f} territory)  "
          f"per game: sieges {sieges/games:.2f} ({breaks/games:.2f} breaks, {pierces/games:.2f} pierces), "
          f"reinforcements {shields/games:.2f}, reseeds {reseeds/games:.2f}, conversions {conversions/games:.3f}, "
          f"shields broken by Plague {wall_breaks/games:.3f}", flush=True)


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
