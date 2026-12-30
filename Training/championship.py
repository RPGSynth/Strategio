"""Paired head-to-head matches between a frozen challenger and the current champion."""
from copy import copy, deepcopy

import numpy as np

from arena import Arena, row_bytes
from network import Inference


class MatchPredictions:
    """Choose one net per root. Simulated replies belong to that same search."""
    def __init__(self, a, challenger, champion):
        self.nets = challenger, champion
        self.seats = np.arange(a.actors) % 2
        self.pad = np.zeros((len(challenger.inputs), row_bytes(a)), np.uint8)
        self.out = np.zeros((a.actors, a.candidates + 2), np.float32)

    def set_roots(self, seats):
        # Rows 2i and 2i+1 play the same deal with the networks swapped.
        # Finished games are parked by the worker until both sides are done.
        if not ((seats == -1) | (seats == 0) | (seats == 1)).all():
            raise RuntimeError("Unexpected root seat from the match worker")
        self.groups = (np.flatnonzero(seats == self.seats),
                       np.flatnonzero(seats == 1 - self.seats))

    def predict(self, obs):
        batch = len(self.pad)
        for net, group in zip(self.nets, self.groups):
            for start in range(0, len(group), batch):
                rows = group[start:start + batch]
                self.pad[:len(rows)] = obs[rows]
                self.out[rows] = net.predict(self.pad)[:len(rows)]
        return self.out


def score_series(results, plague):
    """Only games won by one AI distinguish the two policies."""
    if not len(results) or len(results) % 2 or not np.isin(results, [1, 2, 3, 4]).all():
        raise ValueError("Expected complete seat-swapped pairs")
    if not np.array_equal(plague[::2], plague[1::2]):
        raise ValueError("Plague modes differ within a pair")
    seat = np.arange(len(results)) % 2
    won, lost = results == 1 + seat, results == 2 - seat
    decisive = won | lost
    wins, losses = int(won.sum()), int(lost.sum())

    def win_rate(mask):
        decision = mask & decisive
        return float(won[decision].mean()) if decision.any() else None

    return dict(eval_kind="head_to_head", eval_games=len(results),
                eval_wins=wins, eval_losses=losses,
                eval_ties=int((results == 3).sum()), eval_plague_losses=int((results == 4).sum()),
                eval_win=win_rate(decisive), eval_plague=win_rate(plague), eval_classic=win_rate(~plague),
                eval_plague_games=int(plague.sum()), eval_classic_games=int((~plague).sum()))


def benchmark(a, inference, incumbent, seed):
    """Both players get the same search budget on every decision, including fast training runs."""
    fixed = copy(a)
    fixed.actors = max(2, min(256, a.actors - a.actors % 2))
    # The trainer makes no updates during a challenge. Keep the two sets of
    # parameters independent, including the buffers captured by CUDA graphs.
    model = deepcopy(inference.model)
    model.load_state_dict(incumbent["model"])
    model.eval()
    batch = min(128, fixed.actors // 2, len(inference.inputs))
    graph = inference.graph is not None
    size = row_bytes(fixed)
    challenger = Inference(inference.model, batch, size, inference.device, graph)
    champion = Inference(model, batch, size, inference.device, graph)
    predictions = MatchPredictions(fixed, challenger, champion)
    with Arena(fixed, seed, evaluation=True) as boards:
        while True:
            _, _, info = boards.turn(predictions)
            if (info[:, 1] != 0).all():
                break
    result = score_series(info[:, 1], info[:, 2].astype(bool))
    result.update(eval_seed=seed, eval_sims=fixed.sims, eval_opponent=incumbent["counts"]["step"])
    return result
