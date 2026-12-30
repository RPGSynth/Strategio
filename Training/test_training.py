"""Fast bridge and learning checks. Run after building SelfPlay.csproj in Release."""
from argparse import Namespace
from copy import deepcopy
from itertools import islice
from pathlib import Path
from tempfile import TemporaryDirectory
import json
import unittest
from unittest.mock import patch

import numpy as np
import torch

from arena import Arena, row_bytes, sample_board
from monitor import _Run
from network import CHECKPOINT_VERSION, Inference, Network
from train import CudaUpdate, EVAL_RULES, Replay, resume_champion, search_schedule, update


class Tests(unittest.TestCase):
    def test_outcomes_after_rule_change(self):
        with TemporaryDirectory() as folder:
            log = Path(folder) / "metrics.jsonl"
            run = _Run(folder)
            rows = [
                dict(step=10, eval_rules=EVAL_RULES - 1, eval_win=.99, plague_games=100, plague_wins=10),
                dict(step=10, game_rules=EVAL_RULES, plague_games=100, plague_wins=10),
                dict(step=20, game_rules=EVAL_RULES, plague_games=105, plague_wins=14),
            ]
            log.write_text("".join(json.dumps(r) + "\n" for r in rows))
            state = json.loads(run.snapshot())
            self.assertEqual(state["rows"], rows[1:])
            self.assertIsNone(state["evaluation"])
            self.assertEqual(state["recent"]["plague_games"], 5)
            self.assertEqual(state["recent"]["plague_wins"], 4)

    def test_resume_champion(self):
        with TemporaryDirectory() as folder:
            a = Namespace(run=Path(folder), actors=4, candidates=4, max_side=8)
            path = a.run / "best.pt"
            model = Network(a.max_side, a.candidates)
            net = Inference(model, a.actors, row_bytes(a), torch.device("cpu"), False)
            incumbent = Network(a.max_side, a.candidates)
            incumbent.policy[-1].bias.detach().fill_(1)
            torch.save(dict(version=CHECKPOINT_VERSION, model=incumbent.state_dict(), optimizer={"step": 18},
                            counts={"step": 20, "games": 101}, metrics={"eval_win": .95, "eval_rules": EVAL_RULES - 1}), path)
            old = dict(best_eval=.95, best_step=20, eval_win=.8, eval_step=30, eval_rules=EVAL_RULES - 1, entropy=2.)
            result = dict(eval_win=.75, eval_rules=EVAL_RULES, eval_games=4)
            with patch("train.benchmark", return_value=result) as evaluate:
                metrics = old.copy()
                resume_champion(a, net, metrics)
                self.assertEqual(evaluate.call_args.args[1].model.policy[-1].bias.item(), 1)
                self.assertEqual(model.policy[-1].bias.item(), 0)
                self.assertEqual(metrics, dict(best_eval=.75, best_step=20, entropy=2.))
                # The last saved training state might still contain the old rating.
                resume_champion(a, net, old)
                evaluate.assert_called_once()
                self.assertEqual(old, metrics)
            saved = torch.load(path, weights_only=True)
            self.assertEqual(saved["counts"], dict(step=20, games=101))
            self.assertEqual(saved["optimizer"], dict(step=18))
            self.assertEqual(saved["metrics"], dict(result, eval_step=20, best_eval=.75, best_step=20))
            for name, value in incumbent.state_dict().items():
                self.assertTrue(torch.equal(saved["model"][name], value))

    def test_rewards(self):
        a = Namespace(actors=4, candidates=4, max_side=8, replay=128)
        replay = Replay(a)
        info = np.zeros((4, 14))
        roots = np.zeros((4, row_bytes(a)), dtype=np.uint8)
        pi = np.full((4, 4), .25, dtype=np.float32)
        replay.append(roots, pi, info)
        self.assertEqual(replay.count, 0)
        info[:, 0] = 1
        info[:, 1] = [1, 2, 3, 4]
        replay.append(roots, pi, info)
        np.testing.assert_array_equal(replay.y[:8], [
            [1, -1], [-1, 1], [-1, 1], [1, -1], [0, 0], [0, 0], [-1, -1], [-1, -1]])

    def test_fast_terminal_rewards_only_searched_moves(self):
        a = Namespace(actors=2, candidates=4, max_side=8, replay=16)
        replay = Replay(a)
        roots = np.zeros((2, row_bytes(a)), np.uint8)
        roots[:, 0] = [41, 52]
        visits = np.eye(4, dtype=np.float32)[:2]
        info = np.zeros((2, 14), np.float32)
        info[:, 0] = [1, 0]
        replay.append(roots, visits, info)

        # A fast turn only returns one root for display. Actor 0's earlier
        # search was for seat 1, which won on seat 0's final move.
        display = np.zeros_like(roots[:1])
        info[:, :2] = [[0, 2], [1, 0]]
        replay.append(display, np.zeros_like(visits), info, fast=True)
        self.assertEqual(replay.count, 1)
        # Actor 0 then finishes an entirely unsearched game. Actor 1 loses
        # to the Plague, which supplies the outcome for its pending search.
        info[:, :2] = [[1, 1], [1, 4]]
        replay.append(display, np.zeros_like(visits), info, fast=True)
        self.assertEqual(replay.count, 2)
        self.assertFalse(any(replay.pending))
        np.testing.assert_array_equal(replay.x[:2], roots)
        np.testing.assert_array_equal(replay.pi[:2], visits)
        np.testing.assert_array_equal(replay.y[:2], [[1, -1], [-1, -1]])

    def test_search_schedule(self):
        self.assertTrue(all(islice(search_schedule(1, 43), 100)))
        for interval in (2, 5, 12):
            schedule = list(islice(search_schedule(interval, 43), interval * 5000))
            self.assertTrue(schedule[0])
            self.assertEqual(schedule[:100], list(islice(search_schedule(interval, 43), 100)))
            gaps = np.diff(np.flatnonzero(schedule))
            self.assertEqual(set(gaps), {interval - 1, interval, interval + 1})
            self.assertAlmostEqual(gaps.mean(), interval, delta=.05)

    @unittest.skipUnless(torch.cuda.is_available() and torch.cuda.is_bf16_supported(), "BF16 CUDA required")
    def test_cuda_update_matches_eager(self):
        torch.manual_seed(74)
        torch.set_num_threads(1)
        a = Namespace(actors=8, candidates=8, max_side=8, min_side=8, sims=3, threads=2, plague_rate=.5)
        policy = Inference(Network(8, 8), a.actors, row_bytes(a), torch.device("cpu"), False)
        batches = []
        with Arena(a, 117) as arena:
            for reward in ((-1., -1.), (1., -1.), (-1., 1.)):
                roots, visits, _ = arena.turn(policy)
                batches.append((torch.from_numpy(roots).cuda(), torch.from_numpy(visits).cuda(),
                                torch.tensor([reward] * a.actors, device="cuda")))

        eager = Network(8, 8).to("cuda", memory_format=torch.channels_last)
        captured = deepcopy(eager)
        reference = torch.optim.AdamW(eager.parameters(), lr=.00065, fused=True)
        opt = torch.optim.AdamW(captured.parameters(), lr=.00065, fused=True)
        graph = CudaUpdate(captured, opt, batches[0])
        self.assertFalse(opt.state)
        for p, q in zip(eager.parameters(), captured.parameters()):
            torch.testing.assert_close(p, q, rtol=0, atol=0)

        for step, samples in enumerate(batches, 1):
            expected = update(eager, reference, samples, True)
            actual = graph(samples)
            np.testing.assert_allclose(actual, expected, rtol=1e-5, atol=1e-6)
            for p, q in zip(eager.parameters(), captured.parameters()):
                self.assertEqual(opt.state[q]["step"].item(), step)
                torch.testing.assert_close(p.grad, q.grad)
                torch.testing.assert_close(p, q)

        x, pi, y = batches[-1]
        with self.assertRaisesRegex(RuntimeError, "Nonfinite"):
            graph((x, pi, torch.full_like(y, float("nan"))))
        for p, q in zip(eager.parameters(), captured.parameters()):
            self.assertEqual(opt.state[q]["step"].item(), len(batches))
            torch.testing.assert_close(p, q)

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
            # A full Classic duel on the largest test board lasts 40 turns.
            for _ in range(2 * (a.max_side ** 2 // 6)):
                roots, pi, info = arena.turn(net)
                np.testing.assert_allclose(pi.sum(1), 1)
                moves = roots[:, 384:384 + 64*a.candidates].view(np.int16).reshape(a.actors, -1, 32)
                self.assertTrue((pi[moves[:, :, 5] == 0] == 0).all())
                for x, row in zip(roots, info):
                    s = sample_board(x, row, a)
                    modes.add(s["plague"])
                    shapes.add((s["width"], s["height"]))
                    self.assertEqual(s["board"].count(-2), s["black"])
                    self.assertGreaterEqual(s["plagueScore"], s["black"] - 1e-5)
                    self.assertLess(s["turn"], s["total"])
                    rounds = s["width"] * s["height"] // (8 if s["plague"] else 6)
                    self.assertEqual(s["total"], 2 * rounds)
                    g = x[:384].view(np.float32)
                    self.assertEqual(g[0], row[2])
                    self.assertEqual(g[7] * 256, rounds)
                    self.assertAlmostEqual(g[8] * (row[3]*row[4])**.5, s["plagueScore"], places=4)
                    self.assertAlmostEqual(g[10] * (row[3]*row[4])**.5, row[7+int(row[0])], places=4)
                    self.assertAlmostEqual(g[25] * (row[3]*row[4])**.5, max(s["scores"]) - s["plagueScore"], places=4)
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
