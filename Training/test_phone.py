"""Offline phone integration tests. Build PhoneEngine in Release mode first."""
import io
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import torch

from network import Network
from phone import Table


class PhoneTests(unittest.TestCase):
    def publish(self, step):
        # Match the trainer's observation width and 24-candidate checkpoint.
        with torch.random.fork_rng(devices=[]):
            torch.manual_seed(step)
            model = Network(20, 24)
            torch.save(dict(version=2, counts=dict(step=step, games=step * 10),
                            metrics=dict(eval_win=.5, eval_games=32), model=model.state_dict()),
                       self.run / "best.pt")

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

    def test_spectator_steps(self):
        revision = None
        for plague in (False, True):
            with self.subTest(plague=plague):
                duel = self.call("start", width=8, height=8, plague=plague, watch=True, revision=revision)
                self.assertEqual(duel["state"]["turn"], 0)
                self.assertEqual(duel["state"]["scores"], [0, 0])
                self.call("move", expected=409, revision=duel["revision"], slot=0, kind=0, transform=0, x=0, y=0)
                self.assertEqual(self.call("status"), duel)
                seats = set()
                while True:
                    state, revision = duel["state"], duel["revision"]
                    self.assertTrue(state["watch"])
                    self.assertEqual(state["plague"], plague)
                    self.assertEqual(len(state["scores"]), 2)
                    self.assertEqual(len(state["territory"]), 64)
                    self.assertEqual(state["replies"], [])
                    if state["finished"]:
                        break
                    seats.add(state["seat"])
                    duel = self.call("next", revision=revision)
                    self.assertEqual(duel["state"]["turn"], state["turn"] + 1 + len(duel["state"]["skipped"]))
                    self.assertEqual(duel["state"]["lastMove"]["seat"], state["seat"])
                    self.assertNotEqual(duel["revision"], revision)
                    self.call("next", expected=409, revision=revision)
                    self.assertEqual(self.call("status"), duel)
                self.assertEqual(seats, {0, 1})
                self.assertEqual(state["black"] > 0, plague)
                self.assertGreaterEqual(state["plagueScore"], state["black"])
                self.assertEqual(state["winner"] == "plague", plague and state["plagueScore"] >= state["combined"])
                self.call("next", expected=409, revision=revision)
                self.assertEqual(self.call("status"), duel)

    def test_move_sync_and_refresh(self):
        duel = self.call("start", width=8, height=8, plague=True)
        self.assertEqual(duel["state"]["seat"], 0)
        move = dict(slot=0, kind=0, transform=0, x=0, y=0, revision=duel["revision"])
        moved = self.call("move", **move)
        self.assertTrue(moved["state"]["replies"])
        self.assertGreater(moved["state"]["black"], 0)
        self.assertNotEqual(moved["revision"], duel["revision"])
        for params in ({}, {"targetX": 1}, {"targetX": 20, "targetY": 0}, {"targetX": 12, "targetY": 10}):
            self.call("move", expected=409, slot=0, kind=1, transform=0, x=0, y=0,
                      revision=moved["revision"], **params)
        self.call("move", expected=409, **move)
        self.assertEqual(self.call("status"), moved)
        self.publish(50)
        self.assertEqual(self.call("status")["policy"]["step"], 20)
        refreshed = self.call("refresh")
        self.assertEqual(refreshed["policy"]["step"], 50)
        self.assertEqual(refreshed["revision"], moved["revision"])
        self.assertEqual(refreshed["state"], moved["state"])
        self.publish(40)
        self.call("refresh", expected=409)
        self.assertEqual(self.call("status"), refreshed)
        advanced = self.call("move", slot=0, kind=3, transform=0, x=0, y=0, revision=moved["revision"])
        self.assertEqual(advanced["state"]["policyStep"], 50)


if __name__ == "__main__":
    torch.set_num_threads(1)
    unittest.main()
