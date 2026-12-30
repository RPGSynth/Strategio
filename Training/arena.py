"""Single-producer shared memory bridge to the .NET game/search process."""
import mmap
import subprocess
import tempfile
from pathlib import Path

import numpy as np

WORKER = Path(__file__).parent / "bin" / "Release" / "net8.0" / "SelfPlay.dll"


def row_bytes(args):
    return 384 + 64 * args.candidates + 12 * args.max_side ** 2


class Arena:
    def __init__(self, args, seed, evaluation=False):
        self.batch = args.actors
        self.k = args.candidates
        self.sims = 0 if evaluation else args.sims
        self.size = row_bytes(args)
        length = self.batch * (self.size + (self.k + 13) * 4)
        self.temp = tempfile.TemporaryDirectory(prefix="strategio-")
        path = Path(self.temp.name) / "boards.bin"
        with path.open("w+b") as f:
            f.truncate(length)
            self.memory = mmap.mmap(f.fileno(), length)
        self.obs = np.ndarray((self.batch, self.size), np.uint8, buffer=self.memory)
        self.out = np.ndarray((self.batch, self.k + 13), np.float32, buffer=self.memory,
                              offset=self.batch * self.size)
        command = ["dotnet", str(WORKER), str(path), self.batch, args.min_side, args.max_side,
                   self.k, self.sims, seed, args.threads, args.plague_rate, "eval" if evaluation else "play"]
        self.child = subprocess.Popen(list(map(str, command)), stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                      bufsize=0, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

    def expect(self, stage):
        got = self.child.stdout.read(1)
        if got != stage:
            raise RuntimeError(f"Simulator expected {stage!r}, got {got!r}, status {self.child.poll()}")

    def turn(self, inference):
        for i in range(self.sims + 1):
            self.expect(b'S' if i else b'R')
            if not i:
                roots = self.obs.copy()
            self.out[:, :self.k+2] = inference.predict(self.obs)
            self.child.stdin.write(b'.')
        self.expect(b'T')
        pi, data = self.out[:, :self.k].copy(), self.out[:, self.k:].copy()
        self.child.stdin.write(b'.')
        return roots, pi, data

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


def sample_board(raw, info, args):
    seat, _, enabled, w, h, turn, total = map(int, info[:7])
    tiles = raw[384 + 64*args.candidates:].reshape(args.max_side, args.max_side, 12)[:h, :w]
    board = np.full((h, w), -1, np.int8)
    board[tiles[:, :, 1] > 0] = seat
    board[tiles[:, :, 2] > 0] = 1-seat
    board[tiles[:, :, 3] > 0] = -2
    return dict(width=w, height=h, seat=seat, plague=bool(enabled), turn=turn, total=total,
                scores=info[7:9].tolist(), black=int((board == -2).sum()), plagueScore=float(info[9]), board=board.ravel().tolist())
