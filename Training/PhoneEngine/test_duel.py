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

    def ai(self, state, build_only=False):
        self.assertNotIn("protected", state)
        row = base64.b64decode(self.send("observe")["observation"], validate=True)
        self.assertEqual(len(row), 384 + 64*24 + 12*20*20)
        self.assertEqual(struct.unpack_from("<f", row)[0], int(state["plague"]))
        scale = math.sqrt(state["width"] * state["height"])
        self.assertAlmostEqual(struct.unpack_from("<f", row, 4*8)[0], state["plagueScore"]/scale, places=5)
        self.assertEqual(struct.unpack_from("<h", row, 384+10)[0], 1)
        self.assertEqual(struct.unpack_from("<f", row, 4*19)[0], state["skipCount"][1-state["seat"]])
        for i in range(24):
            action = struct.unpack_from("<32h", row, 384+64*i)
            if state["finalRound"] and action[5]:
                self.assertEqual(action[6], 1)  # Build only on every playable final slot.
            if action[23]:  # Pierce is a distinct attack on a shielded target.
                self.assertTrue(action[7] and action[22] and state["canPierce"])
            if action[8]:  # Shields cannot stack.
                self.assertFalse(action[22])
        self.assertIn("error", self.send("move", slot=0, kind=3))
        self.assertIn("error", self.send("choose", index=-1))
        self.assertIn("error", self.send("choose", index=24))
        self.assertEqual(state, self.send("state"))
        index = 0
        if build_only:
            index = next(i for i in range(24) if struct.unpack_from("<h", row, 384+64*i+12)[0])
        return self.send("choose", index=index)

    def check_turn(self, before, state):
        move = state["lastMove"]
        self.assertEqual(move["seat"], before["seat"])
        self.assertEqual(state["turn"], before["turn"] + 1 + len(move["skipped"]))
        self.assertEqual(state["black"], state["board"].count(-2))
        self.assertGreaterEqual(state["plagueScore"], state["black"])
        self.assertEqual(state["skipsNext"], [n > 0 for n in state["skipCount"]])
        if before["finalRound"]:
            self.assertEqual(move["kind"], 0)
        queued = 2 if move["kind"] == 4 else int(move["kind"] in (1, 2))
        self.assertEqual(queued, state["skipCount"][move["seat"]] + move["skipped"].count(move["seat"]))
        if not state["finished"]:
            self.assertFalse(state["skipsNext"][state["seat"]])
        for i in move["cells"]:
            self.assertEqual(state["board"][i], move["seat"])
        if not before["black"]:
            self.assertEqual(state["black"], 0)
        # New growth can cover several scheduled turns after an automatic skip.
        # A fresh seed can land anywhere only if no black tiles survived.
        width = state["width"]
        end = min(state["turn"] + 1, state["total"])
        ids = state["ids"]
        self.assertCountEqual(state["lastBlack"], [i for i, v in enumerate(ids) if -v > before["turn"] + 1])
        existing = {i for i, id_ in enumerate(ids) if id_ < 0} - set(state["lastBlack"])
        self.assertEqual(move["reseeded"], bool(state["lastBlack"]) and not existing)
        for id_ in sorted({ids[i] for i in state["lastBlack"]}, reverse=True):
            self.assertTrue(before["turn"] + 1 < -id_ <= end)
            cells = [i for i, v in enumerate(ids) if v == id_]
            self.assertLessEqual(len(cells), 3)
            self.assertTrue(all(i in state["lastBlack"] and state["board"][i] == -2 for i in cells))
            if existing:
                self.assertTrue(any(i-width in existing or i+width in existing or
                                    (i%width and i-1 in existing) or (i%width < width-1 and i+1 in existing)
                                    for i in cells))
            else:
                self.assertEqual(-id_, before["turn"] + 2)
                self.assertEqual(move["target"], -2)
                self.assertNotIn(id_, state["shields"])
            existing.update(cells)
        if state["finished"] and not move["skipped"]:
            self.assertEqual(state["lastBlack"], [])
            self.assertEqual(state["lastGrowth"], "None")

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

    def black_target(self, state, kind, shielded=False):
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
                            if id_ >= 0 or (id_ in state["shields"]) != shielded:
                                continue
                            if kind in (1, 4) and len(cells) < state["ids"].count(id_):
                                continue
                            return dict(slot=slot, x=x, y=y, kind=kind, targetX=u, targetY=v)
        self.fail("No suitable black target.")

    def test_plague_opens_and_restarts_after_a_wipeout(self):
        state = self.start(0)
        self.assertEqual(state["turn"], 0)
        self.assertEqual(state["seat"], 0)
        self.assertEqual(state["lastGrowth"], "Seed")
        self.assertIn(state["black"], (1, 2, 3))
        self.assertEqual(state["black"], len(state["lastBlack"]))
        self.assertEqual({state["ids"][i] for i in state["lastBlack"]}, {-1})
        self.assertFalse(state["shields"])
        command = self.black_target(state, 1)
        self.assertIn("error", self.send("move", **dict(command, kind=4)))
        after = self.send("move", **command)
        self.check_turn(state, after)
        self.assertTrue(after["lastMove"]["reseeded"])
        self.assertEqual(after["lastGrowth"], "Seed")
        # This fixed seed demonstrates a distant landing after the wipeout.
        self.assertTrue(set(state["lastBlack"]).isdisjoint(after["lastBlack"]))
        self.assertNotIn(-1, after["ids"])

    def test_break_or_pierce_a_permanent_shield(self):
        for size, seed, kind in ((12, 0, 1), (12, 0, 4), (8, 2, 1)):
            with self.subTest(size=size, kind=kind):
                initial = self.start(seed, width=size, height=size)
                state = self.send("move", **self.black_target(initial, 2))
                self.assertEqual(state["tiles"][0], 0)
                self.assertEqual(state["shields"], [-1])
                while state["seat"] == 1:
                    state = self.ai(state, build_only=True)
                self.assertEqual(state["shields"], [-1])
                action = self.black_target(state, kind, shielded=True)
                self.assertIn("error", self.send("move", **dict(action, kind=2)))
                if size == 8:  # Only one future turn left.
                    self.assertFalse(state["canPierce"])
                    self.assertIn("error", self.send("move", **dict(action, kind=4)))
                self.assertEqual(state, self.send("state"))
                after = self.send("move", **action)
                self.check_turn(state, after)
                self.assertGreater(after["tiles"][0], 0)
                self.assertEqual(after["lastMove"]["absorbed"], kind == 1)
                self.assertEqual(-1 in after["ids"], kind == 1)
                self.assertNotIn(-1, after["shields"])
                self.assertEqual(after["skipCount"][0], 2 if kind == 4 else 1)
                if size == 8:
                    # The break on round three still costs Azure its round-four turn.
                    skipped = 0
                    while not after["finished"]:
                        self.assertEqual(after["seat"], 1)
                        before = after
                        after = self.ai(before, build_only=True)
                        self.check_turn(before, after)
                        skipped += after["lastMove"]["skipped"].count(0)
                    self.assertEqual(skipped, 1)

    def test_plague_tactics(self):
        for kind in (1, 2):
            # Crimson opens, then Azure would normally play twice in a row.
            state = self.ai(self.start(1), build_only=True)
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
            self.assertEqual(after["tiles"][0], len(state["tray"][command["slot"]]) if kind == 1 else 0)
            self.assertEqual(target in after["ids"], kind == 2)
            self.assertEqual(target in after["shields"], kind == 2)
            if kind == 1:
                # Keep the single tile for a narrow opening on the final round.
                while not after["finalRound"]:
                    if after["seat"] == 1:
                        after = self.ai(after, build_only=True)
                    else:
                        largest = max(range(len(after["tray"])), key=lambda i: len(after["tray"][i]))
                        after = self.send("move", slot=largest, kind=3)
                self.assertEqual(after["seat"], 0)
                self.assertFalse(after["canPierce"])
                # This contact would otherwise permit a legal attack or reinforcement.
                contact = self.black_target(after, 1)
                for closed in range(1, 6):
                    denied = self.send("move", **dict(contact, kind=closed))
                    self.assertIn("Final round", denied["error"])
                    self.assertEqual(after, self.send("state"))
                final = self.send("move", **dict(contact, kind=0))
                self.check_turn(after, final)
                self.assertFalse(final["skipsNext"][0])
            else:
                # Skipping a scheduled slot doesn't end the shield.
                while after["seat"] == 1 and not after["finished"]:
                    self.assertIn(target, after["shields"])
                    after = self.ai(after, build_only=True)
                self.assertIn(target, after["ids"])
                self.assertIn(target, after["shields"])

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
        self.assertIn("error", self.send("move", slot=-1, kind=5))
        self.assertIn("error", self.send("move", slot=0, kind=0, x=8, y=8))
        self.assertIn("error", self.send("move", slot=0, kind=0, transform=9, x=0, y=0))
        self.assertEqual(state, self.send("state"))
        revealed = self.send("move", slot=0, kind=5)
        self.assertTrue(revealed["scouting"])
        self.assertEqual(2, len(revealed["scores"]))
        self.check_scores(revealed)
        self.assertEqual(64, len(revealed["territory"]))
        self.check_turn(state, revealed)
        self.assertEqual(len(state["tray"]) - 1, len(revealed["tray"]))
        self.assertIn("error", self.send("observe"))
        self.assertIn("error", self.send("choose", index=0))
        self.assertIn("error", self.send("move", kind=3, slot=0))
        self.assertEqual(revealed, self.send("state"))
        hidden = self.send("endScout")
        self.assertEqual(revealed["turn"], hidden["turn"])
        self.assertEqual(revealed["board"], hidden["board"])
        self.assertEqual(revealed["lastBlack"], hidden["lastBlack"])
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
                self.assertIn("error", self.send("move", slot=0, kind=5))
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
        self.assertTrue({0, 1, 2, 3}.issubset(actions))
        self.assertNotIn(5, actions)


if __name__ == "__main__":
    unittest.main()
