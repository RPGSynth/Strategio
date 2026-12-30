"""Train one shared policy/value network on real 1v1 Strategio games."""
import argparse
from contextlib import contextmanager
from copy import deepcopy
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import random
import shutil
import signal
import time

import numpy as np
import torch

from arena import Arena, PipelinedArena, WORKER, row_bytes, sample_board
from network import CHECKPOINT_VERSION, Network, Inference
import monitor

# Re-rate champions on the longer automatic deals introduced in 4.6.
EVAL_RULES = 11


def arguments():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--run", type=Path, default=Path(__file__).parent / "runs" / "duels")
    p.add_argument("--games", type=int, default=250000, help="Lifetime game target, 0 to disable")
    p.add_argument("--minutes", type=float, default=120, help="Per-launch limit, 0 to disable. Both limits 0 runs until stopped.")
    p.add_argument("--actors", type=int, default=192, help="Parallel boards in a neural inference batch")
    p.add_argument("--threads", type=int, default=min(12, os.cpu_count() or 1))
    p.add_argument("--sims", type=int, default=12, help="Tree simulations per searched move")
    p.add_argument("--pipeline", action="store_true", help="Overlap inference and search in two half-batches")
    p.add_argument("--search-every", type=int, default=1,
                   help="Average moves per full search. Other moves use the policy alone.")
    p.add_argument("--candidates", type=int, default=24)
    p.add_argument("--batch", type=int, default=512)
    p.add_argument("--replay", type=int, default=65536)
    p.add_argument("--lr", type=float, default=.00065)
    p.add_argument("--min-side", type=int, default=8)
    p.add_argument("--max-side", type=int, default=16)
    p.add_argument("--plague-rate", type=float, default=.5)
    p.add_argument("--seed", type=int, default=3419)
    p.add_argument("--port", type=int, default=8756, help="Local monitor, 0 to disable")
    p.add_argument("--save-every", type=int, default=500, help="Checkpoint every N batches of moves")
    p.add_argument("--eval-every", type=int, default=2000, help="Benchmark raw policy every N batches, 0 to skip")
    p.add_argument("--log-every", type=int, default=50)
    p.add_argument("--cpu", action="store_true")
    p.add_argument("--no-graph", action="store_true")
    p.add_argument("--resume", action="store_true")
    p.add_argument("--eval-seed", type=int, default=922337)
    p.add_argument("--evaluate", action="store_true", help="Evaluate a saved model without updating it")
    a = p.parse_args()
    if not 4 <= a.min_side <= a.max_side <= 64 or (a.plague_rate > 0 and a.max_side < 8):
        p.error("Valid board sides are 4..64. Plague needs a maximum of at least 8.")
    if not 0 <= a.plague_rate <= 1 or a.minutes < 0 or a.eval_every < 0 or not 0 <= a.port <= 65535:
        p.error("Invalid probability, time limit, evaluation frequency or port.")
    if not 4 <= a.candidates <= 256 or not 1 <= a.sims <= 512 or not 1 <= a.actors <= 2048:
        p.error("Use 4..256 candidates, 1..512 simulations and 1..2048 actors.")
    if a.pipeline and a.actors % 2:
        p.error("Pipelined simulation needs an even actor count.")
    if not 1 <= a.search_every <= 12 or a.games < 0:
        p.error("Use a search interval of 1..12 and a nonnegative game target.")
    if min(a.threads, a.batch, a.save_every, a.log_every, a.lr) <= 0 or a.batch > a.replay:
        p.error("Positive sizes and a replay at least as large as the batch are required.")
    if a.actors * row_bytes(a) >= 2**31:
        p.error("Batch is too large for shared memory.")
    a.run = a.run.resolve()
    return a


class Replay:
    """Hold each episode until its terminal rewards are known, then insert whole trajectories."""
    def __init__(self, a):
        self.x = np.empty((a.replay, row_bytes(a)), np.uint8)
        self.pi = np.empty((a.replay, a.candidates), np.float32)
        self.y = np.empty((a.replay, 2), np.float32)
        self.pending = [[] for _ in range(a.actors)]
        self.pos = self.count = 0

    def append(self, roots, visits, info, fast=False):
        # A policy-only move provides a real outcome, never a search target.
        # Both views point at private batch copies, not the shared simulator rows.
        if not fast:
            for i, episode in enumerate(self.pending):
                episode.append((roots[i], visits[i], int(info[i, 0])))
        labelled = 0
        for i in np.flatnonzero(info[:, 1]):
            episode = self.pending[i]
            labelled += bool(episode)
            result = int(info[i, 1])
            # 1/2 = seat 0/1 wins, 3 = shared human victory, 4 = Plague.
            payoff = (None, (1, -1), (-1, 1), (0, 0), (-1, -1))[result]
            for x, pi, seat in episode:
                self.x[self.pos] = x
                self.pi[self.pos] = pi
                self.y[self.pos] = payoff if seat == 0 else payoff[::-1]
                self.pos = (self.pos + 1) % len(self.x)
            self.count = min(len(self.x), self.count + len(episode))
            episode.clear()
        return labelled

    def sample(self, size, device):
        idx = np.random.randint(self.count, size=size)
        return tuple(torch.from_numpy(buf[idx]).to(device) for buf in (self.x, self.pi, self.y))


def backward(model, opt, samples, use_gpu):
    x, pi, y = samples
    opt.zero_grad(set_to_none=True)
    with torch.autocast(device_type=x.device.type, dtype=torch.bfloat16, enabled=use_gpu):
        logits, values = model(x)
    logp = logits.log_softmax(1)
    policy_loss = -(pi * logp).sum(1).mean()
    value_loss = (values - y).square().mean()
    entropy = -(logp.exp() * logp).sum(1).mean()
    loss = policy_loss + value_loss - .015 * entropy
    loss.backward()
    norm = torch.nn.utils.clip_grad_norm_(model.parameters(), 2.0)
    return torch.stack((policy_loss, value_loss, entropy, norm)).detach()


def apply_gradients(opt, stats):
    values = stats.cpu().tolist()
    if not np.isfinite(values).all():
        raise RuntimeError("Nonfinite loss or gradient. Refusing optimizer step.")
    opt.step()
    return values[:3]


def update(model, opt, samples, use_gpu):
    return apply_gradients(opt, backward(model, opt, samples, use_gpu))


class CudaUpdate:
    """Capture only the differentiable work. Check gradients before every AdamW step."""
    def __init__(self, model, opt, samples):
        self.opt = opt
        self.inputs = tuple(t.clone() for t in samples)
        stream = torch.cuda.Stream()
        stream.wait_stream(torch.cuda.current_stream())
        with torch.cuda.stream(stream):
            for _ in range(3):
                backward(model, opt, self.inputs, True)
        torch.cuda.current_stream().wait_stream(stream)
        self.graph = torch.cuda.CUDAGraph()
        # zero_grad(set_to_none=True) during capture makes autograd write
        # fresh gradients into fixed storage on every replay.
        with torch.cuda.graph(self.graph):
            self.stats = backward(model, opt, self.inputs, True)

    def __call__(self, samples):
        for dst, src in zip(self.inputs, samples):
            dst.copy_(src, non_blocking=True)
        self.graph.replay()
        return apply_gradients(self.opt, self.stats)


def search_schedule(interval, seed):
    """Jitter the search interval so the same seats and move numbers aren't always sampled."""
    rng = random.Random(seed)
    while True:
        yield True
        if interval > 1:
            gap = interval + rng.randrange(-1, 2)
            for _ in range(gap - 1):
                yield False


def benchmark(a, inference):
    """Fixed held-out deal pairs, policy-only vs random construction, one game per seat."""
    fixed = argparse.Namespace(**vars(a))
    fixed.actors = min(256, a.actors - a.actors % 2)
    if fixed.actors < 2:
        return {}
    # Use the same padding/inference shape in the benchmark. Each pair starts
    # from the same deal, board, opening seat and Plague setting.
    first = np.zeros(fixed.actors, dtype=np.int32)
    enabled = np.zeros(fixed.actors, dtype=bool)
    batch = len(inference.inputs)
    pad = np.zeros((batch, row_bytes(a)), dtype=np.uint8)

    class Padded:
        def predict(self, obs):
            if len(obs) == batch:
                return inference.predict(obs)
            parts = []
            for start in range(0, len(obs), batch):
                part = obs[start:start+batch]
                pad[:len(part)] = part
                parts.append(inference.predict(pad)[:len(part)])
            return np.concatenate(parts)

    with Arena(fixed, a.eval_seed, evaluation=True) as boards:
        while not first.all():
            _, _, info = boards.turn(Padded())
            index = first == 0
            first[index] = info[index, 1]
            enabled[index] = info[index, 2]
    credit = (first == 1 + np.arange(len(first)) % 2).astype(float) + .5 * (first == 3)
    result = dict(eval_rules=EVAL_RULES, eval_win=float(credit.mean()), eval_games=len(first),
                  eval_plague_losses=int((first == 4).sum()))
    for name, mask in (("plague", enabled), ("classic", ~enabled)):
        if mask.any():
            result["eval_" + name] = float(credit[mask].mean())
    return result


@contextmanager
def lock_run(path):
    # A process-bound lock is released even after a hard interruption.
    with path.open("a+b") as f:
        f.seek(0)
        try:
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(f.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(f, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as exc:
            raise RuntimeError("Training is already using this run directory.") from exc
        yield


def replace(src, dest):
    for attempt in range(6):
        try:
            os.replace(src, dest)
            return
        except PermissionError:
            if attempt == 5:
                raise
            time.sleep(.025)


def resume_champion(a, inference, metrics):
    """Keep the incumbent, but compare both policies under the current game rules."""
    path = a.run / "best.pt"
    if not path.is_file() or a.actors < 2:
        return
    incumbent = torch.load(path, map_location="cpu", weights_only=True)
    if incumbent["version"] != CHECKPOINT_VERSION:
        raise ValueError("Incompatible champion checkpoint")
    step = incumbent["counts"]["step"]
    scores = incumbent["metrics"]
    if scores.get("eval_rules") != EVAL_RULES:
        # Never swap parameters underneath the optimizer or captured CUDA graph.
        model = deepcopy(inference.model)
        model.load_state_dict(incumbent["model"])
        net = Inference(model, a.actors, row_bytes(a), inference.device, graph=False)
        result = benchmark(a, net)
        scores.update(result, eval_step=step, best_step=step, best_eval=result["eval_win"])
        tmp = path.with_suffix(".tmp")
        torch.save(incumbent, tmp)
        replace(tmp, path)
        print(f"Re-rated champion at step {step}: {scores['eval_win']:.2%}", flush=True)
    # The best file may already be migrated if interrupted before the next save.
    if metrics.get("eval_rules") != EVAL_RULES:
        for key in list(metrics):
            if key.startswith("eval_"):
                del metrics[key]
    metrics.update(best_step=step, best_eval=scores["eval_win"])


def train(a):
    device = torch.device("cuda" if torch.cuda.is_available() and not a.cpu else "cpu")
    gpu = device.type == "cuda"
    label = torch.cuda.get_device_name() if gpu else "CPU"
    torch.set_num_threads(1 if gpu else min(6, a.threads))
    torch.manual_seed(a.seed)
    np.random.seed(a.seed)
    model = Network(a.max_side, a.candidates).to(device, memory_format=torch.channels_last)
    opt = torch.optim.AdamW(model.parameters(), lr=a.lr, weight_decay=.0001, fused=gpu)
    checkpoint = a.run / "latest.pt"
    log = a.run / "metrics.jsonl"
    stop = a.run / "STOP"
    keys = ("step", "updates", "games", "moves", "nodes", "plague_games", "classic_games",
            "plague_wins", "seat0_wins", "seat1_wins", "ties")
    counts = dict.fromkeys(keys, 0)
    prior_time = 0
    metrics = {}
    if a.resume or a.evaluate:
        saved = torch.load(checkpoint, map_location="cpu", weights_only=True)
        if saved["version"] != CHECKPOINT_VERSION:
            raise ValueError("This checkpoint is incompatible with the current tactics. Use a new --run directory.")
        model.load_state_dict(saved["model"])
        if not a.evaluate:
            opt.load_state_dict(saved["optimizer"])
            for group in opt.param_groups:
                group.update(lr=a.lr, fused=gpu)
        counts = saved["counts"].copy()
        prior_time = saved["elapsed"]
        metrics = saved["metrics"]
        del saved
        # A resumed run starts fresh games and refills its replay from the current policy.
        np.random.seed((a.seed + counts["step"]) % 2**32)
    elif log.exists() or checkpoint.exists():
        raise FileExistsError("Use --resume or give --run a new directory.")
    print(f"{label} | {sum(p.numel() for p in model.parameters()):,} parameters | {a.run}", flush=True)
    use_graph = not a.no_graph and gpu
    inference = Inference(model, a.actors // (2 if a.pipeline else 1), row_bytes(a), device, use_graph)
    captured_update = None
    if a.evaluate:
        print(json.dumps(benchmark(a, inference)))
        return
    if a.games and counts["games"] >= a.games:
        print("Game target already reached. Increase --games to continue.")
        return
    stop.unlink(missing_ok=True)
    interrupted = False

    def interrupt(*_):
        nonlocal interrupted
        interrupted = True

    signal.signal(signal.SIGINT, interrupt)
    signal.signal(signal.SIGTERM, interrupt)
    params = {k: v for k, v in vars(a).items() if k != "run"}
    (a.run / "config.json").write_text(json.dumps(params, indent=2), encoding="utf-8")
    (a.run / "pid").write_text(str(os.getpid()))
    server = None
    if a.port:
        try:
            server = monitor.start(a.run, a.port)
            print(f"Monitor http://127.0.0.1:{server.server_address[1]}/", flush=True)
        except OSError as e:
            print(f"Monitor unavailable ({e}). Continuing with metrics.jsonl.", flush=True)
    # Older checkpoints searched every move.
    counts.setdefault("searched_moves", counts["moves"])
    counts.setdefault("labelled_games", counts["games"])
    start = mark = time.perf_counter()
    last = counts.copy()
    last_save = start
    last_frame = 0
    replay = Replay(a)

    def save():
        nonlocal last_save
        tmp = checkpoint.with_suffix(".tmp")
        torch.save(dict(version=CHECKPOINT_VERSION, model=model.state_dict(), optimizer=opt.state_dict(),
                        counts=counts, metrics=metrics, elapsed=prior_time+time.perf_counter()-start,
                        config=params), tmp)
        replace(tmp, checkpoint)
        last_save = time.perf_counter()

    def evaluate():
        result = benchmark(a, inference)
        if not result:
            return
        metrics.update(result)
        metrics["eval_step"] = counts["step"]
        if (counts["updates"] > 0 and counts["step"] > metrics.get("best_step", -1)
                and metrics["eval_win"] > metrics.get("best_eval", -1)):
            metrics["best_eval"] = metrics["eval_win"]
            metrics["best_step"] = counts["step"]
            save()
            tmp = a.run / "best.tmp"
            shutil.copyfile(checkpoint, tmp)
            replace(tmp, a.run / "best.pt")

    def record(status):
        nonlocal mark, last
        now = time.perf_counter()
        rates = {k + "_s": round((counts[k] - last[k]) / max(.001, now - mark), 2)
                 for k in ("games", "moves", "nodes", "searched_moves", "updates")}
        row = dict(**counts, **metrics, **rates, game_rules=EVAL_RULES, status=status, actors=a.actors, sims=a.sims,
                   search_every=a.search_every, pipeline=a.pipeline,
                   device=label, elapsed=round(now-start+prior_time, 2),
                   utc=datetime.now(timezone.utc).isoformat(), replay=replay.count)
        with log.open("a", encoding="utf-8") as f:
            print(json.dumps(row, allow_nan=False), file=f)
        print(f"{status} step {row['step']} | {row['games']:,} games | {row['moves_s']:,.0f} moves/s "
              f"| {row['nodes_s']:,.0f} nodes/s | updates {row['updates']:,} "
              f"| eval {row.get('eval_win', '-')}", flush=True)
        mark, last = now, counts.copy()

    seed = random.Random((a.seed << 32) + counts["step"]).randrange(2**30)
    schedule = search_schedule(a.search_every, seed ^ 0x4F27D)
    simulator = PipelinedArena if a.pipeline else Arena
    try:
        if a.eval_every:
            if a.resume:
                resume_champion(a, inference, metrics)
            else:
                evaluate()
        record("running")
        with simulator(a, seed) as boards:
            force_search = False
            while True:
                search = next(schedule) or force_search
                roots, pi, info = boards.turn(inference, fast=not search)
                force_search = not search and info[:, 13].any()
                if search and not np.allclose(pi.sum(1), 1.0):
                    raise RuntimeError("Bad visit distribution")
                labelled = replay.append(roots, pi, info, fast=not search)
                done = info[:, 1].astype(int)
                endings = np.bincount(done, minlength=5)
                completed = a.actors - int(endings[0])
                if labelled != completed:
                    raise RuntimeError("Completed game without a search target")
                counts["step"] += 1
                counts["games"] += completed
                counts["labelled_games"] += labelled
                counts["moves"] += a.actors
                if search:
                    counts["searched_moves"] += a.actors
                    metrics["search_depth"] = float(info[:, 12].mean())
                counts["nodes"] += int(info[:, 11].sum())
                counts["plague_games"] += int(info[done > 0, 2].sum())
                counts["classic_games"] = counts["games"] - counts["plague_games"]
                for i, key in enumerate(("seat0_wins", "seat1_wins", "ties", "plague_wins"), 1):
                    counts[key] += int(endings[i])
                step = counts["step"]
                if search and replay.count >= a.batch:
                    samples = replay.sample(a.batch, device)
                    if use_graph:
                        if captured_update is None:
                            captured_update = CudaUpdate(model, opt, samples)
                        losses = captured_update(samples)
                    else:
                        losses = update(model, opt, samples, gpu)
                    metrics.update(zip(("policy_loss", "value_loss", "entropy"), losses))
                    counts["updates"] += 1
                now = time.perf_counter()
                if now - last_frame > 1:
                    sample = sample_board(roots[0], info[0], a)
                    tmp = a.run / "live.tmp"
                    tmp.write_text(json.dumps(sample))
                    try:
                        replace(tmp, a.run / "live.json")
                    except PermissionError:
                        pass
                    last_frame = now
                if interrupted or stop.exists():
                    status = "stopped"
                    break
                if (a.games and counts["games"] >= a.games) or (a.minutes and now-start >= a.minutes*60):
                    status = "complete"
                    break
                if a.eval_every and step % a.eval_every == 0:
                    evaluate()
                if step % a.save_every == 0 or now-last_save >= 90 or (search and counts["updates"] == 1):
                    save()
                if step % a.log_every == 0 or now-mark >= 5:
                    record("running")
        if a.eval_every and status == "complete":
            evaluate()
        save()
        record(status)
    finally:
        if server:
            server.shutdown()
            server.server_close()
        (a.run / "pid").unlink(missing_ok=True)


if __name__ == "__main__":
    args = arguments()
    if not WORKER.is_file():
        raise FileNotFoundError("Run dotnet build -c Release Training first.")
    args.run.mkdir(parents=True, exist_ok=True)
    with lock_run(args.run / "trainer.lock"):
        train(args)
