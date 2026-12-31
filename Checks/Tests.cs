using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using Strategio;

static partial class Tests
{
    static int checks;
    const long Unit = Territory.Unit;
    static void Check(bool success, string what)
    {
        if (!success) throw new Exception(what);
        checks++;
    }

    static void Score()
    {
        int[,] board = new int[7, 5];
        for (int x = 0; x < 7; x++)
            for (int y = 0; y < 5; y++) board[x, y] = -1;
        Check(new Territory(board, 2).Scores.Sum() == 0, "Empty board");
        foreach (var off in Cell.Sides) board[4 + off.x, 2 + off.y] = 0;
        var ring = new Territory(board, 2);
        Check(ring.Scores[0] == 5 * Unit && ring.Owner[4, 2] == 0 && ring.Enclosed[4, 2], "Enclosed empty cell");
        board[4, 2] = 1;
        ring = new Territory(board, 2);
        Check(ring.Scores.SequenceEqual(new[] { 4 * Unit, 0L }) && ring.Owner[4, 2] == -1, "Enclosed rival");
        board[4, 2] = 0;
        Check(new Territory(board, 2).Scores[0] == 5 * Unit, "Protected tile");
        board[3, 2] = board[5, 2] = 1;
        ring = new Territory(board, 2);
        Check(ring.Scores.SequenceEqual(new[] { 3 * Unit, 2 * Unit }) && ring.Owner[4, 2] == 0, "Tied leader keeps own tile");
        board[4, 2] = -1;
        ring = new Territory(board, 2);
        Check(ring.Scores.All(n => n == 5 * Unit / 2) && ring.SharedBy[4, 2] == 3 && ring.Points(0) == "2.5", "Tied leaders split an empty square");
        board[3, 2] = -1;
        Check(!new Territory(board, 2).Enclosed[4, 2], "Opened wall");
        for (int x = 0; x < 7; x++)
            for (int y = 0; y < 5; y++) board[x, y] = 0;
        Check(new Territory(board, 1).Scores[0] == 35 * Unit, "Full rectangle");
        // Six distinct boundary tiles around a two-cell pocket, two per player.
        var pocket = new int[4, 3];
        for (int x = 0; x < 4; x++) for (int y = 0; y < 3; y++) pocket[x, y] = -1;
        pocket[0, 1] = pocket[1, 0] = 0;
        pocket[1, 2] = pocket[2, 0] = 1;
        pocket[2, 2] = pocket[3, 1] = 2;
        var three = new Territory(pocket, 3);
        Check(three.Scores.All(n => n == 8 * Unit / 3) && three.SharedBy[1, 1] == 7, "Three-way split is exact");
    }

    static void Pick(Match m, int size)
    {
        m.Select(Enumerable.Range(0, m.Bag.Count).First(i => m.Bag[i].Cells.Length == size));
        Check(m.Hand.Cells.Length == size, "Selected the right cost");
    }

    // Find a legal placement touching any square of the targeted piece,
    // independent of the engine's validation of the tactic itself.
    static Cell? Contact(Match m, Cell target)
    {
        int id = m.PieceId[target.x, target.y];
        foreach (var q in m.PieceCells(id))
            foreach (var side in Cell.Sides)
                foreach (var p in m.Footprint.Cells)
                {
                    var anchor = new Cell(q.x + side.x - p.x, q.y + side.y - p.y);
                    if (m.CanPlace(anchor)) return anchor;
                }
        return null;
    }
    static Cell Beside(Match m, Cell target) => Contact(m, target) ??
        throw new Exception($"No contact placement at {target.x}, {target.y} on turn {m.Turn}");

    // Exercise both the preview and commit paths with an otherwise valid
    // adjacent placement. A rejected tactic must leave the build available.
    static void CheckFinalTarget(Match m, Cell target)
    {
        int turn = m.Turn, tray = m.Bag.Count, id = m.PieceId[target.x, target.y];
        var anchor = Beside(m, target);
        bool shield = m.Fortified(id);
        Check(m.FinalRound && m.CanAct && !m.CanUseTactics && !m.CanAttackPlayers && !m.CanPierce && !m.CanScout && !m.CanPass &&
            m.Footprint.Cells.Length >= m.SizeOf(id) && m.CanPlace(anchor), "Final turn requires a legal build");
        Check(m.TargetError(target, false) != null && m.TargetError(target, true) != null &&
            m.TacticError(anchor, target, false) != null && m.TacticError(anchor, target, true) != null &&
            !m.Siege(target, anchor) && !m.Siege(target, anchor, pierce: true) && !m.Fortify(target, anchor) &&
            !m.Pass() && !m.Scout(), "No final siege, shield break, pierce, fortification, pass or scout");
        Check(m.Turn == turn && m.Bag.Count == tray && m.PieceId[target.x, target.y] == id &&
            m.Fortified(id) == shield && m.CanPlace(anchor), "Rejected final tactics preserve target, hand and turn");
    }

    static void OpeningRound()
    {
        var target = new Cell(7, 7);
        var anchor = new Cell(7, 8);
        foreach (int players in Enumerable.Range(2, 15))
        {
            int opener = players - 1;
            var m = new Match(new Rules { Width = 25, Height = 25, Players = players, Rounds = 5, PlagueEnabled = false }, 13, opener);
            Pick(m, 1);
            Check(!m.CanAttackPlayers && m.Place(target), "The opening player builds first");
            while (m.Round == 1)
            {
                Pick(m, 1);
                var before = m.Fork();
                Check(m.Seat != opener && m.CanUseTactics && m.CanPlace(anchor) && !m.CanAttackPlayers &&
                    !m.CanPierce && !m.CanPierceTarget(target) && m.TargetError(target, false) != null &&
                    m.TacticError(anchor, target, false) != null && !m.Siege(target, anchor) &&
                    !m.Siege(target, anchor, pierce: true) && SamePosition(before, m),
                    "Every rival's opening attack is rejected without changing the game");
                Pick(m, 2);
                Check(m.Pass(), "Opening pass remains legal");
            }
            Pick(m, 1);
            int attacker = m.Seat;
            Check(m.Round == 2 && attacker != opener && m.CanAttackPlayers && m.CanPierce &&
                m.TargetError(target, false) == null && m.Siege(target, anchor) &&
                m.TileCount(opener) == 0 && m.TileCount(attacker) == 1 && m.SkipCount(attacker) == 1,
                "The first player of round two can attack and must skip their next turn");
        }
    }

    static void Combat()
    {
        var a = new Cell(7, 7);
        var b = new Cell(7, 8);
        var c = new Cell(8, 7);
        Match Fresh(int n = 2) => new Match(new Rules { Width = 25, Height = 25, Players = n, Rounds = 25, PlagueEnabled = false }, 13);
        // BA AB BA. After the opening passes, A builds and B attacks
        // at the end of round two, paying the skip immediately.
        Match AfterOpening()
        {
            var game = new Match(new Rules { Width = 25, Height = 25, Players = 2, Rounds = 25, PlagueEnabled = false }, 13, 1);
            for (int i = 0; i < 2; i++)
            {
                Pick(game, 2);
                Check(game.Pass(), "Keep the singleton and five-tile pieces for combat");
            }
            return game;
        }
        var m = AfterOpening();
        Pick(m, 1);
        Check(m.Place(a), "Place single tile");
        Pick(m, 1);
        Check(!m.Siege(a, new Cell(8, 8)) && !m.Siege(a, a) && !m.Siege(a, new Cell(-1, 0)) &&
            !m.Fortify(a, b) && m.Turn == 3 && m.Filled == 1 && m.Bag.Count == 24,
            "Reject diagonal, overlap, off-board placement and fortifying a rival without spending a piece");
        Check(m.CanPierce && !m.Siege(a, b, pierce: true) && m.Turn == 3, "An ordinary target cannot be pierced");
        var beforeSiege = m.Fork();
        Check(m.Siege(a, b) && m.Board[a.x, a.y] == -1 && m.Board[b.x, b.y] == 1 &&
            m.Filled == 1 && m.TileCount(1) == 1, "Siege places the selected shape and removes the target");
        Check(m.Turn == 5 && m.LastActionTurn == 4 && m.Seat == 0 && m.LastSkipped.SequenceEqual(new[] { 1 }) &&
            !m.SkipsNext(1) && m.Tray(1).Count == 23, "Back-to-back turn skipped without spending a second shape");
        Check(beforeSiege.Turn == 3 && beforeSiege.TileCount(0) == 1 && beforeSiege.Bag.Count == 24 &&
            beforeSiege.Place(b) && beforeSiege.Turn == 4 && m.Turn == 5 && m.TileCount(0) == 0,
            "An alternative build in a search branch cannot change the confirmed siege");
        m = AfterOpening();
        Pick(m, 1);
        Check(m.Place(a), "Build a target for repeated sieges");
        foreach (var side in Cell.Sides)
        {
            while (m.Seat == 0)
            {
                if (m.Board[a.x, a.y] == -1) { Pick(m, 1); Check(m.Place(a), "Rebuild after a siege"); }
                else Check(m.Pass(), "Pass an extra turn");
            }
            Pick(m, 1);
            Check(m.Siege(a, a + side), "Siege available beyond three attacks");
        }
        Check(m.Filled == 4 && m.TileCount(1) == 4 && m.Tray(1).Count == 20, "Four attacks spend four shapes");

        m = AfterOpening();
        Pick(m, 5);
        var end = m.Hand.Cells.OrderByDescending(p => p.x).First() + a;
        var start = m.Hand.Cells.OrderBy(p => p.x).First() + a;
        Check(m.Place(a), "Place a five-tile target");
        Pick(m, 1);
        Check(!m.Siege(end, end + new Cell(1, 0)) && m.Turn == 3, "One tile cannot remove a five-tile piece");
        Pick(m, 5);
        var left = m.Hand.Cells.OrderBy(p => p.x).First();
        var adjacent = new Cell(end.x + 1, end.y - left.y);
        Check(m.Siege(start, adjacent) && m.Filled == 5 && m.TileCount(0) == 0 && m.Map.Scores[0] == 0,
            "Remove the whole shape when the attacking placement touches its opposite end");

        // AB BA AB. A closes round two and opens round three. An accidental
        // skip here would be consumed immediately and leave no pending debt.
        m = Fresh();
        Pick(m, 1);
        Check(m.Place(a) && m.Pass() && m.Pass() && m.Seat == 0, "A closes round two");
        Pick(m, 2);
        Check(m.Fortify(a, Beside(m, a)) && m.Turn == 4 && m.Round == 3 && m.Seat == 0 &&
            m.LastSkipped.Count == 0 && !m.SkipsNext(0) && m.Bag.Count == 23 && m.Filled == 1,
            "A defender keeps a back-to-back turn after sacrificing a domino");
        Pick(m, 1);
        Check(m.Place(b) && m.PieceId[7, 8] == 5 && m.Fortified(1) && !m.Fortified(5),
            "The next build belongs to the defender and does not inherit the shield");

        // Seed 1 orders the first three rounds ABC, BCA, CAB.
        m = new Match(new Rules { Width = 25, Height = 25, Players = 3, Rounds = 25, PlagueEnabled = false }, 1);
        Pick(m, 1);
        Check(m.Place(a) && m.Pass() && m.Pass() && m.Pass() && m.Pass() && m.Seat == 0, "Three-seat setup");
        Pick(m, 1);
        var paid = m.Hand;
        int playable = m.PlayableTiles(0);
        Check(!m.Siege(a, b) && !m.Fortify(a, new Cell(8, 8)) && m.TacticSkipCost(a) == 0 &&
            m.Fortify(a, b) && m.Fortified(1) && m.Turn == 6 && m.LastSkipped.Count == 0 &&
            !m.SkipsNext(0) && m.TileCount(0) == 1 && m.Tray(0).Count == 23 && !m.Tray(0).Contains(paid) &&
            m.PlayableTiles(0) == playable - paid.Cells.Length && m.LastPlaced == 0 && m.Board[b.x, b.y] == -1,
            "Fortify spends exactly the adjacent shape without adding material or losing a future placement");
        var held = m.Fork();
        Check(held.Pass() && held.LastSkipped.Count == 0 && held.Seat == 0 && held.Turn == 7 &&
            held.Fortified(1), "The shield owner takes the next scheduled turn");
        Pick(held, 1);
        Check(!held.Fortify(a, b) && held.Bag.Count == 23 && held.Place(b) && held.Fortified(1),
            "Shields persist without stacking, and a rejected second shield leaves the build available");

        Pick(m, 1);
        var pierce = m.Fork();
        Check(m.Seat == 2 && m.Siege(a, c) && m.Filled == 2 && !m.Fortified(1) && m.PieceId[7, 7] == 1 &&
            m.PieceId[8, 7] == 7 && m.SkipCount(2) == 1,
            "Breaking a shield leaves both pieces and costs one skip");
        Check(m.LastSkipped.Count == 0 && m.Seat == 0 && m.Turn == 7,
            "Breaking the shield does not deprive its owner of a response");
        Pick(m, 1);
        Check(m.Fortify(a, b) && m.Fortified(1) && !m.SkipsNext(0) && m.SkipsNext(2),
            "Renewing a broken shield leaves only the attacker's skip in place");

        // B opens round two. C can break B's shield and A can attack the
        // same piece immediately, without a new immunity window for B.
        var follow = new Match(m.Setup, 1);
        Check(follow.Pass(), "Reach B's first placement");
        Pick(follow, 1);
        Check(follow.Place(a) && follow.Pass() && follow.Seat == 1, "B builds and opens the next round");
        Pick(follow, 1);
        Check(follow.Fortify(a, b) && !follow.SkipsNext(1) && follow.Seat == 2, "B shields its piece");
        Pick(follow, 1);
        Check(follow.Siege(a, c) && !follow.Fortified(2) && follow.PieceId[7, 7] == 2, "C breaks B's shield");
        Pick(follow, 1);
        Check(follow.Seat == 0 && follow.Siege(a, b) && follow.TileCount(1) == 0,
            "Another player can immediately attack the exposed piece");

        Check(pierce.CanPierce && pierce.Siege(a, c, pierce: true) && !pierce.Fortified(1) &&
            pierce.TileCount(0) == 0 && pierce.TileCount(2) == 1 && pierce.SkipCount(2) == 2,
            "Piercing removes the whole shielded piece and costs two future turns");
        int spent = pierce.Tray(2).Count, skips = 0;
        while (pierce.Seat != 2)
        {
            Check(pierce.Pass(), "Opponents can play while a pierce is being paid for");
            skips += pierce.LastSkipped.Count(s => s == 2);
            Check(pierce.SkipCount(2) == 2 - skips, "Each scheduled skip reduces the debt by one");
        }
        Check(skips == 2 && !pierce.SkipsNext(2) && pierce.Tray(2).Count == spent,
            "Both skipped turns happen without losing any additional shapes");

        m = new Match(m.Setup, 1);
        Check(m.Pass() && m.Pass() && m.Pass() && m.Seat == 1, "Reach BCA then CAB");
        Pick(m, 1);
        Check(m.Place(a) && m.Pass(), "Set up an end-of-round attack");
        Pick(m, 1);
        Check(m.Siege(a, b) && m.Round == 3 && m.Seat == 2 && m.SkipsNext(0),
            "An attack at the round boundary still costs the next turn");
        Pick(m, 1);
        Check(m.Siege(b, a) && m.Seat == 1 && m.LastSkipped.SequenceEqual(new[] { 0 }) &&
            m.SkipsNext(2) && m.TileCount(0) == 0, "A counterattack leaves both attackers paying their skips");

        m = Fresh();
        Check(!m.Reveal && m.Scout() && m.Reveal && m.Turn == 1 && m.Tray(0).Count == 24, "Scout costs a shape");
        Check(!m.Place(a) && !m.Pass() && !m.Scout(), "Cannot spend twice during reveal");
        m.EndScout();
        Check(!m.Reveal && m.Seat == 1 && m.Tray(0).Count == 24, "Scouting spends the shape and advances play");
        m = new Match(new Rules { Players = 2, Rounds = 2, PlagueEnabled = false }, 9);
        Pick(m, 1); Check(m.Place(a), "Build first wall");
        Pick(m, 1); Check(m.Place(b), "Opponent shares an edge");
        CheckFinalTarget(m, a);
        CheckFinalTarget(m, b);
        Check(Build(m), "First player in the final round builds");
        CheckFinalTarget(m, b);
        CheckFinalTarget(m, a);
        Check(Build(m) && m.Finished && m.Reveal && m.Turn == 4 && m.Filled == 12,
            "The very last turn also requires construction");
        Check(!m.CanAct && !m.Pass() && !m.Scout(), "The result is final");

        foreach (int rounds in new[] { 3, 4 })
        {
            m = new Match(new Rules { Players = 2, Rounds = rounds, PlagueEnabled = false }, 9);
            Pick(m, 1); Check(m.Place(a), "Opening placement");
            Pick(m, 1); Check(m.Place(b), "Set up shielding cost test");
            Check(m.Fortify(b, Beside(m, b)) && !m.SkipsNext(1) && m.Tray(1).Count == rounds - 2,
                "Guard a piece in round two without forfeiting round three");
            var anchor = Beside(m, b);
            bool enough = rounds == 4;
            if (!enough)
            {
                var guarded = m.Fork();
                Check(Build(guarded) && guarded.Seat == 0 && !guarded.SkipsNext(1), "Enter the final round with a defended rival");
                CheckFinalTarget(guarded, b);
                Check(Build(guarded) && guarded.Seat == 1 && guarded.Turn == 5 && guarded.LastSkipped.Count == 0,
                    "Fortifying in the penultimate round preserves the final build");
                Check(Build(guarded) && guarded.Finished && guarded.Fortified(2) && guarded.Tray(1).Count == 0,
                    "Final shield survives its owner's last build");
            }
            Check(m.CanPierce == enough && (m.TacticError(anchor, b, false, pierce: true) == null) == enough &&
                m.Siege(b, anchor, pierce: true) == enough, "Piercing requires at least two future slots");
            if (!enough)
            {
                Check(m.Fortified(2) && m.Siege(b, anchor) && !m.Fortified(2),
                    "With one future slot the player can still break the shield");
                Check(m.FinalRound && m.Seat == 1 && m.LastActionTurn == 4 && m.LastSkipped.SequenceEqual(new[] { 0 }) &&
                    Build(m) && m.Finished, "Only the attacker loses the final slot after breaking a shield");
            }
            else
            {
                Check(m.Round == 3 && m.Seat == 1 && m.LastSkipped.SequenceEqual(new[] { 0 }) &&
                    m.SkipCount(0) == 1 && Build(m) && m.FinalRound && m.Seat == 1 && Build(m) && m.Finished &&
                    m.LastSkipped.SequenceEqual(new[] { 0 }) && m.SkipCount(0) == 0,
                    "Piercing costs two turns while the defender keeps both remaining builds");
            }
        }

        m = new Match(new Rules { Players = 2, Rounds = 3, PlagueEnabled = false }, 9);
        Pick(m, 1); Check(m.Place(a), "Build a target for B");
        Pick(m, 1); Check(m.Place(b), "Build a target for A");
        Check(m.Siege(a, Beside(m, a)) && m.SkipsNext(1) && m.Siege(b, Beside(m, b)) &&
            m.Finished && m.LastActionTurn == 4 && m.LastSkipped.SequenceEqual(new[] { 0, 1 }),
            "Both players can owe their last slots after attacks without receiving a free build");
    }

    static bool Build(Match m, int start = 0)
    {
        for (int i = 0; i < m.Board.Length; i++)
        {
            int pos = (start + i) % m.Board.Length;
            if (m.Place(new Cell(pos % m.Setup.Width, pos / m.Setup.Width))) return true;
        }
        return false;
    }

    static void Exploits()
    {
        foreach (int width in new[] { 4, 16, 25, 64 })
            for (int seed = 1; seed <= 10; seed++)
            {
                var m = new Match(new Rules { Width = width, Height = width, Players = 2, PlagueEnabled = false }, seed);
                // Try to force a scoreless board by repeatedly removing the
                // opponent's first available piece. Every attack leaves material.
                while (!m.Finished)
                {
                    int before = m.Filled;
                    bool moved = false;
                    if (m.Seat == 1 && m.TileCount(0) > 0)
                    {
                        var target = Enumerable.Range(0, m.Board.Length)
                            .Select(i => new Cell(i % width, i / width)).First(p => m.Board[p.x, p.y] == 0);
                        if (Contact(m, target) is Cell anchor) moved = m.Siege(target, anchor);
                        if (!moved && m.CanPass) moved = m.Pass();
                    }
                    Check(moved || Build(m), "Legal construction or siege");
                    Check(m.Filled >= before, "A siege cannot reduce total player material");
                }
                Check(m.Filled > 0 && m.Map.Scores.Sum() > 0, "Forced scoreless draw defeated");
            }
        var shortGame = new Match(new Rules { Width = 8, Height = 8, Players = 2, Rounds = 1, PlagueEnabled = false }, 12);
        Check(shortGame.Place(new Cell(2, 2)), "Open a one-round classic duel");
        var victim = shortGame.PieceCells(1)[0];
        CheckFinalTarget(shortGame, victim);
        Check(shortGame.Place(Beside(shortGame, victim)) && shortGame.Finished && shortGame.TileCount(0) == 3 &&
            shortGame.TileCount(1) == 3, "The second player cannot erase the opener on their only turn");
        var small = new Match(new Rules { Width = 4, Height = 4, PlagueEnabled = false, Players = 16 }, 225);
        for (int i = 0; i < 16; i++)
            Check(small.Seat == i && small.Hand.Cells.Length == 1 && !small.CanUseTactics && Build(small),
                "Crowded one-round games guarantee every seat a placement");
        Check(small.Finished && small.Filled == 16, "Sixteen players finish seed 225");
        // Forced fragmentation: a small number of unconnected gaps can remain
        // after bigger plays. Only a genuinely blocked tray can use the fallback.
        int fallbacks = 0;
        for (int seed = 0; seed < 100; seed++)
        {
            var m = new Match(new Rules { Width = 4, Height = 4, PlagueEnabled = false, Players = 4, Rounds = 2 }, seed);
            var rng = new Random(seed);
            while (!m.Finished)
            {
                if (m.SingleFallback)
                {
                    Check(m.Footprint.Cells.Length == 1 && m.Hand.Cells.Length > 1, "One tile rescue");
                    fallbacks++;
                }
                Check(Build(m, rng.Next(16)), "Crowded board always playable");
            }
        }
        Check(fallbacks > 0, "Exercised no-fit rescue");
        Console.WriteLine("Replayed 40 draw attempts and 101 crowded matches. Single-square rescues: " + fallbacks);
    }

    static void Rounds()
    {
        var original = new Rules { Width = 25, Height = 25, Players = 5, Rounds = 15 };
        var classic = new Match(original, 0);
        Check(classic.Remaining == 75 && classic.Bag.Count == 15, "Original deal, private trays");
        var extremes = new Rules { Width = -9, Height = 900, Players = 200, Rounds = 5000 }.Validated();
        Check(extremes.Width == 8 && extremes.Height == 64 && extremes.Players == 16 && extremes.Deal == 8, "Bounds");
        foreach (var (w, h, players, withBlack, rounds, tiles) in new[]
        {
            (20, 20, 2, true, 50, 150), (20, 20, 2, false, 66, 200),
            (20, 20, 8, true, 12, 38), (8, 8, 2, true, 8, 24),
            (9, 15, 2, true, 16, 51), (4, 4, 2, false, 2, 8),
            (4, 4, 3, false, 1, 5), (4, 4, 16, false, 1, 1)
        })
        {
            var m = new Match(new Rules { Width = w, Height = h, Players = players, PlagueEnabled = withBlack }, 135);
            Check(m.Setup.Deal == rounds && m.Bag.Count == rounds && m.Bag.Sum(p => p.Cells.Length) == tiles,
                "The full deal uses equal trays and whole rounds");
            Check(players * (tiles + (withBlack ? rounds : 0)) == w * h - w * h % players,
                "Only squares that cannot be split equally are unallocated");
        }
        foreach (bool enabled in new[] { false, true })
            foreach (int count in Enumerable.Range(2, 15))
                foreach (var size in new[] { (4, 4), (4, 64), (64, 4), (8, 17), (25, 25), (64, 64) })
                {
                    var m = new Match(new Rules { Width = size.Item1, Height = size.Item2, Players = count, PlagueEnabled = enabled }, count);
                    Check(m.LastGrowth == (enabled ? Plague.Growth.Seed : Plague.Growth.None) &&
                        m.Turn == 0 && m.Map.Plagued == m.LastBlack.Count && (m.Map.Plagued > 0) == enabled,
                        "Only Plague games start with an outbreak before the first move");
                    var originalBag = m.Bag.ToArray();
                    int material = originalBag.Sum(p => p.Cells.Length);
                    Check(material == m.Setup.TilesPerPlayer &&
                        material * count + (enabled ? m.TotalTurns : 0) == m.Board.Length - m.Board.Length % count,
                        "Full coverage includes one square for every scheduled Plague turn");
                    var starters = new HashSet<int>();
                    for (int r = 0; r < m.Setup.Deal; r++)
                    {
                        if (r % count == 0) starters.Clear();
                        int start = m.SeatAt(r * count);
                        Check(starters.Add(start), "No repeated opener in a cycle");
                        if (count > 1 && r > 0) Check(start != m.SeatAt((r - 1) * count), "No consecutive repeat across cycles");
                    }
                    var moves = new int[count];
                    var rng = new Random(count);
                    for (int seat = 0; seat < count; seat++) Check(m.Tray(seat).SequenceEqual(originalBag), "Fair trays");
                    while (!m.Finished)
                    {
                        int turn = m.Turn, actor = m.Seat;
                        Check(moves[actor] == turn / count, "Rotating starter");
                        Check(m.CanUseTactics == !m.FinalRound, "Every seat has the same final-round restriction");
                        Check(m.Bag.Count == m.Setup.Deal - moves[actor] &&
                            m.Filled + m.Map.Plagued < m.Board.Length, "Every turn has room to play");
                        Check(!m.Place(new Cell(-1, 0)) && !m.Siege(new Cell(-1, 0), Cell.zero), "Out of bounds");
                        int empty = m.Filled;
                        var shape = m.Footprint;
                        Check(shape.Cells.Length >= 1 && shape.Cells.Length <= 5, "Piece size");
                        var connected = new HashSet<Cell> { shape.Cells[0] };
                        for (int i = 0; i < 5; i++)
                            foreach (var p in shape.Cells)
                                if (Cell.Sides.Any(d => connected.Contains(p + d))) connected.Add(p);
                        Check(connected.Count == shape.Cells.Length, "Four-connected polyomino");
                        Check(shape.Cells.SequenceEqual(shape.Rotate(true).Rotate(true).Rotate(true).Rotate(true).Cells)
                            && shape.Cells.SequenceEqual(shape.Flip().Flip().Cells), "Shape transformations");
                        if (!m.FinalRound && turn % 7 == 4) Check(m.Pass(), "Pass");
                        else
                        {
                            Check(Build(m, rng.Next(m.Board.Length)), "Auto-selected legal shape");
                            Check(m.Filled == empty + shape.Cells.Length - m.LastConversions.Count, "Place count after conversions");
                            if (!m.Finished)
                            {
                                var p = Enumerable.Range(0, m.Board.Length).Select(i => new Cell(i % m.Setup.Width, i / m.Setup.Width))
                                    .First(q => m.Board[q.x, q.y] >= 0);
                                var off = m.Footprint.Cells[0];
                                Check(!m.Place(new Cell(p.x - off.x, p.y - off.y)), "Overlap rejected");
                            }
                        }
                        moves[actor]++;
                        Check(m.Turn == turn + 1 && m.Tray(actor).Count == m.Setup.Deal - moves[actor], "One action per turn");
                        Check(m.Map.Combined + m.Map.PlagueScore <= m.Board.Length * Unit, "Score cap");
                        Check(m.Map.Plagued == m.Board.Cast<int>().Count(x => x == Plague.Black), "Black count matches board");
                        Check((enabled && !m.Finished) == (m.LastGrowth != Plague.Growth.None),
                            "Only playable Plague turns have a fresh outbreak");
                        int assigned = m.Map.Owner.Cast<int>().Count(x => x != -1) + m.Map.SharedBy.Cast<int>().Count(mask => mask != 0);
                        Check(m.Map.Scores.Sum() + m.Map.PlagueScore == assigned * Unit, "Map matches exact scores");
                    }
                    Check(m.Remaining == 0 && moves.All(k => k == m.Setup.Deal), "Everyone got all their turns");
                    Check(!m.Place(new Cell(0, 0)) && !m.Siege(Cell.zero, Cell.zero) && !m.Fortify(Cell.zero, Cell.zero), "Final board locked");
                    Check(!m.CanAct && !m.CanUseTactics, "Final turn locked");
                }
    }

    static void UI()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Types");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var canvas = new Canvas(bytes.ToArray());
        var app = new Table(canvas) { Seed = 312 };
        void Frame(string key = "", int x = 0, int y = 0, bool click = false, string text = "", float scroll = 0, bool remove = false)
        {
            app.Frame(1600, 900, 2, new InputFrame { X = x, Y = y, Key = key, Click = click, Text = text, Wheel = scroll, RightClick = remove });
            Check(canvas.Count > 0 && canvas.Count % 6 == 0, "Valid mesh");
        }
        void Tap(int x, int y) => Frame("", x, y, true);
        Check(app.Options.PlagueEnabled, "Plague starts on");
        Tap(148, 567); Tap(148, 567); Tap(148, 567);
        Tap(340, 626);
        Check(app.Options.Players == 2 && app.Options.Width == 8 && app.Options.Height == 8, "Two-seat minimum via controls");
        Tap(288, 565);
        Check(app.Options.Players == 3 && app.Options.Width * app.Options.Height >= 96, "More players reserve more space");
        Tap(220, 420); Frame(text: "25"); Frame("Tab"); Frame(text: "25"); Frame("Tab"); Frame(text: "5"); Frame("Enter");
        Tap(450, 568); Tap(655, 325); Frame(text: "Alice"); Frame("Enter"); Frame("Escape");
        Check(app.Settings().Contains("Alice"), "Name editing");
        var cfg = app.Settings();
        app = new Table(canvas) { Seed = 312 };
        app.Restore(cfg);
        Check(app.Settings() == cfg, "Preference round trip");
        Tap(318, 673);
        var m = app.Game;
        Check(m != null && m.Remaining == 155 && m.Setup.TilesPerPlayer == 94, "Start a full automatic deal using mouse");
        var opening = m.LastBlack.ToArray();
        Check(opening.Length == 1 && m.LastGrowth == Plague.Growth.Seed, "Visible Plague opener");
        Tap(525, 36); Tap(788, 443);
        Check(m.Turn == 0 && m.Map.Plagued == opening.Length && m.LastBlack.SequenceEqual(opening),
            "Opening Plague help does not advance");
        Frame("Escape");
        Tap(1364, 62); Tap(788, 443); Check(m.Turn == 0, "Pause blocks clicks"); Frame("Escape");
        Tap(1526, 563); Tap(1265, 239); Check(m.Selected == 9, "Tray navigation");
        Frame("E"); Frame("F"); var hand = m.Hand;
        Frame("T"); Frame("Escape"); Frame("P"); Tap(614, 568);
        Check(m.Turn == 0 && !m.Scouting && m.Hand == hand && m.Selected == 9 && m.LastBlack.SequenceEqual(opening),
            "Cancelling scout or pass keeps the selected piece and the current outbreak");
        var originalMap = m.Map;
        Tap(788, 443);
        Frame("P"); Frame("T"); Frame("E"); Frame("1"); Frame("X");
        Check(m.Turn == 0 && m.Map == originalMap && m.Hand == hand && m.Selected == 9 && m.Filled == 0 &&
            m.LastBlack.SequenceEqual(opening), "The pinned preview locks the selected action and keeps the Plague still");
        Tap(1384, 825);
        Check(m.Turn == 0 && m.Hand == hand && m.Selected == 9 && m.Map == originalMap && m.LastBlack.SequenceEqual(opening),
            "Cancel preserves orientation, selection and the opening outbreak");
        Tap(788, 443); Frame("F1"); Frame("Enter");
        Check(m.Turn == 0 && !m.Reveal, "Closing help with Enter never confirms a placement");
        Frame("Enter");
        Check(m.Turn == 1 && m.Filled == hand.Cells.Length, "Confirm the preview once");
        Frame("", 788, 443, remove: true);
        Check(m.Turn == 1 && m.Filled > 0, "Right-click alone cannot commit a siege");
        Frame("U"); Frame("Undo");
        Check(m.Turn == 1 && m.Filled == hand.Cells.Length, "Old shortcuts cannot reverse a confirmed move");
        Frame("T"); Frame("Enter"); Tap(640, 350);
        Check(m.Turn == 2 && m.Scouting && m.Filled == hand.Cells.Length, "Scout blocks clicks");
        Frame("T"); Frame("U"); Check(!m.Scouting && m.Turn == 2, "Scouting locked");
        Frame("P"); Frame("Enter"); Check(m.Turn == 3 && m.Filled == hand.Cells.Length, "Confirm pass");
        for (int i = 0; i < 15; i++) Frame("", 788, 443, scroll: 1);
        Frame("Left"); Frame("Up"); Frame("R");
        Tap(1364, 62); Tap(745, 557); Tap(942, 541);
        Check(app.Game == null, "Return to setup");
        Tap(452, 271);
        Check(!app.Options.PlagueEnabled, "Switch off Plague");
        var classic = app.Settings();
        app = new Table(canvas) { Seed = 312 };
        app.Restore(classic);
        Check(!app.Options.PlagueEnabled, "Saved classic mode");
        var old = new Table(canvas);
        old.Restore("4|4|1|1|1|" + string.Join("|", Enumerable.Repeat("Player", 16)));
        Check(old.Options.Players == 2 && old.Options.Width == 8 && old.Options.Height == 8 &&
            old.Options.Deal == 4 && old.Options.PlagueEnabled, "Migrate solo settings");
        app.Options.Width = 4; app.Options.Height = 4; app.Options.Players = 16;
        Frame("Enter");
        int first = app.Game.OpeningSeat;
        Frame("P"); Frame("T"); Frame("X"); Frame("G");
        Check(app.Game.Turn == 0 && !app.Game.Reveal, "No pass, scout or targetless tactics in final round");
        for (int i = 0; i < 16; i++)
        {
            Tap(516 + 181 * (i % 4), 171 + 181 * (i / 4));
            Check(app.Game.Turn == i && !app.Game.Finished, "Even a final build needs confirmation");
            Frame("Enter");
        }
        Check(app.Game.Finished && app.Game.PlayersWin && app.Game.Map.Plagued == 0, "UI fills crowded classic board");
        Tap(1020, 783);
        Check(app.Game.Turn == 0 && app.Game.OpeningSeat == (first + 1) % 16, "Rematch changes opener");
        foreach (string shortcut in new[] { "G", "X", "RightClick" })
        {
            app = new Table(canvas) { Seed = 312 };
            app.Options.Players = 2;
            app.Options.Rounds = 2;
            app.Options.PlagueEnabled = false;
            Frame("Enter");
            m = app.Game;
            Pick(m, 1); Tap(765, 420); Frame("Enter");
            Pick(m, 1); Tap(811, 420); Frame("Enter");
            bool defend = shortcut == "G";
            var target = m.PieceCells(defend ? 2 : 1)[0];
            var pivot = Beside(m, target) + m.Footprint.Pivot;
            if (shortcut == "RightClick") Frame("", 765, 420, remove: true);
            else { Frame(shortcut); Tap(defend ? 811 : 765, 420); }
            Tap((int)(788 + (pivot.x - 7.5) * 45.25), (int)(443 + (pivot.y - 7.5) * 45.25));
            Frame("Enter");
            Check(m.Turn == 3 && m.Filled == 7 && !m.Fortified(2) && m.PieceId[7, 7] == 1,
                $"Final-round {shortcut} cannot replace construction with a tactic");
        }
        foreach (bool pierce in new[] { false, true })
        {
            app = new Table(canvas) { Seed = 312 };
            app.Options.Players = 2;
            app.Options.Rounds = 10;
            app.Options.PlagueEnabled = false;
            Frame("Enter");
            m = app.Game;
            Pick(m, 1); Tap(765, 420); Frame("Enter");
            Pick(m, 1); Tap(811, 420); Frame("Enter");
            Pick(m, 1); Frame("G"); Tap(811, 420);
            Check(m.Turn == 2 && !m.Fortified(2), "Fortify waits for placement");
            Tap(856, 420);
            Check(!m.Fortified(2) && m.Turn == 2, "No shield before confirmation");
            Frame("Enter");
            Check(m.Fortified(2) && m.Turn == 3 && m.Filled == 2 && !m.SkipsNext(m.LastActor) &&
                m.Tray(m.LastActor).Count == 8, "Fortify through the board without losing the next turn");
            Pick(m, 1); Frame("X"); Tap(811, 420); Tap(811, 465);
            Check(m.Turn == 3 && m.Filled == 2 && m.Fortified(2), "Attacking a shield asks for the cost before spending");
            Frame("Enter"); Tap(1384, 755);
            Check(m.Turn == 3 && m.Fortified(2), "A shield attack requires an explicit choice");
            Tap(1384, 620); Frame("Escape");
            Check(m.Turn == 3 && m.Filled == 2 && m.Fortified(2), "Cancelling a shield attack changes nothing");
            Tap(811, 465); Frame(pierce ? "2" : "1");
            Check(m.Turn == 3 && m.Fortified(2), "Choosing a shield attack alone does not commit it");
            Tap(1384, 755);
            Check(m.Turn == 5 && m.Filled == (pierce ? 2 : 3) && !m.Fortified(2) &&
                m.SkipCount(m.LastActor) == (pierce ? 1 : 0) &&
                m.LastSkipped.SequenceEqual(new[] { m.LastActor }) && m.Seat != m.LastActor &&
                !m.SkipsNext(m.Seat), "Shield preview charges only the chosen attack and leaves the defender next");
        }
        app = new Table(canvas) { Seed = 312 };
        app.Options.Width = 64; app.Options.Height = 64; app.Options.Players = 16;
        Frame("Enter"); Frame();
        Check(canvas.Count > 64 * 64 * 6, "All grid cells rendered");
        foreach (var size in new[] { (1024, 768), (1280, 720), (3440, 1440), (1920, 1080) })
        {
            app.Frame(size.Item1, size.Item2, 1, new InputFrame());
            Check(canvas.Vertices.Take(canvas.Count).All(v => float.IsFinite(v.X) && float.IsFinite(v.Y)), "Responsive mesh");
        }
    }

    static void Main(string[] args)
    {
        if (args.Contains("--deals")) { PlagueSimulation.CompareDeals(); return; }
        if (args.Contains("--geometry")) { GeometryBalance.Run(args.Contains("--holdout"), args.Contains("--extended")); return; }
        if (args.Contains("--plague")) { PlagueSimulation.Run(args.Contains("--holdout"), args.Contains("--longest")); return; }
        if (args.Contains("--balance")) { Balance.Run(args.Contains("--compare"), args.Contains("--holdout")); return; }
        Score(); BlackTerritory(); AdjacentTerritory(); OpeningRound(); Combat(); ConsecutiveAttacks();
        Outbreaks(); Forks(); UI(); DesktopGuards(); Exploits(); Rounds();
        Console.WriteLine($"{checks:N0} assertions passed, including 180 full matches, scoring fixtures and UI checks.");
    }
}
