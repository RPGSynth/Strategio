"""Exercise the phone protocol with the shared game and real candidate encoding."""
import base64
import json
import os
from pathlib import Path
import struct
import subprocess
import unittest


class PhoneEngineTests(unittest.TestCase):
    def setUp(self):
        dll = Path(__file__).parent / "bin" / "Release" / "net8.0" / "PhoneEngine.dll"
        dll = os.environ.get("PHONE_ENGINE_DLL", dll)
        self.worker = subprocess.Popen(["dotnet", str(dll)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                       text=True, encoding="utf-8")

    def tearDown(self):
        self.worker.stdin.close()
        self.worker.stdout.close()
        self.assertEqual(self.worker.wait(timeout=5), 0)

    def send(self, op, **args):
        self.worker.stdin.write(json.dumps(dict(op=op, **args)) + "\n")
        self.worker.stdin.flush()
        return json.loads(self.worker.stdout.readline())

    def start(self, seed, width=8, height=8, plague=True):
        return self.send("start", width=width, height=height, plague=plague, seed=seed, side=20, k=24)

    def ai(self, state):
        row = base64.b64decode(self.send("observe")["observation"], validate=True)
        self.assertEqual(len(row), 384 + 48*24 + 12*20*20)
        self.assertEqual(struct.unpack_from("<f", row)[0], int(state["plague"]))
        self.assertEqual(struct.unpack_from("<h", row, 384+10)[0], 1)
        self.assertIn("error", self.send("move", slot=0, kind=3))
        self.assertIn("error", self.send("choose", index=-1))
        self.assertIn("error", self.send("choose", index=24))
        self.assertEqual(state, self.send("state"))
        return self.send("choose", index=0)

    def build(self, state):
        slot, transform = state["selectedSlot"], state["selectedTransform"]
        self.assertIn(transform, range(8))
        shape = state["tray"][slot] if not state["singleFallback"] else [(0, 0)]
        if transform >= 4:
            shape = [(-x, y) for x, y in shape]
        for _ in range(transform % 4):
            shape = [(-y, x) for x, y in shape]
        left, top = map(min, zip(*shape))
        w, h = state["width"], state["height"]
        for y in range(h):
            for x in range(w):
                cells = [(x+dx-left, y+dy-top) for dx, dy in shape]
                if all(a < w and b < h and state["board"][b*w+a] == -1 for a, b in cells):
                    out = self.send("move", slot=slot, transform=transform, x=x, y=y, kind=0)
                    self.assertCountEqual(out["lastMove"]["cells"], [b*w+a for a, b in cells])
                    return out
        self.fail("Engine did not select a legal orientation.")

    def test_scout_and_validation(self):
        self.assertIn("error", self.start(1, width=7))
        self.assertIn("error", self.start(1, height=21))
        self.assertIn("error", self.send("start", seed=1, width=10, height=11, side=10, k=24, plague=True))
        state = self.start(17)
        if state["seat"] == 1:
            state = self.ai(state)
        self.assertIsNone(state["scores"])
        self.assertIsNone(state["territory"])
        self.assertIn("error", self.send("observe"))
        self.assertIn("error", self.send("move", slot=-1, kind=4))
        self.assertIn("error", self.send("move", slot=0, kind=0, x=8, y=8))
        self.assertIn("error", self.send("move", slot=0, kind=0, transform=9, x=0, y=0))
        self.assertEqual(state, self.send("state"))
        revealed = self.send("move", slot=0, kind=4)
        self.assertTrue(revealed["scouting"])
        self.assertEqual(2, len(revealed["scores"]))
        self.assertEqual(64, len(revealed["territory"]))
        self.assertEqual(state["turn"] + 1, revealed["turn"])
        self.assertEqual(len(state["tray"]) - 1, len(revealed["tray"]))
        self.assertIn("error", self.send("observe"))
        self.assertIn("error", self.send("choose", index=0))
        self.assertIn("error", self.send("move", kind=3, slot=0))
        self.assertEqual(revealed, self.send("state"))
        hidden = self.send("endScout")
        self.assertEqual(revealed["turn"], hidden["turn"])
        self.assertIsNone(hidden["scores"])
        self.assertIsNone(hidden["territory"])

    def test_watch(self):
        for seed in range(4):
            state = self.send("start", width=8, height=9, plague=seed < 2, seed=seed, side=20, k=24, watch=True)
            seats = set()
            while True:
                self.assertTrue(state["watch"])
                self.assertFalse(state["scouting"])
                self.assertEqual(len(state["territory"]), 72)
                self.assertEqual(state["scores"], [state["territory"].count(i) + state["territory"].count(2)/2
                                                   for i in (0, 1)])
                if state["finished"]:
                    break
                seats.add(state["seat"])
                self.assertIn("error", self.send("move", slot=0, kind=4))
                self.assertIn("error", self.send("move", slot=0, kind=0, x=0, y=0))
                self.assertIn("error", self.send("endScout"))
                self.assertIn("error", self.send("choose", index=0))
                previous = state
                state = self.ai(state)
                self.assertEqual(state["lastMove"]["seat"], previous["seat"])
                self.assertEqual(state["turn"], previous["turn"] + 1)
            self.assertEqual(seats, {0, 1})
            a, b = state["scores"]
            winner = ("plague" if state["plague"] and a+b <= state["black"] else
                      "shared" if a == b else "human" if a > b else "ai")
            self.assertEqual(state["winner"], winner)
        normal = self.start(0)
        self.assertFalse(normal["watch"])
        self.assertIsNone(normal["scores"])
        self.assertIsNone(normal["territory"])

    def test_matches(self):
        openers, actions, winners = set(), set(), set()
        for seed in range(32):
            w, h = ((8, 8), (9, 15), (20, 20), (17, 8))[seed % 4]
            state = self.start(seed, w, h, seed % 8 < 4)
            self.assertIsNone(state["lastMove"])
            openers.add(state["seat"])
            while not state["finished"]:
                before = state
                self.assertIsNone(state["scores"])
                if state["seat"] == 1:
                    state = self.ai(state)
                elif state["finalRound"] or seed % 3:
                    state = self.build(state)
                else:
                    state = self.send("move", slot=0, kind=3)
                self.assertEqual(state["turn"], before["turn"] + 1)
                self.assertEqual(state["lastMove"]["seat"], before["seat"])
                actions.add(state["lastMove"]["kind"])
                self.assertEqual(state["tiles"], [state["board"].count(i) for i in [0, 1]])
                self.assertEqual(state["black"], state["board"].count(-2))
                self.assertTrue(all(state["board"][p] == -2 for p in state["lastBlack"]))
                if not state["plague"]:
                    self.assertEqual(0, state["black"])
            winners.add(state["winner"])
            self.assertEqual(state["turn"], state["total"])
            self.assertEqual(len(state["territory"]), w*h)
            a, b = state["scores"]
            winner = ("plague" if state["plague"] and a+b <= state["black"] else
                      "shared" if a == b else "human" if a > b else "ai")
            self.assertEqual(state["winner"], winner)
            self.assertIn("error", self.send("move", slot=0, kind=3))
            self.assertIn("error", self.send("observe"))
        self.assertEqual(openers, {0, 1})
        self.assertIn("plague", winners)
        self.assertEqual(actions, {0, 1, 2, 3})


if __name__ == "__main__":
    unittest.main()
