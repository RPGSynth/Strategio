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
from championship import MatchPredictions, benchmark, score_series
from train import CudaUpdate, EVAL_RULES, Replay, challenge, search_schedule, update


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

    def test_championship(self):
        with TemporaryDirectory() as folder:
            a = Namespace(run=Path(folder), eval_seed=71)
            champion = a.run / "best.pt"
            latest = a.run / "latest.pt"
            counts = dict(step=10, updates=5)
            metrics = dict(best_eval=1., best_step=5, eval_win=1., eval_step=5, entropy=2.)
            previous = dict(version=CHECKPOINT_VERSION, counts=dict(step=5, updates=2),
                            metrics=metrics.copy(), model={"weight": torch.tensor([1.])})
            torch.save(previous, champion)
            original = champion.read_bytes()

            def save():
                torch.save(dict(version=CHECKPOINT_VERSION, counts=counts, metrics=metrics,
                                model={"weight": torch.tensor([2.])}), latest)

            with patch("train.benchmark") as evaluate:
                # The old 100% baseline does not carry over to the championship.
                evaluate.return_value = dict(eval_win=.5, eval_wins=1, eval_losses=1,
                                             eval_ties=0, eval_plague_losses=2, eval_games=4)
                challenge(a, None, counts, metrics, save)
                self.assertEqual(evaluate.call_args.args[2]["model"]["weight"].item(), 1.)
                self.assertNotIn("best_eval", metrics)
                self.assertEqual(metrics["entropy"], 2.)
                self.assertFalse(metrics["eval_promoted"])
                self.assertEqual(champion.read_bytes(), original)
                challenge(a, None, counts, metrics, save)
                evaluate.assert_called_once()  # a resume does not reroll a tied challenge

                counts.update(step=11, updates=6)
                evaluate.return_value.update(eval_win=0., eval_wins=0, eval_losses=2)
                challenge(a, None, counts, metrics, save)
                self.assertEqual(champion.read_bytes(), original)
                self.assertEqual(metrics["best_step"], 5)

                counts.update(step=12, updates=7)
                evaluate.return_value.update(eval_win=1., eval_wins=2, eval_losses=0)
                challenge(a, None, counts, metrics, save)
                self.assertTrue(metrics["eval_promoted"])
                self.assertEqual(metrics["best_step"], 12)
                self.assertEqual(champion.read_bytes(), latest.read_bytes())
                challenge(a, None, counts, metrics, save)
                self.assertEqual(evaluate.call_count, 3)
                counts.update(step=13, updates=8)
                evaluate.return_value.update(eval_win=None, eval_wins=0, eval_losses=0,
                                             eval_plague_losses=4)
                challenge(a, None, counts, metrics, save)
                self.assertEqual(evaluate.call_args.args[2]["counts"]["step"], 12)
                self.assertEqual(metrics["best_step"], 12)
                self.assertFalse(metrics["eval_promoted"])
                self.assertEqual(len({call.args[3] for call in evaluate.call_args_list}), 4)

    def test_first_champion(self):
        with TemporaryDirectory() as folder:
            a = Namespace(run=Path(folder))
            counts, metrics = dict(step=0, updates=0), {}
            latest = a.run / "latest.pt"
            path = a.run / "best.pt"
            with patch("train.benchmark") as evaluate:
                challenge(a, None, counts, metrics, lambda: self.fail("Saved untrained model"))
                self.assertFalse(path.exists())
                counts.update(step=20, updates=2)
                challenge(a, None, counts, metrics, lambda: torch.save(counts, latest))
                self.assertEqual(torch.load(path, weights_only=True), counts)
                self.assertNotIn("eval_win", metrics)
                self.assertEqual(metrics["best_step"], 20)
                evaluate.assert_not_called()

    def test_challenge_scoring(self):
        modes = np.repeat([True, False, True, False], 2)
        result = score_series(np.array([1, 2, 1, 1, 4, 4, 3, 3]), modes)
        self.assertEqual(result["eval_wins"], 3)
        self.assertEqual(result["eval_losses"], 1)
        self.assertEqual(result["eval_win"], .75)
        self.assertEqual(result["eval_ties"], 2)
        self.assertEqual(result["eval_plague_losses"], 2)
        self.assertEqual(result["eval_plague"], 1.)
        self.assertEqual(result["eval_classic"], .5)
        self.assertIsNone(score_series(np.array([3, 4]), modes[:2])["eval_win"])
        with self.assertRaises(ValueError):
            score_series(np.array([0, 1]), modes[:2])
        with self.assertRaises(ValueError):
            score_series(np.array([1, 1]), np.array([True, False]))

    def test_pair_routing(self):
        a = Namespace(actors=6, max_side=8, candidates=4)
        class Net:
            def __init__(self, value):
                self.inputs = np.empty((2, row_bytes(a)), np.uint8)
                self.value = value

            def predict(self, obs):
                self.last_batch = obs.copy()
                return np.full((2, 6), self.value, np.float32)

        match = MatchPredictions(a, Net(1), Net(2))
        obs = np.zeros((6, row_bytes(a)), np.uint8)
        # Repeated seats, unequal groups, partial chunks, parked games.
        match.set_roots(np.array([0, 0, 1, 0, -1, 1]))
        np.testing.assert_array_equal(match.predict(obs)[:, 0], [1, 2, 2, 2, 0, 1])
        match.set_roots(np.array([0, 1, 0, 1, -1, 0]))
        np.testing.assert_array_equal(match.predict(obs)[:, 0], [1, 1, 1, 1, 0, 2])

    def test_identical_models_tie_on_paired_deals(self):
        a = Namespace(actors=16, max_side=10, min_side=8, sims=4, candidates=12, threads=2, plague_rate=.5)
        torch.set_num_threads(1)
        torch.manual_seed(55)
        model = Network(a.max_side, a.candidates)
        net = Inference(model, 8, row_bytes(a), torch.device("cpu"), False)
        incumbent = dict(model=deepcopy(model.state_dict()), counts=dict(step=17))
        result = benchmark(a, net, incumbent, 1221)
        self.assertEqual(result["eval_wins"], result["eval_losses"])
        self.assertEqual(result["eval_plague_games"], 8)
        self.assertEqual(result["eval_classic_games"], 8)
        self.assertEqual(result["eval_opponent"], 17)
        self.assertEqual(result["eval_sims"], a.sims)
        for key, tensor in model.state_dict().items():
            self.assertTrue(torch.equal(incumbent["model"][key], tensor))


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
