"""Search, replay and learning checks. Build SelfPlay.csproj in Release first."""
from argparse import Namespace
from copy import deepcopy
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory
import json
import unittest
from unittest.mock import patch

import numpy as np
import torch

from arena import INFO_SIZE, Arena, row_bytes, sample_board
from monitor import _Run
from network import CHECKPOINT_VERSION, Inference, Network
from train import CudaUpdate, GAME_RULES, Replay, arguments, import_v3_weights, train, update


class Tests(unittest.TestCase):
    def test_import_retires_opener_and_starts_attack_permission_neutral(self):
        with TemporaryDirectory() as folder:
            path = Path(folder) / "old.pt"
            source = Network(8, 4)
            dest = Network(8, 4)
            fresh_value_head = deepcopy(dest.value.state_dict())
            torch.save(dict(version=3, counts=dict(step=51), model=source.state_dict()), path)
            original = path.read_bytes()
            self.assertEqual(import_v3_weights(dest, path), 51)
            torch.testing.assert_close(dest.value.state_dict(), fresh_value_head)
            for key, tensor in source.state_dict().items():
                if key.startswith("value."):
                    continue
                expected = tensor.clone()
                if key == "context.0.weight":
                    expected[:, [29, 95]] = 0
                torch.testing.assert_close(dest.state_dict()[key], expected)
            self.assertEqual(original, path.read_bytes())
            with patch("sys.argv", ["train.py", "--run", folder, "--init-from", str(path), "--resume"]):
                with patch("sys.stderr", new_callable=StringIO), self.assertRaises(SystemExit):
                    arguments()
            with patch("sys.argv", ["train.py", "--run", folder, "--cpu", "--resume"]):
                (Path(folder) / "latest.pt").write_bytes(original)
                with self.assertRaisesRegex(ValueError, "Incompatible checkpoint"):
                    train(arguments())

    def test_cli_requires_search_and_continuous_self_play(self):
        for flags in (("--sims", "0"), ("--sims", "-1"), ("--search-every", "12"),
                      ("--eval-every", "5"), ("--eval-seed", "42"), ("--evaluate",)):
            with self.subTest(flags=flags), patch("sys.argv", ["train.py", *flags]):
                with patch("sys.stderr", new_callable=StringIO), self.assertRaises(SystemExit) as exc:
                    arguments()
                self.assertEqual(exc.exception.code, 2)
        with patch("sys.argv", ["train.py", "--sims", "1"]):
            self.assertEqual(arguments().sims, 1)

    def test_resume_uses_latest_learner_for_both_seats_after_each_update(self):
        with TemporaryDirectory() as folder:
            argv = ["train.py", "--run", folder, "--resume", "--cpu", "--threads", "1", "--port", "0",
                    "--actors", "2", "--games", "14", "--batch", "4", "--replay", "16",
                    "--candidates", "4", "--max-side", "8", "--sims", "2", "--log-every", "1"]
            with patch("sys.argv", argv):
                a = arguments()
            torch.manual_seed(55)
            model = Network(a.max_side, a.candidates)
            opt = torch.optim.AdamW(model.parameters(), lr=a.lr)
            old = dict(step=10, updates=2, games=10, moves=240, searched_moves=20, labelled_games=8,
                       nodes=280, plague_games=5, classic_games=5, seat0_wins=5, seat1_wins=4,
                       plague_wins=1, ties=0)
            metrics = dict(best_step=5, best_eval=.8, eval_step=10, eval_kind="head_to_head",
                           eval_rules=GAME_RULES, eval_opponent=5, eval_win=.4)
            log = a.run / "metrics.jsonl"
            history = dict(old, **metrics, game_rules=GAME_RULES, search_every=12)
            log.write_text(json.dumps(history) + "\n")
            stale = a.run / "best.pt"
            stale.write_bytes(b"obsolete file must never be loaded")
            torch.save(dict(version=CHECKPOINT_VERSION, model=model.state_dict(), optimizer=opt.state_dict(),
                            counts=old, metrics=metrics, elapsed=4., config=dict(search_every=12, eval_every=5)),
                       a.run / "latest.pt")

            # Alternate seats on two boards. Both games end on decision two,
            # so the first optimizer update must inform decision three.
            roots = np.zeros((2, row_bytes(a)), np.uint8)
            actions = roots[:, 384:384 + 64*a.candidates].view(np.int16).reshape(2, a.candidates, 32)
            actions[:, :2, 5] = 1
            actions[:, 1, 6] = 1
            roots[:, 384 + 64*a.candidates::12] = 1
            predictions = []
            players = []

            def turn(inference):
                if not players:
                    torch.testing.assert_close(inference.model.state_dict(), model.state_dict())
                players.append(inference.model)
                predictions.append(inference.predict(roots).copy())
                self.assertLessEqual(len(predictions), 4)
                info = np.zeros((2, INFO_SIZE), np.float32)
                info[:, 3:5] = 8
                info[:, 11:13] = [3, 1]
                if len(predictions) % 2:
                    info[:, 0] = [0, 1]
                else:
                    info[:, 0] = [1, 0]
                    info[:, 1] = [1, 2]
                return roots, np.eye(4, dtype=np.float32)[:2], info

            with (patch("train.signal.signal"), patch("train.Arena") as arena,
                  patch("train.update", wraps=update) as learn):
                arena.return_value.__enter__.return_value.turn.side_effect = turn
                train(a)
            self.assertEqual(learn.call_count, 3)
            self.assertTrue(all(player is players[0] for player in players))
            self.assertTrue(all(call.args[0] is players[0] for call in learn.call_args_list))
            np.testing.assert_array_equal(predictions[0], predictions[1])
            for before, after in zip(predictions[1:], predictions[2:]):
                self.assertTrue((np.abs(after - before).max(axis=1) > 1e-6).all())

            past, *rows = [json.loads(line) for line in log.read_text().splitlines()]
            self.assertEqual(past, history)
            self.assertEqual(stale.read_bytes(), b"obsolete file must never be loaded")
            saved = torch.load(a.run / "latest.pt", map_location="cpu", weights_only=True)
            self.assertEqual(saved["version"], CHECKPOINT_VERSION)
            for record in [*rows, saved["metrics"], saved["config"]]:
                self.assertFalse(any(key.startswith(("eval_", "best_")) for key in record))
            for row in rows:
                self.assertEqual(row["training_mode"], "alphazero")
                self.assertEqual(row["search_every"], 1)
                self.assertEqual(row["self_play_step"], row["step"])
                self.assertLessEqual(row["saved_step"], row["step"])
            final = rows[-1]
            self.assertEqual(final["saved_step"], saved["counts"]["step"])
            self.assertEqual(final["replay"], 8)
            for key, delta in (("step", 4), ("updates", 3), ("moves", 8), ("searched_moves", 8),
                               ("games", 4), ("labelled_games", 4), ("seat0_wins", 2), ("seat1_wins", 2),
                               ("plague_games", 0), ("classic_games", 4), ("plague_wins", 0)):
                self.assertEqual(final[key], old[key] + delta)
                self.assertEqual(saved["counts"][key], final[key])

    def test_outcomes_after_rule_change(self):
        with TemporaryDirectory() as folder:
            log = Path(folder) / "metrics.jsonl"
            run = _Run(folder)
            rows = [
                dict(step=10, game_rules=GAME_RULES - 1, plague_games=100, plague_wins=10),
                dict(step=10, game_rules=GAME_RULES, plague_games=100, plague_wins=10),
                dict(step=20, game_rules=GAME_RULES, plague_games=105, plague_wins=14),
            ]
            log.write_text("".join(json.dumps(r) + "\n" for r in rows))
            state = json.loads(run.snapshot())
            self.assertEqual(state["rows"], rows[1:])
            self.assertEqual(state["recent"]["plague_games"], 5)
            self.assertEqual(state["recent"]["plague_wins"], 4)

    def test_dashboard_starts_fresh_window_for_continuous_self_play(self):
        with TemporaryDirectory() as folder:
            log = Path(folder) / "metrics.jsonl"
            run = _Run(folder)
            old = dict(game_rules=GAME_RULES, eval_kind="head_to_head", eval_games=256,
                       eval_step=40, eval_opponent=30, best_step=40)
            current = dict(game_rules=GAME_RULES, training_mode="alphazero", search_every=1)
            rows = [
                dict(old, step=40, search_every=12, moves=800, searched_moves=70),
                dict(old, step=45, search_every=1, training_mode="alphago_zero", moves=900, searched_moves=170),
                dict(current, step=45, moves=900, searched_moves=170),
                dict(current, step=50, moves=1000, searched_moves=270),
            ]
            log.write_text("".join(json.dumps(r) + "\n" for r in rows))
            state = json.loads(run.snapshot())
            self.assertEqual(state["rows"], rows[2:])
            self.assertEqual(state["recent"]["searched_moves"], 100)
            self.assertEqual(state["recent"]["moves"], 100)
            for key in ("series", "challenges", "evaluation"):
                self.assertNotIn(key, state)

    def test_rewards(self):
        a = Namespace(actors=4, candidates=4, max_side=8, replay=128)
        replay = Replay(a)
        info = np.zeros((4, INFO_SIZE))
        roots = np.zeros((4, row_bytes(a)), dtype=np.uint8)
        pi = np.full((4, 4), .25, dtype=np.float32)
        replay.append(roots, pi, info)
        self.assertEqual(replay.count, 0)
        info[:, 0] = 1
        info[:, 1] = [1, 2, 3, 4]
        replay.append(roots, pi, info)
        np.testing.assert_array_equal(replay.y[:8], [
            [1, -1], [-1, 1], [-1, 1], [1, -1], [0, 0], [0, 0], [-2, -2], [-2, -2]])

    @torch.inference_mode()
    def test_plague_predictions_can_reach_below_an_ordinary_loss(self):
        a = Namespace(candidates=4, max_side=8)
        net = Network(a.max_side, a.candidates).eval()
        obs = torch.zeros((2, row_bytes(a)), dtype=torch.uint8)
        obs[:, 384 + 64*a.candidates::12] = 1
        obs[1, :384].view(torch.float32)[0] = 1  # Same board, Plague enabled.
        head = net.value[-2]
        head.weight.zero_()
        for raw, expected in (
                ([-10., 10.], [[-1., 1.], [-2., 1.]]),
                ([0., -10.], [[0., -1.], [0., -2.]])):
            head.bias.copy_(torch.tensor(raw))
            _, values = net(obs)
            torch.testing.assert_close(values, torch.tensor(expected))

    def test_reject_partial_or_invalid_search_batches_atomically(self):
        a = Namespace(actors=2, candidates=4, max_side=8, replay=16)
        replay = Replay(a)
        roots = np.zeros((2, row_bytes(a)), np.uint8)
        info = np.zeros((2, INFO_SIZE), np.float32)
        visits = np.eye(4, dtype=np.float32)[:2]
        replay.append(roots, visits, info)
        info[:, 1] = 1
        with self.assertRaises(ValueError):
            replay.append(roots[:1], visits, info)
        for bad in ([0, 0, 0, 0], [1, -1, 0, 1], [1, np.nan, 0, 0]):
            invalid = visits.copy()
            invalid[1] = bad
            with self.assertRaises(ValueError):
                replay.append(roots, invalid, info)
        self.assertEqual(replay.count, 0)
        self.assertEqual([len(episode) for episode in replay.pending], [1, 1])
        self.assertEqual(replay.append(roots, visits, info), 2)
        self.assertEqual(replay.count, 4)

    def test_full_episode_targets_across_interleaved_games(self):
        a = Namespace(actors=2, candidates=4, max_side=8, replay=16)
        replay = Replay(a)
        targets = np.eye(4, dtype=np.float32)

        def append(ids, moves, seats_and_results):
            roots = np.zeros((2, row_bytes(a)), np.uint8)
            roots[:, 0] = ids
            info = np.zeros((2, INFO_SIZE), np.float32)
            info[:, :2] = seats_and_results
            return replay.append(roots, targets[moves], info)

        self.assertEqual(append([11, 21], [0, 1], [[1, 0], [0, 0]]), 0)
        self.assertEqual(append([12, 22], [2, 3], [[0, 2], [1, 0]]), 1)
        self.assertEqual(replay.count, 2)
        # Actor 0 finishes its next game while actor 1 loses to the Plague.
        self.assertEqual(append([13, 23], [1, 0], [[1, 1], [1, 4]]), 2)
        self.assertEqual(replay.count, 6)
        self.assertFalse(any(replay.pending))
        np.testing.assert_array_equal(replay.x[:6, 0], [11, 12, 13, 21, 22, 23])
        np.testing.assert_array_equal(replay.pi[:6], targets[[0, 2, 1, 1, 3, 0]])
        np.testing.assert_array_equal(replay.y[:6], [
            [1, -1], [-1, 1], [-1, 1], [-2, -2], [-2, -2], [-2, -2]])

    @unittest.skipUnless(torch.cuda.is_available() and torch.cuda.is_bf16_supported(), "BF16 CUDA required")
    def test_cuda_update_matches_eager(self):
        torch.manual_seed(74)
        torch.set_num_threads(1)
        a = Namespace(actors=8, candidates=8, max_side=8, min_side=8, sims=3, threads=2, plague_rate=.5)
        policy = Inference(Network(8, 8), a.actors, row_bytes(a), torch.device("cpu"), False)
        batches = []
        with Arena(a, 117) as arena:
            for reward in ((-2., -2.), (1., -1.), (-1., 1.)):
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
