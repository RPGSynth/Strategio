"""Fast bridge and learning checks. Run after building SelfPlay.csproj in Release."""
from argparse import Namespace
import unittest

import numpy as np
import torch

from arena import Arena, row_bytes, sample_board
from network import Inference, Network
from train import Replay, update


class Tests(unittest.TestCase):
    def test_rewards(self):
        a = Namespace(actors=4, candidates=4, max_side=8, replay=128)
        replay = Replay(a)
        info = np.zeros((4, 13))
        roots = np.zeros((4, row_bytes(a)), dtype=np.uint8)
        pi = np.full((4, 4), .25, dtype=np.float32)
        replay.append(roots, pi, info)
        self.assertEqual(replay.count, 0)
        info[:, 0] = 1
        info[:, 1] = [1, 2, 3, 4]
        replay.append(roots, pi, info)
        np.testing.assert_array_equal(replay.y[:8], [
            [1, -1], [-1, 1], [-1, 1], [1, -1], [0, 0], [0, 0], [-1, -1], [-1, -1]])

    def test_end_to_end(self):
        torch.manual_seed(43)
        np.random.seed(11)
        torch.set_num_threads(1)
        device = torch.device("cpu")
        a = Namespace(actors=16, candidates=12, max_side=11, min_side=6,
                      replay=1024, sims=6, threads=3, plague_rate=.5)
        model = Network(a.max_side, a.candidates)
        net = Inference(model, a.actors, row_bytes(a), device, False)
        replay = Replay(a)
        modes, shapes = set(), set()
        with Arena(a, 22) as arena:
            for _ in range(20):
                roots, pi, info = arena.turn(net)
                np.testing.assert_allclose(pi.sum(1), 1)
                moves = roots[:, 384:384 + 48*a.candidates].view(np.int16).reshape(a.actors, -1, 24)
                self.assertTrue((pi[moves[:, :, 5] == 0] == 0).all())
                for x, row in zip(roots, info):
                    s = sample_board(x, row, a)
                    modes.add(s["plague"])
                    shapes.add((s["width"], s["height"]))
                    self.assertEqual(s["board"].count(-2), s["black"])
                    self.assertLess(s["turn"], s["total"])
                    g = x[:384].view(np.float32)
                    self.assertEqual(g[0], row[2])
                    self.assertAlmostEqual(g[10] * (row[3]*row[4])**.5, row[7+int(row[0])], places=4)
                replay.append(roots, pi, info)
        self.assertEqual(modes, {False, True})
        self.assertGreater(len(shapes), 4)
        self.assertGreater(replay.count, 64)
        opt = torch.optim.AdamW(model.parameters(), lr=.001)
        before = net.predict(roots)
        losses = update(model, opt, replay.sample(64, device), False)
        after = net.predict(roots)
        self.assertTrue(np.all(np.isfinite(losses)))
        self.assertGreater(np.abs(after[:, :-2] - before[:, :-2]).max(), 1e-6)
        self.assertGreater(np.abs(after[:, -2:] - before[:, -2:]).max(), 1e-6)


if __name__ == "__main__":
    unittest.main()
