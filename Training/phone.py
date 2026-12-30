"""Temporary, key-protected 1v1 dashboard. Only the game protocol is exposed."""
import argparse
import base64
import collections
import io
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import threading
import time

import torch
from waitress import create_server

from network import CHECKPOINT_VERSION, Network

HERE = Path(__file__).resolve().parent
ENGINE = HERE / "PhoneEngine/bin/Release/net8.0/PhoneEngine.dll"
HIDDEN = getattr(subprocess, "CREATE_NO_WINDOW", 0)
STATIC = {"/": ("index.html", "text/html"), "/style.css": ("style.css", "text/css"),
          "/board.js": ("board.js", "text/javascript"), "/app.js": ("app.js", "text/javascript")}
CANDIDATES = 24
SIMULATIONS = 16
# All games use the training network's padded stride, including smaller duels.
SIDE = 30
# Cloudflared can add a numbered zone between the random name and the domain.
QUICK_TUNNEL = re.compile(r"https://[a-z0-9-]+(?:\.z[0-9]+)?\.trycloudflare\.com(?=\s|$)")


class Problem(Exception):
    pass


class Champion:
    def __init__(self, path):
        self.path = path
        self.model = self.meta = None
        self.refresh()

    def refresh(self):
        # The trainer publishes by replacement. Take a quick byte snapshot to
        # avoid holding its file open during deserialization on Windows.
        data = torch.load(io.BytesIO(self.path.read_bytes()), map_location="cpu", weights_only=True)
        if data["version"] != CHECKPOINT_VERSION:
            raise ValueError("Incompatible checkpoint")
        model = Network(SIDE, CANDIDATES)
        model.load_state_dict(data["model"])
        if not all(torch.isfinite(t).all().item() for t in model.parameters()):
            raise ValueError("Nonfinite weights")
        meta = dict(step=data["counts"]["step"], games=data["counts"]["games"],
                    credit=data["metrics"].get("eval_win"), trials=data["metrics"].get("eval_games"))
        if self.meta and meta["step"] < self.meta["step"]:
            raise ValueError("Checkpoint is older than the active champion")
        self.model, self.meta = model.eval(), meta

    @torch.inference_mode()
    def predict(self, observation):
        raw = torch.frombuffer(bytearray(base64.b64decode(observation)), dtype=torch.uint8)
        logits, values = self.model(raw.unsqueeze(0))
        return torch.cat((logits[0].softmax(0), values[0])).tolist()


class Game:
    def __init__(self, simulations=SIMULATIONS):
        self.simulations = simulations
        self.child = subprocess.Popen(["dotnet", str(ENGINE)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                      text=True, encoding="utf-8", creationflags=HIDDEN)
        self.revision = secrets.token_hex(10)
        self.state = None

    def close(self):
        self.child.stdin.close()
        try:
            self.child.wait(timeout=2)
        except subprocess.TimeoutExpired:
            self.child.kill()
            self.child.wait()
        self.child.stdout.close()

    def send(self, **args):
        self.child.stdin.write(json.dumps(args) + "\n")
        self.child.stdin.flush()
        result = json.loads(self.child.stdout.readline())
        if "error" in result:
            raise Problem(result["error"])
        return result

    def choose(self, policy):
        response = self.send(op="observe", simulations=self.simulations)
        while "observation" in response:
            prediction = policy.predict(response["observation"])
            if not self.simulations:
                return max(range(CANDIDATES), key=prediction.__getitem__)
            response = self.send(op="search", prediction=prediction)
        return response["index"]

    def act(self, policy, command):
        if command["op"] == "next":
            if not self.state.get("watch") or self.state["finished"]:
                raise Problem("Start an AI match first.")
            index = self.choose(policy)
            command = dict(op="choose", index=index)
        self.state = self.send(**command)
        self.revision = secrets.token_hex(10)
        skipped = list((self.state["lastMove"] or {}).get("skipped", []))
        moves = []
        while (not self.state.get("watch") and not self.state["finished"]
               and not self.state["scouting"] and self.state["seat"] == 1):
            index = self.choose(policy)
            self.state = self.send(op="choose", index=index)
            moves.append(self.state["lastMove"])
            skipped.extend(self.state["lastMove"]["skipped"])
        self.state["replies"] = moves
        self.state["skipped"] = skipped
        self.state["policyStep"] = policy.meta["step"]


def number(data, key, low, high):
    value = data.get(key)
    if type(value) is not int or not low <= value <= high:
        raise Problem("Choose a valid " + key + ".")
    return value


class Table:
    def __init__(self, run, key):
        self.run = run
        self.key = key
        self.lock = threading.Lock()
        self.games = collections.OrderedDict()
        self.policy = Champion(run / "best.pt")

    def training(self):
        try:
            with (self.run / "metrics.jsonl").open("rb") as f:
                f.seek(max(0, os.fstat(f.fileno()).st_size - 8192))
                rows = f.read().splitlines()
            for row in reversed(rows[-2:]):
                try:
                    src = json.loads(row)
                    return {k: src.get(k) for k in ("games", "plague_games", "classic_games", "best_step",
                                                   "status", "utc", "moves_s", "games_s")}
                except ValueError:
                    pass
        except OSError:
            pass
        return {}

    def handle(self, data):
        client, op = data.get("client"), data.get("op")
        if not isinstance(client, str) or not re.fullmatch("[a-f0-9]{32}", client):
            raise Problem("Please reopen the game link.")
        with self.lock:
            game = self.games.get(client)
            if game:
                self.games.move_to_end(client)
            if op == "summary":
                return dict(policy=self.policy.meta, training=self.training())
            if op == "refresh":
                try:
                    self.policy.refresh()
                except Exception:
                    raise Problem("Best model unavailable. Your current opponent is still loaded.")
            elif op == "start":
                width = number(data, "width", 8, SIDE)
                height = number(data, "height", 8, SIDE)
                if type(data.get("plague")) is not bool:
                    raise Problem("Choose a Plague setting.")
                watch = data.get("watch", False)
                if type(watch) is not bool:
                    raise Problem("Choose a valid game mode.")
                if game and game.revision != data.get("revision"):
                    raise Problem("The board changed. Sync the game before starting a new one.")
                # Build a replacement first so an unsuccessful start preserves the current duel.
                self.policy.refresh()
                new = Game()
                try:
                    new.act(self.policy, dict(op="start", width=width, height=height, plague=data["plague"], watch=watch,
                                              seed=secrets.randbelow(2**31), side=SIDE, k=CANDIDATES))
                except Exception:
                    new.close()
                    raise
                if game:
                    game.close()
                self.games[client] = game = new
                if len(self.games) > 8:
                    self.games.popitem(last=False)[1].close()
            elif op in ("move", "endScout", "next"):
                if not game or data.get("revision") != game.revision:
                    raise Problem("The board changed. Sync to see the current position.")
                if game.state.get("watch", False) != (op == "next"):
                    raise Problem("That action belongs to a different game mode.")
                command = dict(op=op)
                if op == "move":
                    max_x, max_y = game.state["width"] - 1, game.state["height"] - 1
                    for key, limit in (("slot", 255), ("transform", 7), ("kind", 5), ("x", max_x), ("y", max_y)):
                        command[key] = number(data, key, 0, limit)
                    if command["kind"] in (1, 2, 4):
                        command["targetX"] = number(data, "targetX", 0, max_x)
                        command["targetY"] = number(data, "targetY", 0, max_y)
                game.act(self.policy, command)
            elif op != "status":
                raise Problem("Unknown game command.")
            return dict(policy=self.policy.meta, training=self.training(), state=game.state if game else None,
                        revision=game.revision if game else None)

    def close(self):
        with self.lock:
            for game in self.games.values():
                game.close()

    def __call__(self, env, start_response):
        def respond(status, body, mime="application/json"):
            if not isinstance(body, bytes):
                body = json.dumps(body, separators=(",", ":"), allow_nan=False).encode()
            start_response(status, [("Content-Type", mime+"; charset=utf-8"),
                                   ("Cache-Control", "private, no-store"), ("Referrer-Policy", "no-referrer"),
                                   ("X-Content-Type-Options", "nosniff"), ("X-Frame-Options", "DENY"),
                                   ("Content-Security-Policy", "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; "
                                    "connect-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'")])
            return [body]

        path = env["PATH_INFO"]
        if env["REQUEST_METHOD"] == "GET" and path in STATIC:
            file, mime = STATIC[path]
            return respond("200 OK", (HERE / "phone" / file).read_bytes(), mime)
        if path != "/api" or env["REQUEST_METHOD"] != "POST":
            return respond("404 Not Found", {})
        supplied = env.get("HTTP_AUTHORIZATION", "").encode("latin1")
        if not secrets.compare_digest(supplied, ("Bearer " + self.key).encode()):
            return respond("401 Unauthorized", {"error": "Use your complete private link to unlock the game."})
        if env.get("CONTENT_TYPE", "").split(";")[0] != "application/json":
            return respond("415 Unsupported Media Type", {})
        try:
            raw = env["wsgi.input"].read(min(2049, int(env.get("CONTENT_LENGTH") or "0")))
            data = json.loads(raw)
            if len(raw) > 2048 or not isinstance(data, dict):
                raise ValueError()
        except (ValueError, RecursionError):
            return respond("400 Bad Request", {"error": "Invalid request."})
        try:
            return respond("200 OK", self.handle(data))
        except Problem as exc:
            return respond("409 Conflict", {"error": str(exc)})
        except Exception:
            import traceback
            traceback.print_exc()
            return respond("503 Service Unavailable", {"error": "Game interrupted. Sync and retry."})


def open_link(exe, local, folder, key):
    """Use a temporary outbound connection. Never pass the key to the tunnel CLI."""
    link = folder / "link.txt"
    link.unlink(missing_ok=True)
    child = subprocess.Popen([str(exe), "tunnel", "--no-autoupdate", "--protocol", "http2", "--url", local],
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace",
                             creationflags=HIDDEN)
    def watch():
        with (folder / "tunnel.log").open("w", encoding="utf-8") as log:
            for line in child.stdout:
                log.write(line)
                log.flush()
                match = QUICK_TUNNEL.search(line)
                if match and not link.exists():
                    link.write_text(match[0]+"/#"+key, encoding="ascii")
    threading.Thread(target=watch, daemon=True).start()
    return child


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", type=Path, default=HERE / "runs/duels")
    parser.add_argument("--port", type=int, default=8760)
    parser.add_argument("--hours", type=float, default=12)
    parser.add_argument("--cloudflared", type=Path)
    args = parser.parse_args()
    if not ENGINE.exists():
        raise FileNotFoundError("Build PhoneEngine in Release mode first.")
    if not 0 < args.hours <= 48:
        parser.error("Choose a temporary lifetime of up to 48 hours.")
    from train import lock_run
    torch.set_num_threads(1)
    folder = args.run.resolve() / "phone"
    folder.mkdir(parents=True, exist_ok=True)
    with lock_run(folder / "service.lock"):
        stop = folder / "STOP"
        stop.unlink(missing_ok=True)
        key = secrets.token_urlsafe(24)
        table = Table(args.run.resolve(), key)
        server = create_server(table, host="127.0.0.1", port=args.port, threads=4,
                               max_request_body_size=2048, max_request_header_size=16384,
                               channel_timeout=15, connection_limit=48, expose_tracebacks=False)
        local = "http://127.0.0.1:" + str(args.port)
        (folder / "local.txt").write_text(local+"/#"+key, encoding="ascii")
        (folder / "pid").write_text(str(os.getpid()))
        tunnel = None
        try:
            threading.Thread(target=server.run, daemon=True).start()
            print("Local play is ready. Private links are in", folder, flush=True)
            if args.cloudflared:
                tunnel = open_link(args.cloudflared.resolve(), local, folder, key)
            deadline = time.monotonic() + args.hours*3600
            while time.monotonic() < deadline and not stop.exists():
                if tunnel and tunnel.poll() is not None:
                    raise RuntimeError("The temporary tunnel closed. See tunnel.log and restart the game server.")
                time.sleep(1)
        finally:
            if tunnel and tunnel.poll() is None:
                tunnel.terminate()
                tunnel.wait(timeout=8)
            server.close()
            table.close()
            for name in ("local.txt", "link.txt", "pid"):
                (folder / name).unlink(missing_ok=True)


if __name__ == "__main__":
    main()
