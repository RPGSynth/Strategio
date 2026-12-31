"""Offline phone integration tests. Build PhoneEngine in Release mode first."""
import io
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import torch

from network import CHECKPOINT_VERSION, Network
from phone import CANDIDATES, QUICK_TUNNEL, SIDE, Table


class TunnelTests(unittest.TestCase):
    def test_quick_tunnel_names(self):
        for zone in ("", ".z1", ".z12"):
            address = f"https://test-game{zone}.trycloudflare.com"
            self.assertEqual(QUICK_TUNNEL.search(f"INF |  {address}  |")[0], address)
        self.assertIsNone(QUICK_TUNNEL.search("https://test-game.trycloudflare.com.example.org"))
        self.assertIsNone(QUICK_TUNNEL.search("https://trycloudflare.com"))


class PhoneTests(unittest.TestCase):
    def publish(self, step):
        # Match the trainer's observation width and 24-candidate checkpoint.
        with torch.random.fork_rng(devices=[]):
            torch.manual_seed(step)
            model = Network(SIDE, CANDIDATES)
            torch.save(dict(version=CHECKPOINT_VERSION, counts=dict(step=step, games=step * 10),
                            model=model.state_dict()), self.run / "latest.pt")

    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.run = Path(folder.name)
        self.publish(20)
        self.table = Table(self.run, "test-only")
        self.addCleanup(self.table.close)
        seed = patch("phone.secrets.randbelow", return_value=0)
        seed.start()
        self.addCleanup(seed.stop)

    def call(self, op, expected=200, token="Bearer test-only", **fields):
        raw = json.dumps(dict(op=op, client="a" * 32, **fields)).encode()
        env = dict(PATH_INFO="/api", REQUEST_METHOD="POST", CONTENT_TYPE="application/json",
                   CONTENT_LENGTH=str(len(raw)), HTTP_AUTHORIZATION=token)
        env["wsgi.input"] = io.BytesIO(raw)
        statuses = []
        response = self.table(env, lambda status, headers: statuses.append(int(status.split()[0])))
        result = json.loads(b"".join(response))
        self.assertEqual(statuses, [expected], result.get("error"))
        return result

    def test_auth_and_option(self):
        for token in ("", "Bearer other", "test-only"):
            self.call("start", expected=401, token=token, width=8, height=8, plague=True)
        self.assertIsNone(self.call("status")["state"])
        duel = self.call("start", width=10, height=8, plague=False)
        self.assertFalse(duel["state"]["plague"])
        self.assertEqual(0, duel["state"]["black"])
        self.call("next", expected=409, revision=duel["revision"])
        other = self.call("start", width=8, height=9, plague=True, revision=duel["revision"])
        self.assertTrue(other["state"]["plague"])
        self.assertNotEqual(other["revision"], duel["revision"])

    def test_full_size_neural_duel_and_spectator(self):
        self.assertEqual(self.table.policy.model.side, 30)
        self.call("start", expected=409, width=31, height=30, plague=True)
        self.call("start", expected=409, width=30, height=31, plague=False, watch=True)
        revision = None
        for plague in (False, True):
            with self.subTest(plague=plague):
                duel = self.call("start", width=30, height=30, plague=plague, revision=revision)
                state = duel["state"]
                self.assertEqual(state["rounds"], 112 if plague else 150)
                self.assertEqual(len(state["board"]), 900)
                slot = next(i for i, shape in enumerate(state["tray"]) if len(shape) == 1)
                move = dict(slot=slot, kind=0, transform=0, x=29, y=29, revision=duel["revision"])
                self.call("move", expected=409, **dict(move, x=30))
                placed = self.call("move", **move)
                self.assertTrue(placed["state"]["replies"])
                self.assertEqual(placed["state"]["board"][899], 0)
                slot = next(i for i, shape in enumerate(placed["state"]["tray"]) if len(shape) == 1)
                shield = dict(slot=slot, kind=2, transform=0, x=28, y=29,
                              targetX=29, targetY=29, revision=placed["revision"])
                self.call("move", expected=409, **dict(shield, targetY=30))
                reinforced = self.call("move", **shield)
                self.assertIn(placed["state"]["ids"][899], reinforced["state"]["shields"])
                watch = self.call("start", width=30, height=30, plague=plague, watch=True,
                                  revision=reinforced["revision"])
                for seat in (0, 1):
                    watch = self.call("next", revision=watch["revision"])
                    self.assertEqual(watch["state"]["lastMove"]["seat"], seat)
                    self.assertEqual(len(watch["state"]["territory"]), 900)
                revision = watch["revision"]

    def test_spectator_steps(self):
        revision = None
        for plague in (False, True):
            with self.subTest(plague=plague):
                duel = self.call("start", width=8, height=8, plague=plague, watch=True, revision=revision)
                self.assertEqual(duel["state"]["rulesVersion"], "4.8")
                self.assertEqual(duel["state"]["rounds"], 8 if plague else 10)
                self.assertEqual(duel["state"]["turn"], 0)
                self.assertEqual(duel["state"]["scores"], [0, 0])
                self.assertEqual(duel["state"]["lastGrowth"], "Seed" if plague else "None")
                self.assertEqual(duel["state"]["black"], int(plague))
                self.assertEqual(duel["state"]["lastConversions"], [])
                self.assertEqual(duel["state"]["lastShieldBreaks"], [])
                self.assertEqual(duel["state"]["black"], len(duel["state"]["lastBlack"]))
                self.call("move", expected=409, revision=duel["revision"], slot=0, kind=0, transform=0, x=0, y=0)
                self.assertEqual(self.call("status"), duel)
                seats = set()
                while True:
                    state, revision = duel["state"], duel["revision"]
                    self.assertTrue(state["watch"])
                    self.assertEqual(state["plague"], plague)
                    self.assertEqual(len(state["scores"]), 2)
                    self.assertEqual(state["topScore"], max(state["scores"]))
                    self.assertEqual(len(state["territory"]), 64)
                    self.assertEqual(state["replies"], [])
                    if state["finished"]:
                        break
                    self.assertEqual(state["canAttackPlayers"], 1 < state["round"] < state["rounds"])
                    seats.add(state["seat"])
                    duel = self.call("next", revision=revision)
                    self.assertEqual(duel["state"]["turn"], state["turn"] + 1 + len(duel["state"]["skipped"]))
                    self.assertEqual(duel["state"]["lastMove"]["seat"], state["seat"])
                    next_state = duel["state"]
                    if state["round"] == 1 and next_state["lastMove"]["kind"] in (1, 4):
                        self.assertEqual(next_state["lastMove"]["target"], -2)
                    draws = {next_state["ids"][i] for i in next_state["lastBlack"]}
                    slots = len(next_state["skipped"]) + int(not next_state["finished"])
                    self.assertEqual(len(draws) + len(next_state["lastShieldBreaks"]), slots if plague else 0)
                    self.assertEqual(len(next_state["lastBlack"]), len(draws))
                    self.assertEqual(next_state["lastMove"]["converted"], len(next_state["lastConversions"]))
                    self.assertEqual(next_state["lastMove"]["brokenShields"], len(next_state["lastShieldBreaks"]))
                    self.assertTrue(set(next_state["lastConversions"]).issubset(next_state["lastBlack"]))
                    if state["finalRound"]:
                        self.assertEqual(duel["state"]["lastMove"]["kind"], 0)
                    if not plague:
                        self.assertEqual(duel["state"]["black"], 0)
                    self.assertNotEqual(duel["revision"], revision)
                    self.call("next", expected=409, revision=revision)
                    self.assertEqual(self.call("status"), duel)
                self.assertEqual(seats, {0, 1})
                if not state["skipped"]:
                    self.assertEqual(state["lastBlack"], [])
                    self.assertEqual(state["lastGrowth"], "None")
                self.assertGreaterEqual(state["plagueScore"], state["black"])
                self.assertEqual(state["winner"] == "plague", plague and state["plagueScore"] >= state["topScore"])
                self.call("next", expected=409, revision=revision)
                self.assertEqual(self.call("status"), duel)

    def test_final_round_rejects_all_tactics(self):
        duel = self.call("start", width=8, height=8, plague=True)
        params = dict(slot=0, transform=0, x=0, y=0)
        while not duel["state"]["finalRound"]:
            duel = self.call("move", revision=duel["revision"], kind=3, **params)
        self.assertFalse(duel["state"]["finished"])
        for kind in range(1, 6):
            denied = self.call("move", expected=409, revision=duel["revision"], kind=kind,
                               targetX=1, targetY=1, **params)
            self.assertIn("Final round", denied["error"])
            self.assertEqual(self.call("status"), duel)

    def test_move_sync_and_refresh(self):
        duel = self.call("start", width=8, height=8, plague=True)
        state = duel["state"]
        self.assertEqual(state["seat"], 0)
        self.assertGreater(state["black"], 0)
        # The opening outbreak can block a corner before the first move.
        x, y = next((x, y) for x in range(8) for y in range(8)
                    if all(x+a < 8 and y+b < 8 and state["board"][(y+b)*8+x+a] == -1
                           for a, b in state["tray"][0]))
        move = dict(slot=0, kind=0, transform=0, x=x, y=y, revision=duel["revision"])
        moved = self.call("move", **move)
        self.assertTrue(moved["state"]["replies"])
        self.assertNotEqual(moved["revision"], duel["revision"])
        for kind in (1, 2, 4):
            for params in ({}, {"targetX": 1}, {"targetX": 20, "targetY": 0}, {"targetX": 12, "targetY": 10}):
                self.call("move", expected=409, slot=0, kind=kind, transform=0, x=0, y=0,
                          revision=moved["revision"], **params)
        self.call("move", expected=409, **move)
        self.assertEqual(self.call("status"), moved)
        self.publish(50)
        self.assertEqual(self.call("status")["policy"]["step"], 20)
        refreshed = self.call("refresh")
        self.assertEqual(refreshed["policy"]["step"], 50)
        self.assertEqual(refreshed["revision"], moved["revision"])
        self.assertEqual(refreshed["state"], moved["state"])
        # A failed load must leave both the active model and game intact.
        torch.save(dict(version=-1), self.run / "latest.pt")
        self.call("refresh", expected=409)
        self.call("start", expected=409, width=8, height=8, plague=False, revision=moved["revision"])
        self.assertEqual(self.call("status"), refreshed)
        advanced = self.call("move", slot=0, kind=3, transform=0, x=0, y=0, revision=moved["revision"])
        self.assertEqual(advanced["state"]["policyStep"], 50)

    def test_latest_policy_drives_refresh_and_new_watch_matches(self):
        first = self.call("start", width=8, height=8, plague=True, watch=True)
        self.publish(30)
        metrics = dict(step=32, saved_step=30, training_mode="alphazero", games=320)
        (self.run / "metrics.jsonl").write_text(json.dumps(metrics) + "\n", encoding="utf-8")
        summary = self.call("summary")
        self.assertEqual(summary["policy"], dict(step=20, games=200))
        for key, value in metrics.items():
            self.assertEqual(summary["training"][key], value)
        refreshed = self.call("refresh")
        self.assertEqual(refreshed["revision"], first["revision"])
        self.assertEqual(refreshed["state"], first["state"])
        self.assertEqual(refreshed["policy"], dict(step=30, games=300))
        played = self.call("next", revision=first["revision"])
        self.assertEqual(played["state"]["policyStep"], 30)
        self.publish(40)
        next_game = self.call("start", width=8, height=8, plague=False, watch=True, revision=played["revision"])
        self.assertEqual(next_game["policy"]["step"], 40)
        self.assertEqual(next_game["state"]["policyStep"], 40)

    def test_new_training_run_can_restart_from_a_lower_step(self):
        self.publish(5)
        self.assertEqual(self.call("refresh")["policy"], dict(step=5, games=50))
        self.publish(1)
        started = self.call("start", width=30, height=30, plague=True, watch=True)
        self.assertEqual(started["policy"], dict(step=1, games=10))
        self.assertEqual(started["state"]["policyStep"], 1)


if __name__ == "__main__":
    torch.set_num_threads(1)
    unittest.main()
