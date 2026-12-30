"""Exercise the phone protocol with the shared game and real candidate encoding."""
import base64
import json
import math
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
        self.assertEqual(len(row), 384 + 64*24 + 12*20*20)
        self.assertEqual(struct.unpack_from("<f", row)[0], int(state["plague"]))
        scale = math.sqrt(state["width"] * state["height"])
        self.assertAlmostEqual(struct.unpack_from("<f", row, 4*8)[0], state["plagueScore"]/scale, places=5)
        self.assertEqual(struct.unpack_from("<h", row, 384+10)[0], 1)
        self.assertIn("error", self.send("move", slot=0, kind=3))
        self.assertIn("error", self.send("choose", index=-1))
        self.assertIn("error", self.send("choose", index=24))
        self.assertEqual(state, self.send("state"))
        return self.send("choose", index=0)

    def check_turn(self, before, state):
        move = state["lastMove"]
        self.assertEqual(move["seat"], before["seat"])
        self.assertEqual(state["turn"], before["turn"] + 1 + len(move["skipped"]))
        self.assertEqual(state["black"], state["board"].count(-2))
        self.assertGreaterEqual(state["plagueScore"], state["black"])
        if not state["finished"]:
            self.assertFalse(state["skipsNext"][state["seat"]])
        for i in move["cells"]:
            self.assertEqual(state["board"][i], move["seat"])
        for i in state["lastBlack"]:
            self.assertEqual(state["board"][i], -2)
            id_ = state["ids"][i]
            self.assertTrue(before["turn"] < -id_ <= state["turn"])
            self.assertLessEqual(state["ids"].count(id_), 3)

    def check_scores(self, state):
        self.assertTrue(all(0 <= mask <= 7 for mask in state["territory"]))
        for bit, points in zip((1, 2, 4), [*state["scores"], state["plagueScore"]]):
            actual = sum(1 / mask.bit_count() for mask in state["territory"] if mask & bit)
            self.assertAlmostEqual(points, actual)
        self.assertAlmostEqual(state["combined"], sum(state["scores"]))
        if state["finished"]:
            a, b = state["scores"]
            winner = ("plague" if state["plague"] and state["combined"] <= state["plagueScore"] else
                      "shared" if a == b else "human" if a > b else "ai")
            self.assertEqual(state["winner"], winner)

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

    def black_target(self, state, kind):
        # Find a legal placement independently of the sampled AI actions.
        w, h = state["width"], state["height"]
        for slot, shape in enumerate(state["tray"]):
            for x in range(w):
                for y in range(h):
                    cells = [(x+a, y+b) for a, b in shape]
                    if any(a >= w or b >= h or state["ids"][b*w+a] for a, b in cells):
                        continue
                    for a, b in cells:
                        for u, v in ((a-1, b), (a+1, b), (a, b-1), (a, b+1)):
                            if not (0 <= u < w and 0 <= v < h):
                                continue
                            id_ = state["ids"][v*w+u]
                            if id_ >= 0 or id_ in state["shields"]:
                                continue
                            if kind == 1 and len(cells) < state["ids"].count(id_):
                                continue
                            return dict(slot=slot, x=x, y=y, kind=kind, targetX=u, targetY=v)
        self.fail("No suitable black target.")

    def test_plague_tactics(self):
        for kind in (1, 2):
            # Crimson opens, then Azure would normally play twice in a row.
            state = self.ai(self.start(1))
            self.assertEqual(state["seat"], 0)
            command = self.black_target(state, kind)
            target = state["ids"][command["targetY"]*state["width"] + command["targetX"]]
            self.assertIn("error", self.send("move", **dict(command, targetY=-1)))
            self.assertIn("error", self.send("move", **dict(command, x=20)))
            self.assertEqual(state, self.send("state"))
            after = self.send("move", **command)
            self.check_turn(state, after)
            self.assertEqual(after["lastMove"]["target"], -2)
            self.assertEqual(after["lastMove"]["skipped"], [0])
            self.assertEqual(len(state["tray"]) - len(after["tray"]), 1)
            self.assertEqual(after["tiles"][0], len(state["tray"][command["slot"]]))
            self.assertEqual(target in after["ids"], kind == 2)
            self.assertEqual(target in after["shields"], kind == 2)
            if kind == 1:
                # Preserve larger shapes for the last attack.
                while not after["finalRound"]:
                    if after["seat"] == 1:
                        after = self.ai(after)
                    else:
                        smallest = min(range(len(after["tray"])), key=lambda i: len(after["tray"][i]))
                        after = self.send("move", slot=smallest, kind=3)
                self.assertEqual(after["seat"], 0)
                for closed in (3, 4):
                    self.assertIn("error", self.send("move", slot=0, kind=closed))
                final = self.send("move", **self.black_target(after, 1))
                self.check_turn(after, final)
                self.assertFalse(final["skipsNext"][0])

    def test_scout_and_validation(self):
        self.assertIn("error", self.start(1, width=7))
        self.assertIn("error", self.start(1, height=21))
        self.assertIn("error", self.send("start", seed=1, width=10, height=11, side=10, k=24, plague=True))
        state = self.start(17)
        if state["seat"] == 1:
            state = self.ai(state)
        self.assertIsNone(state["scores"])
        self.assertIsNone(state["combined"])
        self.assertIsNone(state["territory"])
        self.assertIn("error", self.send("observe"))
        self.assertIn("error", self.send("move", slot=-1, kind=4))
        self.assertIn("error", self.send("move", slot=0, kind=0, x=8, y=8))
        self.assertIn("error", self.send("move", slot=0, kind=0, transform=9, x=0, y=0))
        self.assertEqual(state, self.send("state"))
        revealed = self.send("move", slot=0, kind=4)
        self.assertTrue(revealed["scouting"])
        self.assertEqual(2, len(revealed["scores"]))
        self.check_scores(revealed)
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
                self.check_scores(state)
                if state["finished"]:
                    break
                seats.add(state["seat"])
                self.assertIn("error", self.send("move", slot=0, kind=4))
                self.assertIn("error", self.send("move", slot=0, kind=0, x=0, y=0))
                self.assertIn("error", self.send("endScout"))
                self.assertIn("error", self.send("choose", index=0))
                previous = state
                state = self.ai(state)
                self.check_turn(previous, state)
            self.assertEqual(seats, {0, 1})
        normal = self.start(0)
        self.assertFalse(normal["watch"])
        self.assertIsNone(normal["scores"])
        self.assertIsNone(normal["territory"])

    def test_search_only_commits_the_chosen_move(self):
        state = self.send("start", width=20, height=20, plague=True, seed=82, side=20, k=24, watch=True)
        self.assertIn("error", self.send("search", prediction=[1] * 26))
        self.assertIn("error", self.send("observe", simulations=65))
        row = self.send("observe", simulations=16)
        self.assertIn("error", self.send("search", prediction=[1]))
        self.assertIn("error", self.send("search", prediction=[0] * 26))
        calls = 0
        while "observation" in row:
            calls += 1
            self.assertLessEqual(calls, 17)
            row = self.send("search", prediction=[1 / 24] * 24 + [0, 0])
        self.assertEqual(self.send("state"), state)
        self.assertEqual(calls, 17)
        self.assertIn("error", self.send("search", prediction=[1] * 26))
        next_state = self.send("choose", index=row["index"])
        self.check_turn(state, next_state)
        self.assertIn("error", self.send("choose", index=row["index"]))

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
                self.check_turn(before, state)
                actions.add(state["lastMove"]["kind"])
                self.assertEqual(state["tiles"], [state["board"].count(i) for i in [0, 1]])
                if not state["plague"]:
                    self.assertEqual(0, state["black"])
            winners.add(state["winner"])
            self.assertEqual(state["turn"], state["total"])
            self.assertEqual(len(state["territory"]), w*h)
            self.check_scores(state)
            self.assertIn("error", self.send("move", slot=0, kind=3))
            self.assertIn("error", self.send("observe"))
        self.assertEqual(openers, {0, 1})
        self.assertIn("plague", winners)
        self.assertEqual(actions, {0, 1, 2, 3})


if __name__ == "__main__":
    unittest.main()
