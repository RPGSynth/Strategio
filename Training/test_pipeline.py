"""CPU-only checks for the self-play bridge. Uses the existing Release worker."""
from argparse import Namespace
import unittest
from unittest.mock import MagicMock, patch

import numpy as np

from arena import Arena, PipelinedArena, row_bytes


def settings(actors):
    return Namespace(actors=actors, candidates=12, sims=3, threads=2, min_side=4, max_side=10, plague_rate=.5)


class Predictions:
    """A deterministic function of each row, independent of batch size."""
    def __init__(self, args):
        self.k = args.candidates
        self.calls = []

    def predict(self, obs):
        self.calls.append(obs.copy())
        actions = obs[:, 384:384 + self.k * 64].view(np.int16).reshape(len(obs), self.k, 32)
        out = np.empty((len(obs), self.k + 2), np.float32)
        weights = actions[:, :, 5] * (1 + actions[:, :, 10])
        out[:, :self.k] = weights / weights.sum(1, keepdims=True)
        margin = np.tanh(obs[:, :384].view(np.float32)[:, 24])
        out[:, self.k] = margin
        out[:, self.k + 1] = -margin
        return out


class PipelineTests(unittest.TestCase):
    def test_square_range_in_training_and_championship(self):
        args = settings(256)
        args.min_side, args.max_side, args.square_only = 16, 30, True
        args.sims = 1
        for evaluation in (False, True):
            with self.subTest(evaluation=evaluation):
                net = Predictions(args)
                net.set_roots = MagicMock()
                worker = Arena(args, 721, evaluation=True) if evaluation else PipelinedArena(args, 721)
                with worker:
                    roots, _, info = worker.turn(net)
                side = info[:, 3].astype(int)
                np.testing.assert_array_equal(side, info[:, 4])
                self.assertEqual(set(side), set(range(16, 31)))
                cells = roots[:, 384 + 64 * args.candidates:].reshape(args.actors, 30, 30, 12)
                np.testing.assert_array_equal(cells[:, :, :, 0].sum((1, 2)), side ** 2)
                np.testing.assert_array_equal(info[:, 6], 2 * (side ** 2 // np.where(info[:, 2], 8, 6)))
                if evaluation:
                    np.testing.assert_array_equal(roots[::2], roots[1::2])
                    self.assertEqual(info[:, 2].sum(), args.actors // 2)

    def test_short_games_request_search_before_finishing(self):
        args = settings(32)
        args.max_side = 8
        predictor = Predictions(args)
        labelled = np.zeros(args.actors, bool)
        required = False
        requested = finished = 0
        with PipelinedArena(args, 721) as arena:
            for step in range(120):
                predictor.calls.clear()
                search = step % 13 == 0 or required
                _, _, info = arena.turn(predictor, fast=not search)
                if search:
                    labelled[:] = True
                done = info[:, 1] > 0
                self.assertTrue(labelled[done].all())
                finished += done.sum()
                labelled[done] = False
                required = info[:, 13].any()
                requested += int(required)
        self.assertGreater(finished, 200)
        self.assertGreater(requested, 0)

    def test_same_observations_and_results(self):
        # The second half of the larger batch crosses the signed seed boundary.
        for actors, seed, mixed in ((2, 3419, False), (10, 2**31 - 32769, True)):
            with self.subTest(actors=actors, mixed=mixed):
                args = settings(actors)
                full, half = Predictions(args), Predictions(args)
                completed = np.zeros(actors, bool)
                with Arena(args, seed) as single, PipelinedArena(args, seed) as pipeline:
                    self.assertEqual(args.actors, actors)
                    for turn in range(36):
                        full.calls.clear()
                        half.calls.clear()
                        fast = mixed and turn % 3 != 0
                        expected = single.turn(full, fast=fast)
                        actual = pipeline.turn(half, fast=fast)
                        if turn == 0:
                            first = actual
                            snapshot = tuple(a.copy() for a in actual)
                        for a, b in zip(expected, actual):
                            self.assertTrue(b.flags.c_contiguous)
                            np.testing.assert_array_equal(a, b)
                        self.assertEqual(len(half.calls), 2 if fast else 2 * (1 + args.sims))
                        if fast:
                            np.testing.assert_array_equal(actual[0], full.calls[0][:1])
                            self.assertFalse(actual[1].any())
                            self.assertTrue((actual[2][:, 11] == 1).all())
                            self.assertTrue((actual[2][:, 12] == 0).all())
                        else:
                            np.testing.assert_array_equal(actual[0], full.calls[0])
                            np.testing.assert_allclose(actual[1].sum(1), 1)
                        for j, all_rows in enumerate(full.calls):
                            left, right = half.calls[2*j:2*j+2]
                            np.testing.assert_array_equal(left, all_rows[:actors//2])
                            np.testing.assert_array_equal(right, all_rows[actors//2:])
                        completed |= actual[2][:, 1] != 0
                self.assertTrue(completed.all())
                for saved, original in zip(first, snapshot):
                    np.testing.assert_array_equal(saved, original)

    def test_fast_turn_then_search(self):
        # An F response to R jumps straight to T. Exercise the exact interleaving
        # with scripted pipes so this test also works against older binaries.
        args = settings(6)
        for cls, lanes in ((Arena, 1), (PipelinedArena, 2)):
            with self.subTest(arena=cls.__name__):
                events = []
                processes = []

                def start(*args, **kwargs):
                    lane = len(processes)
                    process = MagicMock()
                    processes.append(process)
                    process.stdout.read.side_effect = [b'R', b'T', b'R', b'S', b'S', b'S', b'T']
                    process.stdin.write.side_effect = lambda msg: events.append((lane, msg))
                    return process

                net = MagicMock()
                net.predict.return_value = np.ones((args.actors // lanes, args.candidates + 2), np.float32)
                with patch("arena.subprocess.Popen", side_effect=start), cls(args, 17) as boards:
                    roots, pi, info = boards.turn(net, fast=True)
                    self.assertEqual(roots.shape, (1, row_bytes(args)))
                    self.assertEqual(pi.shape, (args.actors, args.candidates))
                    self.assertFalse(pi.any())
                    self.assertEqual(info.shape, (args.actors, 14))
                    self.assertEqual(net.predict.call_count, lanes)
                    self.assertEqual(boards.turn(net)[0].shape, (args.actors, row_bytes(args)))
                    self.assertEqual(net.predict.call_count, lanes * (args.sims + 2))
                commands = [b'F', b'.'] + [b'.'] * (args.sims + 2)
                self.assertEqual(events, [(lane, msg) for msg in commands for lane in range(lanes)])
                for child in processes:
                    child.stdin.close.assert_called_once()
                    child.wait.assert_called_once()

    def test_invalid_batch(self):
        with patch("arena.Arena") as start:
            for count in (0, 1, 3):
                with self.assertRaises(ValueError):
                    PipelinedArena(settings(count), 1)
            start.assert_not_called()

    def test_partial_startup_closes_first_worker(self):
        first = MagicMock()
        with patch("arena.Arena", side_effect=[first, OSError("second process failed")]):
            with self.assertRaisesRegex(OSError, "second process"):
                PipelinedArena(settings(2), 1)
        first.__exit__.assert_called_once()


if __name__ == "__main__":
    unittest.main()
