using System;
using System.Collections.Generic;
using System.Linq;
using Strategio;

static partial class Tests
{
    static void DrawSizeBalance()
    {
        int[] FourRoundSizes(bool plague) =>
            new Match(new Rules { Width = 8, Height = 8, Players = 2, Rounds = 4, PlagueEnabled = plague }, 71)
                .Bag.Select(piece => piece.Cells.Length).OrderBy(size => size).ToArray();
        Check(FourRoundSizes(false).SequenceEqual(new[] { 1, 2, 4, 5 }), "Four-round Classic tray unchanged");
        Check(FourRoundSizes(true).SequenceEqual(new[] { 1, 3, 3, 5 }), "Twelve player tiles and a three-tile outbreak in four rounds");

        var rules = new Rules { Width = 10, Height = 10, Players = 2 };
        var six = new Match(rules, 42);
        var seven = new Match(new Rules { Width = 10, Height = 10, Players = 2, Rounds = 7 }, 42);
        // Hold the board and redraw odds constant. The extra three in a
        // six-round deal and the extra one in seven rounds must not skew size.
        var a = new Plague(six.Bag, 42, rules);
        var b = new Plague(seven.Bag, 42, rules);
        Check(a.MeanSize == b.MeanSize && a.SiegeMeanSize == b.SiegeMeanSize,
            "Partial final sets do not change the projected draw size");

        var one = new Shape(new[] { Cell.zero });
        var two = new Shape(new[] { Cell.zero, new Cell(1, 0) });
        var line = new Shape(new[] { Cell.zero, new Cell(1, 0), new Cell(2, 0) });
        var bend = new Shape(new[] { Cell.zero, new Cell(1, 0), new Cell(0, 1) });
        var skew = new Plague(new[] { one, two, line, bend, bend }, 73, rules);
        var sparse = new Plague(new[] { one, line, bend }, 73, rules);
        var board = new int[10, 10];
        for (int x = 0; x < 10; x++)
            for (int y = 0; y < 10; y++) board[x, y] = -1;
        board[5, 5] = Plague.Black;
        int threes = 0, lines = 0, tiles = 0, sparseTiles = 0;
        const int trials = 4096;
        for (int turn = 1; turn <= trials; turn++)
        {
            var draw = skew.Draw(board, turn, 1, 99, out _);
            tiles += draw.Length;
            if (draw.Length == 3)
            {
                threes++;
                var shape = new Shape(draw);
                if (shape.Width == 3 || shape.Height == 3) lines++;
            }
            int size = sparse.Draw(board, turn, 1, 99, out _).Length;
            Check(size == 1 || size == 3, "Missing sizes cannot be drawn");
            sparseTiles += size;
        }
        Check(Math.Abs((double)tiles / trials - a.MeanSize) < .06 &&
            Math.Abs((double)sparseTiles / trials - sparse.MeanSize) < .06,
            "Open-board sizes match equal-size sampling, including a deck without dominoes");
        Check(threes > 0 && Math.Abs((double)lines / threes - 1.0 / 3) < .06,
            "Each original piece in the chosen size has equal odds, including duplicate shapes");
        Check(sparse.Draw(board, 1, 1, 2, out _).Length == 1, "Size cap skips missing bins");
    }

    static void GrowthScaling()
    {
        // Same deck, area and total turns isolate the effect of the shorter side.
        var opening = new Match(new Rules { Width = 20, Height = 20, Players = 2 }, 13);
        var pool = opening.Tray(0).Concat(opening.Tray(1)).ToArray();
        Plague Draws(int w, int h, int players = 2) =>
            new Plague(pool, 13, new Rules { Width = w, Height = h, Players = players });
        var narrow = Draws(10, 40);
        var medium = Draws(16, 25);
        var wide = Draws(20, 20);
        Check(!narrow.SiegeRelief && narrow.MeanSize == narrow.SiegeMeanSize &&
            narrow.MeanSize == Draws(40, 10).MeanSize, "No extra relief through ten squares across");
        Check(narrow.MeanSize > medium.MeanSize && medium.MeanSize > wide.MeanSize &&
            medium.SiegeMeanSize > wide.SiegeMeanSize && wide.SiegeMeanSize < wide.MeanSize,
            "Wider boards reduce normal and post-siege draws");
        Check(Draws(20, 20, 4).SiegeMeanSize > wide.SiegeMeanSize, "Less siege relief at larger tables");
        Check(Math.Abs(opening.ProjectedGrowth - (opening.Remaining - 1) * wide.MeanSize) < 1e-9,
            "Initial projection excludes the already visible outbreak");

        // Every eligible shape fits on the open frontier of a single black tile.
        var board = new int[20, 20];
        for (int x = 0; x < 20; x++)
            for (int y = 0; y < 20; y++) board[x, y] = -1;
        board[10, 10] = Plague.Black;
        const int trials = 8192;
        foreach (bool siege in new[] { false, true })
        {
            double expected = siege ? wide.SiegeMeanSize : wide.MeanSize;
            int total = 0;
            for (int i = 1; i <= trials; i++)
            {
                int size = wide.Draw(board, i + 1, 1, board.Length - 1, out _, siege).Length;
                Check(size >= 1 && size <= 3, "The Plague draws a single shape of at most three squares");
                total += size;
            }
            double measured = (double)total / trials;
            Check(Math.Abs(measured - expected) < .07,
                $"Open-board draw mean {measured:F3}, expected {expected:F3} (siege: {siege})");
            Console.WriteLine($"20x20 {(siege ? "post-siege" : "normal")} draw: {measured:F3} tiles over {trials} samples, projected {expected:F3}.");
        }
    }

    static void SiegeResponses()
    {
        const int seed = 5;
        var target = Cell.zero;
        var neighbor = new Cell(1, 0);
        // In a duel, the second builder also opens the second round. Reverse
        // the roles to let that builder protect a domino before it is hit.
        Match Prepare(int size = 2, int side = 20, bool shield = false, bool classic = false)
        {
            var m = new Match(new Rules { Width = side, Height = side, Players = 2, PlagueEnabled = !classic }, seed);
            Pick(m, shield ? 1 : size);
            if (m.Hand.Width > 1) m.Rotate(true);
            Check(m.Place(target), "First siege fixture");
            Pick(m, shield ? size : 1);
            Check(m.Place(neighbor), "Adjacent siege fixture");
            if (shield)
            {
                Pick(m, 1);
                Check(m.Fortify(neighbor, Beside(m, neighbor)) && m.Fortified(2), "Shield the domino");
            }
            Pick(m, 5);
            return m;
        }

        var m = Prepare();
        var initial = new Match(m.Setup, seed);
        var draws = new Plague(initial.Tray(0).Concat(initial.Tray(1)), seed, m.Setup);
        // Recreate the frontier just before the response, independent of
        // Match's choice of the normal or smaller draw distribution.
        void CheckDraw(Match game, bool smaller)
        {
            var board = (int[,])game.Board.Clone();
            foreach (var cell in game.LastBlack) board[cell.x, cell.y] = -1;
            int black = game.Map.Plagued - game.LastBlack.Count;
            for (int t = game.LastActionTurn + 1; t <= game.Turn + 1; t++)
            {
                var expected = draws.Draw(board, t, black, board.Length, out var mode, smaller);
                var actual = game.LastBlack.Where(c => game.PieceId[c.x, c.y] == -t);
                Check((t <= game.Turn || game.LastGrowth == mode) && actual.SequenceEqual(expected),
                    $"Correct Plague response on turn {t} (smaller: {smaller})");
                foreach (var cell in expected) board[cell.x, cell.y] = Plague.Black;
                black += expected.Length;
                // The next two slots after a qualifying attack get relief,
                // even if an automatic skip consumes the second one.
                smaller = smaller && t == game.LastActionTurn + 1 && game.LastPlaced != 0;
            }
        }

        var pass = m.Fork();
        Check(pass.Pass() && !pass.SmallerNextDraw, "Passing does not earn siege relief");
        CheckDraw(pass, false);
        var single = Prepare(size: 1);
        Check(single.Siege(target, Beside(single, target)) && single.Filled == 6 && !single.SmallerNextDraw, "No relief for single tile");
        CheckDraw(single, false);
        var guarded = Prepare(shield: true);
        var pierced = guarded.Fork();
        Check(guarded.Siege(neighbor, Beside(guarded, neighbor)) && !guarded.Fortified(2) && guarded.Filled == 8 &&
            !guarded.SmallerNextDraw && !guarded.Protected(1), "Breaking a shield gives no relief or immunity");
        Check(pierced.Siege(neighbor, Beside(pierced, neighbor), pierce: true) && pierced.Filled == 6 &&
            pierced.TileCount(1) == 0 && pierced.SkipCount(0) == 1, "Piercing the domino counts as an actual hit");
        Check(pierced.LastSkipped.SequenceEqual(new[] { 0, 1 }) && !pierced.Protected(1),
            "The two skipped slots exhaust the victim's one cycle of protection");
        CheckDraw(pierced, true);
        CheckDraw(guarded, false);
        var small = Prepare(side: 10);
        Check(small.Siege(target, Beside(small, target)) && small.Filled == 6 && !small.SmallerNextDraw, "Small boards retain normal draws");
        var classic = Prepare(classic: true);
        Check(classic.Siege(target, Beside(classic, target)) && classic.Filled == 6 && !classic.SmallerNextDraw &&
            classic.ProjectedGrowth == 0 && classic.Map.Plagued == 0 && classic.LastGrowth == Plague.Growth.None,
            "Classic siege never triggers the Plague");

        var large = initial.Fork();
        Pick(large, 5);
        var edge = large.Hand.Cells.OrderByDescending(p => p.x).First();
        Check(large.Place(Cell.zero), "Five-tile target");
        Pick(large, 1);
        Check(large.Place(edge + new Cell(1, 0)), "Foothold beside the five-tile target");
        Pick(large, 5);
        Check(large.Siege(edge, Beside(large, edge)) && large.Filled == 6 && large.SmallerNextDraw, "Larger sieges also trigger relief");

        double before = m.ProjectedGrowth;
        var anchor = Beside(m, target);
        Check(m.Siege(target, anchor) && m.Filled == 6 && m.SmallerNextDraw, "Domino removal earns two smaller draws");
        CheckDraw(m, true);
        double remaining = (m.Remaining - 2) * draws.MeanSize + draws.SiegeMeanSize;
        Check(Math.Abs(m.ProjectedGrowth - remaining) < 1e-9, "Exactly one reduced response remains");
        var branch = m.Fork();
        Check(branch.SmallerNextDraw && branch.ProjectedGrowth == m.ProjectedGrowth, "Fork inherits siege relief");
        Check(m.Undo(m.Approver) && !m.SmallerNextDraw && m.ProjectedGrowth == before &&
            m.Siege(target, anchor) && m.LastBlack.SequenceEqual(branch.LastBlack), "Undo and replay the initial response");
        Check(branch.Pass() && branch.SkipsNext(1) && !branch.SmallerNextDraw && m.SmallerNextDraw,
            "Only the fork consumes relief while the skip is pending");
        CheckDraw(branch, true);
        Check(m.Pass() && !m.SmallerNextDraw && m.LastBlack.SequenceEqual(branch.LastBlack) &&
            Math.Abs(m.ProjectedGrowth - (m.Remaining - 1) * draws.MeanSize) < 1e-9, "Relief expires after one following draw");
        Check(m.Undo(m.Approver) && m.SmallerNextDraw && m.Pass() && m.LastBlack.SequenceEqual(branch.LastBlack),
            "Undo and replay the follow-up response");
        Check(m.Pass() && m.LastSkipped.SequenceEqual(new[] { 1 }) && !m.SmallerNextDraw, "No third reduced draw");
        CheckDraw(m, false);
    }

    static void PlagueTactics()
    {
        var m = new Match(new Rules { Width = 20, Height = 20, Players = 2 }, 9);
        Check(m.Turn == 0 && m.LastBlack.Count == 3 && m.SizeOf(-1) == 3 && !m.Fortified(-1),
            "Seed an unshielded black triomino");
        var target = m.LastBlack[0];
        var attack = m.Fork();
        Pick(attack, 3);
        var first = Beside(attack, target);
        Check(attack.Siege(target, first) && !attack.PieceId.Cast<int>().Contains(-1) && attack.TileCount(0) == 3 &&
            attack.LastGrowth == Plague.Growth.Seed && attack.LastBlack.Count is >= 1 and <= 3 &&
            attack.LastBlack.All(c => attack.PieceId[c.x, c.y] == -2) && !attack.Fortified(-2) &&
            attack.Map.Plagued == attack.LastBlack.Count, "After elimination the next slot receives an unshielded seed");
        var respawn = attack.LastBlack.ToArray();
        Check(attack.Undo(attack.Approver) && attack.PieceId.Cast<int>().SequenceEqual(m.PieceId.Cast<int>()) &&
            attack.LastBlack.SequenceEqual(m.LastBlack) && attack.Siege(target, first) && !attack.CanUndo &&
            attack.LastBlack.SequenceEqual(respawn), "Undo restores the original black shape and replay repeats its reseed");
        Pick(attack, 3);
        var next = respawn[0];
        Check(attack.Siege(next, Beside(attack, next)) && attack.LastSkipped.SequenceEqual(new[] { 1, 0 }) &&
            attack.SizeOf(-3) is >= 1 and <= 3 && !attack.Fortified(-3) &&
            attack.PieceCells(-4).Any(c => Cell.Sides.Any(d => attack.PieceCells(-3).Contains(c + d))),
            "Elimination just before a skip reseeds during the skip, then spreads contiguously");

        Check(m.Pass() && m.LastGrowth == Plague.Growth.Spread, "Two adjacent black shapes");
        var other = m.LastBlack[0];
        var original = m.PieceId.Cast<int>().ToArray();
        var defense = m.Fork();
        Pick(defense, 1);
        var anchor = Beside(defense, target);
        Check(!defense.Siege(target, anchor) && defense.Fortify(target, anchor) && defense.Fortified(-1),
            "A single tile can reinforce a black triomino but cannot remove it");
        Check(defense.Turn == 3 && defense.LastPlaced == 0 && defense.Filled == 0 && defense.LastSkipped.SequenceEqual(new[] { 1 }) &&
            defense.PieceCells(-3).Count > 0 && defense.PieceCells(-4).Count > 0 &&
            defense.LastBlack.SequenceEqual(defense.PieceCells(-3).Concat(defense.PieceCells(-4))),
            "Both the skipped slot and the next playable turn start with growth");
        Check(defense.Undo(defense.Approver) && !defense.Fortified(-1) && defense.PieceId.Cast<int>().SequenceEqual(original) &&
            defense.Fortify(target, anchor), "Undo restores a black target and both growth steps");
        Pick(defense, 3);
        var counter = Beside(defense, target);
        var durable = defense.Fork();
        Check(durable.Pass() && durable.Pass() && durable.Seat == 1 && durable.Fortified(-1) &&
            durable.Pass() && durable.Fortified(-1), "A black shield persists when its reinforcing player acts again");
        var direct = defense.Fork();
        Check(!defense.Fortify(target, counter) && defense.Siege(target, counter) && !defense.Fortified(-1) &&
            defense.PieceCells(-1).All(p => defense.PieceId[p.x, p.y] == -1) && !defense.SmallerNextDraw,
            "The black shield cannot stack and an ordinary siege breaks only the shield");
        Check(defense.Undo(defense.Approver) && defense.Fortified(-1), "Undo restores a broken black shield");
        Check(direct.Siege(target, counter, pierce: true) && !direct.Fortified(-1) && !direct.PieceId.Cast<int>().Contains(-1) &&
            direct.SkipCount(0) == 1 && !direct.SmallerNextDraw, "Piercing a black piece costs two skips and gives no growth discount");

        Check(m.Pass() && m.LastGrowth == Plague.Growth.Spread, "Advance to the next round");
        Pick(m, 3);
        Check(m.Siege(target, Beside(m, target)) && !m.SmallerNextDraw && m.SkipsNext(1) &&
            m.PieceCells(-2).All(p => m.PieceId[p.x, p.y] == -2) && !m.PieceId.Cast<int>().Contains(-1),
            "Remove just the targeted black shape without a siege growth discount");
        Pick(m, 1);
        var prior = m.PieceId.Cast<int>().ToArray();
        var guard = Beside(m, other);
        Check(m.Fortify(other, guard) && m.Fortified(-2) && m.LastSkipped.SequenceEqual(new[] { 0, 1 }) &&
            m.Turn == 6 && m.LastActionTurn == 4 && m.LastPlaced == 0 && !m.SkipsNext(0) && !m.SkipsNext(1) &&
            m.Tray(0).Count == m.Setup.Deal - 2 && m.Tray(1).Count == m.Setup.Deal - 2,
            "Consecutive skips use the scheduled order and neither takes another shape");
        Check(Enumerable.Range(5, 3).All(t => m.SizeOf(-t) is >= 1 and <= 3) &&
            m.LastBlack.SequenceEqual(Enumerable.Range(5, 3).SelectMany(t => m.PieceCells(-t))),
            "One capped outbreak per slot, including both skipped seats");
        Check(m.Undo(m.Approver) && m.Turn == 3 && !m.SkipsNext(0) && m.SkipsNext(1) &&
            !m.Fortified(-2) && m.PieceId.Cast<int>().SequenceEqual(prior),
            "Undo restores the previous pending action and clears all three outbreaks");

        var guards = new Match(new Rules { Width = 20, Height = 20, Players = 2, Rounds = 4 }, 9);
        foreach (int cost in new[] { 1, 1, 3, 3, 3 })
        {
            Pick(guards, cost);
            Check(guards.Pass(), "Keep a five-tile shape for the final round");
        }
        var black = guards.LastBlack[0];
        Pick(guards, 3);
        Check(guards.Fortify(black, Beside(guards, black)) && guards.LastSkipped.SequenceEqual(new[] { 1 }) &&
            guards.FinalRound && guards.Seat == 0, "A penultimate Plague reinforcement skips its owner's final turn");
        CheckFinalTarget(guards, black);
        CheckFinalTarget(guards, guards.LastBlack.Last());
        Check(Build(guards) && guards.Finished && guards.Fortified(-6), "Final builds leave the black shield intact");

        // AB BA AB BA. Azure's attack on slot 5 forfeits slot 8, so the
        // final outbreak must happen after Crimson's last placement on 7.
        var late = new Match(new Rules { Width = 20, Height = 20, Players = 2, Rounds = 4 }, 9);
        Pick(late, 5);
        Check(late.Pass(), "Opening pass");
        Pick(late, 1);
        Check(late.Place(Cell.zero) && late.Pass(), "Place an unshielded target");
        Pick(late, 3);
        Check(late.Pass() && late.Seat == 0 && late.Turn == 4, "Reach the penultimate round");
        Pick(late, 3);
        Check(late.Siege(Cell.zero, Beside(late, Cell.zero)) && late.Pass() && late.SkipsNext(0),
            "An attack can forfeit the last slot of the match");
        int before = late.Map.Plagued;
        Check(Build(late) && late.Finished && late.LastActionTurn == 7 && late.LastSkipped.SequenceEqual(new[] { 0 }) &&
            late.LastBlack.Count > 0 && late.LastBlack.SequenceEqual(late.PieceCells(-8)) &&
            late.Map.Plagued == before + late.LastBlack.Count && late.ProjectedGrowth == 0,
            "The skipped final slot gets exactly one outbreak and contributes to the final score");
    }

    static void Outbreaks()
    {
        DrawSizeBalance();
        GrowthScaling();
        SiegeResponses();
        PlagueTactics();
        const int black = Plague.Black;
        var grid = new int[8, 8];
        for (int x = 0; x < 8; x++)
            for (int y = 0; y < 8; y++) grid[x, y] = -1;
        grid[3, 3] = black;
        grid[3, 4] = grid[3, 2] = 0;
        grid[2, 3] = grid[4, 3] = 1;
        var split = new Territory(grid, 2);
        Check(split.Enclosed[3, 3] && split.Owner[3, 3] == black && split.SharedBy[3, 3] == 0 &&
            split.Plagued == 1 && split.Scores.SequenceEqual(new[] { 2 * Unit, 2 * Unit }), "Black excluded from split pocket");
        grid[2, 3] = 0;
        var pocket = new Territory(grid, 2);
        Check(pocket.Combined == 4 * Unit && pocket.Plagued == 1 && pocket.Owner[3, 3] == black, "Majority cannot claim black");
        grid[3, 3] = -1; grid[3, 4] = black;
        Check(new Territory(grid, 2).Enclosed[3, 3], "Black tiles can complete an enclosure");
        grid[3, 3] = black; grid[3, 4] = 0;

        var rules = new Rules { Width = 8, Height = 8, Players = 2 };
        // These final positions would be victories for the players if the
        // engine compared them against the number of black tiles alone.
        foreach (var (seed, team, plague, tiles) in new[] { (13, 15.5m, 15.5m, 14), (194, 18.5m, 20.5m, 16) })
        {
            var match = new Match(rules, seed);
            while (!match.Finished)
                Check(match.Turn < 3 ? match.Pass() : Build(match, seed + 3 * match.Turn), "Territory victory setup");
            Check(match.Map.Combined > match.Map.Plagued * Unit && match.PlagueWins && match.Winners.Length == 0,
                "The Plague wins on its full score including territory");
            Check(match.Map.Combined == team * Unit && match.Map.PlagueScore == plague * Unit && match.Map.Plagued == tiles,
                "Exact tie and fractional lead both defeat the players");
        }
        var singleton = new Shape(new[] { Cell.zero });
        var cleared = new Cell(3, 3);
        grid[3, 3] = -1;
        var reseed = new Plague(new[] { singleton }, 24, rules);
        var fresh = reseed.Draw(grid, 4, 0, 5, out var seeded);
        Check(seeded == Plague.Growth.Seed && fresh.Length == 1 && !fresh[0].Equals(cleared) &&
            grid[fresh[0].x, fresh[0].y] == -1, "After a wipeout a fresh seed can land outside the old enclosure");
        grid[3, 3] = black;
        for (int seed = 0; seed < 1000; seed++)
        {
            var p = new Plague(new[] { singleton }, seed, rules);
            var draw = p.Draw(grid, 2, 1, 5, out var mode);
            Check(mode == Plague.Growth.Contained && draw.Length == 0,
                "A sealed Plague cannot jump to open squares outside its enclosure");
        }
        grid[3, 4] = -1;
        var released = new Plague(new[] { singleton }, 2, rules);
        Check(released.Draw(grid, 3, 1, 5, out var resumed).SequenceEqual(new[] { new Cell(3, 4) }) &&
            resumed == Plague.Growth.Spread, "Opening a wall lets growth resume at the only adjacent vacancy");
        var game = new Match(rules, 123);
        Check(!game.PlayersWin && !game.PlagueWins && game.Winners.Length == 0, "No premature winner");
        var seedCells = game.LastBlack.ToArray();
        Check(game.Turn == 0 && game.LastGrowth == Plague.Growth.Seed && seedCells.Length > 0 &&
            seedCells.All(c => game.PieceId[c.x, c.y] == -1), "The first player sees outbreak one");
        Check(game.Pass() && game.LastGrowth == Plague.Growth.Spread, "Passing advances to the next outbreak");
        var second = game.LastBlack.ToArray();
        Check(game.Undo(game.Approver) && game.Map.Plagued == seedCells.Length && game.LastBlack.SequenceEqual(seedCells),
            "Undo keeps the original actor's visible seed");
        Check(game.Pass() && game.LastBlack.SequenceEqual(second) && !game.CanUndo && !game.Undo(game.Approver),
            "A replay cannot reroll the next outbreak or ask for another undo");
        var target = seedCells[0];
        Pick(game, 1);
        Check(!game.Siege(target, target) && !game.Fortify(target, target) && !game.Place(target) && game.Turn == 1 &&
            game.Map.Plagued == seedCells.Length + second.Length, "Illegal targeting cannot trigger growth");
        Check(game.Scout() && game.Map.Plagued > seedCells.Length + second.Length, "Scouting advances to the next outbreak");
        int scouted = game.Map.Plagued;
        game.EndScout();
        Check(game.Map.Plagued == scouted && !game.CanUndo, "Closing scout does not spread");

        // A siege can open the sole square under a Plague draw. Undo must
        // clear that response before restoring the victim and its piece id.
        bool reclaimed = false;
        for (int seed = 0; seed < 1000 && !reclaimed; seed++)
        {
            var m = new Match(rules, seed);
            var victim = new Cell(3, 3);
            Pick(m, 1);
            if (!m.Place(victim)) continue;
            Pick(m, 1);
            var anchor = new Cell(3, 4);
            var before = m.Board.Cast<int>().ToArray();
            if (!m.Siege(victim, anchor) || m.Board[3, 3] != black) continue;
            Check(m.Undo(m.Approver) && m.PieceId[3, 3] == 1 && before.SequenceEqual(m.Board.Cast<int>()),
                "Undo a siege immediately occupied by the Plague");
            Check(m.Siege(victim, anchor) && m.Board[3, 3] == black, "Replay the same siege and growth");
            reclaimed = true;
        }
        Check(reclaimed, "Exercised siege overlap");

        int Mask(Shape shape) => shape.Cells.Sum(p => 1 << (5 * p.y + p.x));
        int wins = 0, equal = 0, defeats = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var m = new Match(rules, seed);
            var deck = new HashSet<int>();
            foreach (var piece in m.Bag)
            {
                Shape shape = piece;
                for (int i = 0; i < 4; i++)
                {
                    deck.Add(Mask(shape));
                    deck.Add(Mask(shape.Flip()));
                    shape = shape.Rotate(true);
                }
            }
            var infected = new HashSet<Cell>();
            while (!m.Finished)
            {
                int turn = m.Turn;
                var growth = m.LastBlack;
                Check(growth.Count == 0 ? m.LastGrowth == Plague.Growth.Contained :
                    growth.Count <= 3 && deck.Contains(Mask(new Shape(growth))), "Entire eligible shape drawn from deck");
                bool touches = growth.Any(p => Cell.Sides.Any(side => infected.Contains(p + side)));
                Check(turn == 0 ? m.LastGrowth == Plague.Growth.Seed :
                    growth.Count == 0 || touches && m.LastGrowth == Plague.Growth.Spread,
                    "Every non-opening outbreak is contiguous with surviving black pieces");
                foreach (var cell in growth) Check(infected.Add(cell) && m.PieceId[cell.x, cell.y] == -(turn + 1),
                    "Every outbreak receives a distinct piece ID without overlap");
                Check(infected.Count == m.Map.Plagued && infected.All(p => m.Board[p.x, p.y] == black &&
                    m.Map.Owner[p.x, p.y] == black && m.Map.SharedBy[p.x, p.y] == 0 && m.PieceId[p.x, p.y] < 0), "Black pieces score exclusively for Plague");
                Check(m.Tray(0).Count + m.Tray(1).Count == m.Remaining, "No extra shapes taken from people");
                Check(Build(m, seed + turn * 3), "Legal turn");
            }
            Check(m.LastGrowth == Plague.Growth.None && m.LastBlack.Count == 0 && m.Map.Plagued == infected.Count &&
                m.ProjectedGrowth == 0, "No additional outbreak after the last scheduled turn");
            long difference = m.Map.Combined - m.Map.PlagueScore;
            Check(m.PlayersWin == (difference > 0) && m.PlagueWins == (difference <= 0), "Plague wins equal totals after the last action");
            var winners = Enumerable.Range(0, 2).Where(i => difference > 0 && m.Map.Scores[i] == m.Map.Scores.Max());
            Check(m.Winners.OrderBy(i => i).SequenceEqual(winners), "Collective survival before individual victory");
            if (m.PlagueWins) defeats++;
            if (m.PlayersWin) wins++;
            if (difference == 0) equal++;
        }
        Check(wins > 0 && defeats > 0 && equal > 0, "All outcomes exercised");

        foreach (int players in new[] { 2, 4, 8, 16 })
        {
            var m = new Match(new Rules { Width = 8, Height = 8, Players = players, Rounds = int.MaxValue }, players);
            Check(m.Board.Length >= 32 * players && m.Setup.Deal == m.Setup.MaxRounds, "Safe custom limits");
            while (!m.Finished)
            {
                Check(Build(m), "Maximum-length build");
                int outstanding = Enumerable.Range(0, players).Sum(seat => m.Tray(seat).Sum(shape => shape.Cells.Length));
                Check(m.Filled + m.Map.Plagued + outstanding + Math.Max(0, m.Remaining - 1) <= m.Board.Length, "Space for future actions");
            }
        }
        Console.WriteLine($"Minimum-board outcomes in 200 matches: {wins} human victories, {defeats} Plague victories including {equal} on equal totals.");
    }
}
