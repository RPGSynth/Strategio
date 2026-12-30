"""Shared memory bridge to one or two .NET game/search processes."""
from contextlib import ExitStack
from copy import copy
import mmap
import subprocess
import tempfile
from pathlib import Path

import numpy as np

WORKER = Path(__file__).parent / "bin" / "Release" / "net8.0" / "SelfPlay.dll"
INFO_SIZE = 14  # Actor.InfoSize, including the next-move search request.


def row_bytes(args):
    return 384 + 64 * args.candidates + 12 * args.max_side ** 2


def _turn(workers, inference, fast):
    """Alternate predictions, handing each worker back its buffer immediately."""
    first = workers[0]
    n, k = first.batch, first.k
    batch = n * len(workers)
    # Fast turns train no policy target. Only the live display needs a root.
    roots = np.empty((1 if fast else batch, first.size), np.uint8)
    for step in range(1 if fast else first.sims + 1):
        for i, worker in enumerate(workers):
            worker.expect(b'S' if step else b'D' if worker.evaluation else b'R')
            if not step:
                # Skips and repeated turns make the actual seat essential.
                # A root's evaluator stays fixed throughout its entire tree.
                if worker.evaluation:
                    inference.set_roots(worker.out[:, k].copy())
                if not fast:
                    roots[i*n:(i+1)*n] = worker.obs
                elif not i:
                    roots[:] = worker.obs[:1]
            worker.out[:, :k+2] = inference.predict(worker.obs)
            # While we serve the other half, this process searches its next leaf.
            worker.child.stdin.write(b'F' if fast else b'.')

    pi = np.zeros((batch, k), np.float32) if fast else np.empty((batch, k), np.float32)
    info = np.empty((batch, INFO_SIZE), np.float32)
    for i, worker in enumerate(workers):
        worker.expect(b'T')
        rows = slice(i*n, (i+1)*n)
        if not fast:
            pi[rows] = worker.out[:, :k]
        info[rows] = worker.out[:, k:]
        worker.child.stdin.write(b'.')
    return roots, pi, info


class Arena:
    def __init__(self, args, seed, evaluation=False):
        self.batch = args.actors
        self.k = args.candidates
        self.evaluation = evaluation
        self.sims = args.sims
        self.size = row_bytes(args)
        length = self.batch * (self.size + (self.k + INFO_SIZE) * 4)
        self.temp = tempfile.TemporaryDirectory(prefix="strategio-")
        path = Path(self.temp.name) / "boards.bin"
        with path.open("w+b") as f:
            f.truncate(length)
            self.memory = mmap.mmap(f.fileno(), length)
        self.obs = np.ndarray((self.batch, self.size), np.uint8, buffer=self.memory)
        self.out = np.ndarray((self.batch, self.k + INFO_SIZE), np.float32, buffer=self.memory,
                              offset=self.batch * self.size)
        command = ["dotnet", str(WORKER), str(path), self.batch, args.min_side, args.max_side,
                   self.k, self.sims, seed, args.threads, args.plague_rate, "duel" if evaluation else "play"]
        if getattr(args, "square_only", False):
            command.append("--square-only")
        self.child = subprocess.Popen(list(map(str, command)), stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                      bufsize=0, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

    def expect(self, stage):
        got = self.child.stdout.read(1)
        if got != stage:
            raise RuntimeError(f"Simulator expected {stage!r}, got {got!r}, status {self.child.poll()}")

    def turn(self, inference, fast=False):
        return _turn((self,), inference, fast)

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.child.stdin.close()
        try:
            self.child.wait(timeout=10)
        except subprocess.TimeoutExpired:
            self.child.kill()
            self.child.wait()
        self.child.stdout.close()
        del self.obs, self.out
        self.memory.close()
        self.temp.cleanup()


class PipelinedArena:
    """Two equal self-play batches with a single synchronous half-batch predictor."""
    def __init__(self, args, seed):
        if args.actors < 2 or args.actors % 2:
            raise ValueError("Pipelined self-play needs a positive even number of actors.")
        half = copy(args)
        half.actors //= 2
        # Match Program.cs's unchecked(seed + 65537 * i), including Int32 wrap.
        second = (int(seed) + 65537 * half.actors + 2**31) % 2**32 - 2**31
        with ExitStack() as stack:
            self._workers = tuple(stack.enter_context(Arena(half, s)) for s in (seed, second))
            self._stack = stack.pop_all()

    def turn(self, inference, fast=False):
        return _turn(self._workers, inference, fast)

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        return self._stack.__exit__(*exc)


def sample_board(raw, info, args):
    seat, _, enabled, w, h, turn, total = map(int, info[:7])
    tiles = raw[384 + 64*args.candidates:].reshape(args.max_side, args.max_side, 12)[:h, :w]
    board = np.full((h, w), -1, np.int8)
    board[tiles[:, :, 1] > 0] = seat
    board[tiles[:, :, 2] > 0] = 1-seat
    board[tiles[:, :, 3] > 0] = -2
    return dict(width=w, height=h, seat=seat, plague=bool(enabled), turn=turn, total=total,
                scores=info[7:9].tolist(), black=int((board == -2).sum()), plagueScore=float(info[9]), board=board.ravel().tolist())
