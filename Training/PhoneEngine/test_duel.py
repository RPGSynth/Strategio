"""Exercise the phone protocol with the shared game and real candidate encoding."""
import base64
import json
import math
import os
from pathlib import Path
import struct
import subprocess
import unittest


SIDE = 30  # Training stride, independent of the visible board dimensions.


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

    def start(self, seed, width=8, height=8, plague=True, watch=False):
        return self.send("start", width=width, height=height, plague=plague, seed=seed, side=SIDE, k=24, watch=watch)

    def test_rounds_fill_board_with_complete_deals(self):
        for width in range(8, SIDE + 1):
            for height in range(8, SIDE + 1):
                for plague in (False, True):
                    with self.subTest(width=width, height=height, plague=plague):
                        state = self.start(19, width, height, plague)
                        self.assertEqual(state["rulesVersion"], "4.8")
                        self.assertFalse(state["canAttackPlayers"])
                        per_round = 8 if plague else 6
                        rounds = width * height // per_round
                        self.assertEqual(state["rounds"], rounds)
                        self.assertEqual(state["total"], 2 * rounds)
                        self.assertEqual(len(state["tray"]), rounds)
                        tiles = width * height // 2 - (rounds if plague else 0)
                        self.assertEqual(sum(map(len, state["tray"])), tiles)
                        self.assertTrue(all(1 <= len(shape) <= 5 for shape in state["tray"]))

    def ai(self, state, build_only=False):
        self.assertNotIn("protected", state)
        row = base64.b64decode(self.send("observe")["observation"], validate=True)
        self.assertEqual(len(row), 384 + 64*24 + 12*SIDE*SIDE)
        width, height = state["width"], state["height"]
        valid_row = bytes([1])*width + bytes(SIDE-width)
        self.assertEqual(row[384+64*24::12], valid_row*height + bytes(SIDE*(SIDE-height)))
        self.assertEqual(struct.unpack_from("<f", row)[0], int(state["plague"]))
        scale = math.sqrt(state["width"] * state["height"])
        self.assertAlmostEqual(struct.unpack_from("<f", row, 4*8)[0], state["plagueScore"]/scale, places=5)
        self.assertEqual(struct.unpack_from("<h", row, 384+10)[0], 1)
        self.assertEqual(struct.unpack_from("<f", row, 4*19)[0], state["skipCount"][1-state["seat"]])
        self.assertEqual(struct.unpack_from("<f", row, 4*29)[0], 0)  # No opening-player signal.
        self.assertEqual(struct.unpack_from("<f", row, 4*95)[0], int(state["canAttackPlayers"]))
        for i in range(24):
            action = struct.unpack_from("<32h", row, 384+64*i)
            if state["finalRound"] and action[5]:
                self.assertEqual(action[6], 1)  # Build only on every playable final slot.
            if state["round"] == 1 and action[7]:
                self.assertEqual(action[29], 1)  # Only black targets can be attacked.
            if action[23]:  # Pierce is a distinct attack on a shielded target.
                self.assertTrue(action[7] and action[22])
                y, x = divmod(action[24] - 1, SIDE)
                self.assertIn(state["ids"][y*state["width"] + x], state["pierceable"])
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
        self.assertNotIn("error", state)
        move = state["lastMove"]
        self.assertEqual(move["seat"], before["seat"])
        self.assertEqual(state["turn"], before["turn"] + 1 + len(move["skipped"]))
        self.assertEqual(state["black"], state["board"].count(-2))
        self.assertGreaterEqual(state["plagueScore"], state["black"])
        self.assertEqual(state["skipsNext"], [n > 0 for n in state["skipCount"]])
        if before["finalRound"]:
            self.assertEqual(move["kind"], 0)
        queued = 0 if move["target"] == -2 else {1: 1, 4: 2}.get(move["kind"], 0)
        self.assertEqual(queued, state["skipCount"][move["seat"]] + move["skipped"].count(move["seat"]))
        if not state["finished"]:
            self.assertFalse(state["skipsNext"][state["seat"]])
        converted = set(state["lastConversions"])
        self.assertEqual(move["converted"], len(converted))
        self.assertTrue(converted.issubset(state["lastBlack"]))
        for i in converted:
            self.assertTrue(i in move["cells"] or before["board"][i] >= 0)
        for i in move["cells"]:
            self.assertEqual(state["board"][i], -2 if i in converted else move["seat"])
        self.assertEqual(state["tiles"], [state["board"].count(i) for i in (0, 1)])
        self.check_growth(before, state, converted)

    def check_growth(self, before, state, converted):
        # Replay every opening after the action, including those on skipped
        # turns. Conversion requires that every black edge was blocked then.
        move = state["lastMove"]
        width = state["width"]
        end = min(state["turn"] + 1, state["total"])
        ids = state["ids"]
        self.assertCountEqual(state["lastBlack"], [i for i, v in enumerate(ids) if -v > before["turn"] + 1])
        existing = {i for i, id_ in enumerate(ids) if id_ < 0} - set(state["lastBlack"])
        empty = {i for i, id_ in enumerate(ids) if id_ == 0} | (set(state["lastBlack"]) - converted)
        self.assertEqual(move["reseeded"], bool(state["lastBlack"]) and not existing)
        conversions = []
        growth = "None"
        slots = range(before["turn"] + 2, end + 1) if state["plague"] else ()
        breaks = state["lastShieldBreaks"]
        self.assertEqual(move["brokenShields"], len(breaks))
        self.assertEqual(len(state["lastBlack"]) + len(breaks), len(slots))
        removed = move["target"] == -2 and move["kind"] in (1, 4) and not move["absorbed"]
        self.assertEqual(state["black"], before["black"] + len(state["lastBlack"]) - int(removed))
        self.assertFalse(state["smallerNextDraw"])
        pending = before["lastShieldBreaks"][-1] if before["lastGrowth"] == "BreakShield" else None
        broken = 0

        def touches_black(i):
            return (i-width in existing or i+width in existing or
                    (i%width and i-1 in existing) or (i%width < width-1 and i+1 in existing))

        for slot in slots:
            cells = {i for i, v in enumerate(ids) if v == -slot}
            self.assertLessEqual(len(cells), 1)
            self.assertTrue(all(i in state["lastBlack"] and state["board"][i] == -2 for i in cells))
            if not existing or any(map(touches_black, empty)):
                self.assertTrue(cells)
                self.assertTrue(cells.issubset(empty))
                pending = None
                if existing:
                    self.assertTrue(touches_black(next(iter(cells))))
                    growth = "Spread"
                else:
                    self.assertEqual(slot, before["turn"] + 2)
                    self.assertEqual(move["target"], -2)
                    self.assertNotIn(-slot, state["shields"])
                    growth = "Seed"
            else:
                # The newest surviving piece has the most negative id.
                newest = min(existing, key=ids.__getitem__)
                wall = {i for i in range(len(ids)) if i not in existing and touches_black(i)}

                def distance(i):
                    return abs(i%width - newest%width) + abs(i//width - newest//width)

                closest = min(map(distance, wall))
                cell = next(iter(cells)) if cells else breaks[broken]
                self.assertIn(cell, wall)
                self.assertEqual(distance(cell), closest)
                if pending in wall and distance(pending) == closest:
                    self.assertEqual(cell, pending)
                if cells:
                    self.assertIn(cell, converted)
                    conversions.append(cell)
                    growth = "Convert"
                    pending = None
                else:
                    self.assertTrue(before["ids"][cell] in before["shields"] or move["kind"] == 2)
                    self.assertNotIn(ids[cell], state["shields"])
                    growth = "BreakShield"
                    pending = cell
                    broken += 1
            existing.update(cells)
            empty.difference_update(cells)
        self.assertEqual(broken, len(breaks))
        self.assertEqual(state["lastConversions"], conversions)
        self.assertEqual(state["lastGrowth"], "None" if state["finished"] else growth)
        if state["finished"] and not move["skipped"]:
            self.assertEqual(state["lastBlack"], [])
            self.assertEqual(state["lastGrowth"], "None")

    def check_scores(self, state):
        self.assertTrue(all(0 <= mask <= 7 for mask in state["territory"]))
        for bit, points in zip((1, 2, 4), [*state["scores"], state["plagueScore"]]):
            actual = sum(1 / mask.bit_count() for mask in state["territory"] if mask & bit)
            self.assertAlmostEqual(points, actual)
        self.assertEqual(state["topScore"], max(state["scores"]))
        self.assertAlmostEqual(state["combined"], sum(state["scores"]))  # Legacy 4.4 watch pages.
        if state["finished"]:
            a, b = state["scores"]
            winner = ("plague" if state["plague"] and state["topScore"] <= state["plagueScore"] else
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

    def tactic_target(self, state, kind, shielded=False, owner=-2):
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
                            if state["board"][v*w+u] != owner or (id_ in state["shields"]) != shielded:
                                continue
                            if kind in (1, 4) and len(cells) < state["ids"].count(id_):
                                continue
                            return dict(slot=slot, x=x, y=y, kind=kind, targetX=u, targetY=v)
        self.fail(f"No suitable target for owner {owner}.")

    def test_player_attacks_unlock_in_round_two(self):
        for plague in (False, True):
            with self.subTest(plague=plague):
                # Crimson opens. Azure has the last slot of round 1 and the first of round 2.
                state = self.ai(self.start(1, width=16, height=16, plague=plague), build_only=True)
                self.assertEqual((state["seat"], state["round"]), (0, 1))
                self.assertFalse(state["canAttackPlayers"])
                attack = self.tactic_target(state, 1, owner=1)
                for kind in (1, 4):
                    denied = self.send("move", **dict(attack, kind=kind))
                    self.assertIn("round 2", denied["error"].lower())
                    self.assertEqual(self.send("state"), state)
                discard = 0 if attack["slot"] else 1
                after = self.send("move", kind=3, slot=discard)
                self.check_turn(state, after)
                self.assertEqual((after["seat"], after["round"]), (0, 2))
                self.assertTrue(after["canAttackPlayers"])
                # In Classic the same placement and target are now legal. In Plague
                # a fresh black tile may cover the preview, so find an open edge.
                if plague:
                    attack = self.tactic_target(after, 1, owner=1)
                elif discard < attack["slot"]:
                    attack["slot"] -= 1
                struck = self.send("move", **attack)
                self.check_turn(after, struck)
                self.assertEqual(struck["lastMove"]["target"], 1)

    def test_plague_opens_and_restarts_after_a_wipeout(self):
        state = self.start(0)
        self.assertEqual(state["turn"], 0)
        self.assertEqual(state["seat"], 0)
        self.assertEqual(state["lastGrowth"], "Seed")
        self.assertEqual(state["black"], 1)
        self.assertEqual(state["black"], len(state["lastBlack"]))
        self.assertEqual({state["ids"][i] for i in state["lastBlack"]}, {-1})
        self.assertFalse(state["shields"])
        command = self.tactic_target(state, 1)
        self.assertIn("error", self.send("move", **dict(command, kind=4)))
        after = self.send("move", **command)
        self.check_turn(state, after)
        self.assertTrue(after["lastMove"]["reseeded"])
        self.assertEqual(after["lastGrowth"], "Seed")
        # This fixed seed demonstrates a distant landing after the wipeout.
        self.assertTrue(set(state["lastBlack"]).isdisjoint(after["lastBlack"]))
        self.assertNotIn(-1, after["ids"])

    def test_plague_converts_one_wall_tile_only_when_sealed(self):
        state = self.start(95)
        self.assertEqual(state["lastBlack"], [56])
        # With an open edge, the next black tile must use it.
        spread = self.send("move", slot=0, kind=3)
        self.check_turn(state, spread)
        self.assertEqual(spread["lastGrowth"], "Spread")
        self.assertIn(spread["lastBlack"][0], (48, 57))
        # Close both exits with an L piece. The Plague takes one adjacent tile.
        state = self.start(95)
        after = self.send("move", slot=7, transform=1, x=0, y=6, kind=0)
        self.check_turn(state, after)
        self.assertEqual(after["lastGrowth"], "Convert")
        self.assertEqual(after["lastConversions"], after["lastBlack"])
        self.assertIn(after["lastConversions"][0], (48, 57))
        self.assertEqual(after["tiles"], [2, 0])
        self.assertFalse(after["lastMove"]["reseeded"])
        self.assertEqual(after["ids"][56], -1)
        self.assertEqual(after["black"], 1 + len(after["lastBlack"]))

    def test_conversion_splits_a_player_piece_into_two_fragments(self):
        state = self.start(95)
        self.assertEqual(state["lastBlack"], [56])
        # Converting an interior tile detaches a single tile from the pentomino.
        after = self.send("move", slot=5, transform=2, x=0, y=5, kind=0)
        self.check_turn(state, after)
        self.assertEqual(after["lastMove"]["converted"], 1)
        self.assertEqual(after["lastConversions"], [48])
        self.assertEqual(after["tiles"], [4, 0])
        fragments = {id_ for id_ in after["ids"] if id_ > 0}
        self.assertCountEqual([after["ids"].count(id_) for id_ in fragments], [1, 3])

    def test_reinforcing_your_piece_spends_a_shape_and_keeps_the_next_turn(self):
        for plague in (False, True):
            with self.subTest(plague=plague):
                state = self.build(self.start(0, plague=plague))
                while state["seat"] == 1:
                    state = self.ai(state, build_only=True)
                # Azure closes round two and opens round three. Any skip
                # would be applied immediately and hand control to Crimson.
                self.assertEqual(state["round"], 2)
                self.assertEqual(state["board"][0], 0)
                slot = 3
                after = self.send("move", slot=slot, kind=2, x=1, y=0, targetX=0, targetY=0)
                self.check_turn(state, after)
                self.assertEqual(after["tray"], state["tray"][:slot] + state["tray"][slot+1:])
                self.assertEqual(after["tiles"], state["tiles"])
                self.assertEqual(after["lastMove"]["cells"], [])
                self.assertIn(state["ids"][0], after["shields"])
                self.assertEqual(after["lastMove"]["skipped"], [])
                self.assertEqual(after["skipCount"], [0, 0])
                self.assertEqual((after["round"], after["seat"]), (3, 0))
                self.check_turn(after, self.build(after))

    def test_plague_breaks_a_wall_shield_before_converting_the_same_square(self):
        state = self.ai(self.start(69), build_only=True)
        enclosed = self.send("move", slot=5, kind=0, transform=2, x=0, y=0)
        self.check_turn(state, enclosed)
        self.assertEqual(enclosed["lastBlack"], [1])
        broken = self.send("move", slot=0, kind=2, x=0, y=3, targetX=0, targetY=2)
        self.check_turn(enclosed, broken)
        self.assertEqual(broken["lastGrowth"], "BreakShield")
        self.assertEqual(broken["lastBlack"], [])
        self.assertEqual(broken["lastShieldBreaks"], [9])
        self.assertEqual(broken["board"], enclosed["board"])
        self.assertFalse(broken["shields"])
        converted = self.ai(broken, build_only=True)
        self.check_turn(broken, converted)
        self.assertEqual(converted["lastConversions"], [9])
        # Azure gets its next turn even though the Plague broke its new shield.
        returned = self.ai(converted, build_only=True)
        self.check_turn(converted, returned)
        self.assertEqual(returned["lastMove"]["skipped"], [])
        self.assertEqual(returned["seat"], 0)
        self.assertEqual(returned["lastConversions"], [17])
        self.assertEqual(returned["lastGrowth"], "Convert")

    def test_break_or_pierce_a_permanent_shield(self):
        for size, seed, kind in ((12, 2, 1), (12, 2, 4), (8, 5, 1), (8, 5, 4)):
            with self.subTest(size=size, kind=kind):
                initial = self.start(seed, width=size, height=size)
                state = self.send("move", **self.tactic_target(initial, 2))
                self.check_turn(initial, state)
                self.assertEqual(state["tiles"][0], 0)
                self.assertEqual(state["shields"], [-1])
                # Preserve small shapes for a narrow opening in the penultimate round.
                while state["seat"] == 1 or (size == 8 and state["round"] < state["rounds"] - 1):
                    if state["seat"] == 1:
                        state = self.ai(state, build_only=True)
                    else:
                        largest = max(range(len(state["tray"])), key=lambda i: len(state["tray"][i]))
                        state = self.send("move", slot=largest, kind=3)
                self.assertEqual(state["shields"], [-1])
                self.assertIn(-1, state["pierceable"])
                action = self.tactic_target(state, kind, shielded=True)
                self.assertIn("error", self.send("move", **dict(action, kind=2)))
                if size == 8:  # Only one future turn left.
                    self.assertEqual(state["round"], state["rounds"] - 1)
                self.assertEqual(state, self.send("state"))
                after = self.send("move", **action)
                self.check_turn(state, after)
                self.assertGreater(after["tiles"][0], 0)
                self.assertEqual(after["lastMove"]["absorbed"], kind == 1)
                self.assertEqual(-1 in after["ids"], kind == 1)
                self.assertNotIn(-1, after["shields"])
                self.assertEqual(after["skipCount"][0], 0)
                if size == 8:
                    # Azure still gets its final build after either black shield action.
                    while after["seat"] == 1 and not after["finished"]:
                        before = after
                        after = self.ai(before, build_only=True)
                        self.check_turn(before, after)
                    self.assertTrue(after["finalRound"] and not after["finished"])
                    self.check_turn(after, self.build(after))

    def test_plague_tactics(self):
        for kind in (1, 2):
            # Crimson opens, then Azure would normally play twice in a row.
            state = self.ai(self.start(1), build_only=True)
            self.assertEqual(state["seat"], 0)
            command = self.tactic_target(state, kind)
            target = state["ids"][command["targetY"]*state["width"] + command["targetX"]]
            self.assertIn("error", self.send("move", **dict(command, targetY=-1)))
            self.assertIn("error", self.send("move", **dict(command, x=20)))
            self.assertEqual(state, self.send("state"))
            after = self.send("move", **command)
            self.check_turn(state, after)
            self.assertEqual(after["lastMove"]["target"], -2)
            self.assertEqual(after["lastMove"]["skipped"], [])
            self.assertEqual(after["seat"], 0)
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
                self.assertEqual(after["pierceable"], [])
                # This contact would otherwise permit a legal attack or reinforcement.
                contact = self.tactic_target(after, 1)
                for closed in range(1, 6):
                    denied = self.send("move", **dict(contact, kind=closed))
                    self.assertIn("Final round", denied["error"])
                    self.assertEqual(after, self.send("state"))
                final = self.send("move", **dict(contact, kind=0))
                self.check_turn(after, final)
                self.assertFalse(final["skipsNext"][0])
            else:
                # Taking the next scheduled turn doesn't end the shield.
                after = self.build(after)
                while after["seat"] == 1 and not after["finished"]:
                    self.assertIn(target, after["shields"])
                    after = self.ai(after, build_only=True)
                self.assertIn(target, after["ids"])
                self.assertIn(target, after["shields"])

    def test_scout_and_validation(self):
        self.assertIn("error", self.start(1, width=7))
        self.assertIn("error", self.start(1, height=SIDE + 1))
        self.assertIn("error", self.start(1, width=SIDE + 1))
        self.assertIn("error", self.send("start", seed=1, width=30, height=30, side=20, k=24, plague=True))
        self.assertIn("error", self.send("start", seed=1, width=10, height=11, side=10, k=24, plague=True))
        state = self.start(17)
        if state["seat"] == 1:
            state = self.ai(state)
        self.assertIsNone(state["scores"])
        self.assertIsNone(state["topScore"])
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
        self.assertIsNone(hidden["topScore"])
        self.assertIsNone(hidden["territory"])

    def test_watch(self):
        for seed, (width, height, plague) in enumerate(((8, 9, True), (8, 9, False), (20, 30, True),
                                                        (30, 16, False), (30, 30, True), (30, 30, False))):
            state = self.start(seed, width, height, plague, watch=True)
            seats = set()
            while True:
                self.assertTrue(state["watch"])
                self.assertFalse(state["scouting"])
                self.assertEqual(len(state["territory"]), width*height)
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
        state = self.start(82, 30, 30, watch=True)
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

    def test_plague_beats_the_leader_even_if_player_scores_sum_to_more(self):
        state = self.start(6)
        while not state["finished"]:
            if state["seat"] == 1:
                state = self.ai(state)
            elif state["finalRound"]:
                state = self.build(state)
            else:
                state = self.send("move", slot=0, kind=3)
        self.check_scores(state)
        self.assertLessEqual(state["topScore"], state["plagueScore"])
        self.assertLess(state["plagueScore"], sum(state["scores"]))
        self.assertEqual(state["winner"], "plague")

    def test_matches(self):
        openers, actions = set(), set()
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
            self.assertEqual(state["turn"], state["total"])
            self.assertEqual(len(state["territory"]), w*h)
            self.check_scores(state)
            self.assertIn("error", self.send("move", slot=0, kind=3))
            self.assertIn("error", self.send("observe"))
        self.assertEqual(openers, {0, 1})
        self.assertTrue({0, 1, 2, 3}.issubset(actions))
        self.assertNotIn(5, actions)


if __name__ == "__main__":
    unittest.main()
