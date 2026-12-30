using System;
using System.Collections.Generic;
using System.Linq;
using Strategio;

static partial class Tests
{
    static void Outbreaks()
    {
        const int black = Plague.Black;
        var grid = new int[8, 8];
        for (int x = 0; x < 8; x++)
            for (int y = 0; y < 8; y++) grid[x, y] = -1;
        grid[3, 3] = black;
        grid[3, 4] = grid[3, 2] = 0;
        grid[2, 3] = grid[4, 3] = 1;
        var split = new Territory(grid, 2);
        Check(split.Enclosed[3, 3] && split.Owner[3, 3] == -1 && split.SharedBy[3, 3] == 0 &&
            split.Plagued == 1 && split.Scores.SequenceEqual(new[] { 2 * Unit, 2 * Unit }), "Black excluded from split pocket");
        grid[2, 3] = 0;
        var pocket = new Territory(grid, 2);
        Check(pocket.Combined == 4 * Unit && pocket.Plagued == 1 && pocket.Owner[3, 3] == -1, "Majority cannot claim black");
        grid[3, 3] = -1; grid[3, 4] = black;
        Check(!new Territory(grid, 2).Enclosed[3, 3], "No free walls");
        grid[3, 3] = black; grid[3, 4] = 0;

        var rules = new Rules { Width = 8, Height = 8, Players = 2 };
        var singleton = new Shape(new[] { Cell.zero });
        int jumps = 0;
        for (int seed = 0; seed < 1000; seed++)
        {
            var p = new Plague(new[] { singleton }, seed, rules);
            var draw = p.Draw(grid, 2, 1, 5, out var mode);
            if (mode == Plague.Growth.Jump)
            {
                jumps++;
                Check(draw.Length == 1 && grid[draw[0].x, draw[0].y] == -1, "Distant landing");
            }
            else Check(mode == Plague.Growth.Contained && draw.Length == 0, "No automatic teleport");
        }
        Check(jumps > 20 && jumps < 80, "Rare jumps when boxed in");
        var game = new Match(rules, 123);
        Check(!game.PlayersWin && !game.PlagueWins && game.Winners.Length == 0, "No premature winner");
        Check(game.Pass() && game.LastGrowth == Plague.Growth.Seed, "Passing still seeds");
        var seedCells = game.LastBlack.ToArray();
        Check(game.Undo(game.Approver) && game.Map.Plagued == 0 && game.LastBlack.Count == 0, "Undo whole turn");
        Check(game.Pass() && game.LastBlack.SequenceEqual(seedCells), "Undo cannot reroll");
        var target = seedCells[0];
        Pick(game, 1);
        Check(!game.Siege(target) && !game.Fortify(target) && !game.Place(target) && game.Turn == 1 &&
            game.Map.Plagued == seedCells.Length, "Black cannot be targeted, overwritten or used to spend turns");
        Check(game.Scout() && game.Map.Plagued > seedCells.Length, "Scouting triggers spread");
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
            if (!m.Place(new Cell(3, 4))) continue;
            var before = m.Board.Cast<int>().ToArray();
            if (!m.Siege(victim) || m.Board[3, 3] != black) continue;
            Check(m.Undo(m.Approver) && m.PieceId[3, 3] == 1 && before.SequenceEqual(m.Board.Cast<int>()),
                "Undo a siege immediately occupied by the Plague");
            Check(m.Siege(victim) && m.Board[3, 3] == black, "Replay the same siege and growth");
            reclaimed = true;
        }
        Check(reclaimed, "Exercised siege overlap");

        int Mask(Shape shape) => shape.Cells.Sum(p => 1 << (5 * p.y + p.x));
        int wins = 0, equal = 0, defeats = 0, outbreaks = 0;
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
                Check(Build(m, seed + turn * 3), "Legal turn");
                var growth = m.LastBlack;
                Check(growth.Count == 0 ? m.LastGrowth == Plague.Growth.Contained :
                    deck.Contains(Mask(new Shape(growth))), "Entire shape drawn from deck");
                bool touches = growth.Any(p => Cell.Sides.Any(side => infected.Contains(p + side)));
                Check(touches == (m.LastGrowth == Plague.Growth.Spread), "Side adjacency except seed or jump");
                if (m.LastGrowth == Plague.Growth.Jump) outbreaks++;
                foreach (var cell in growth) Check(infected.Add(cell), "Never overlap");
                Check(infected.Count == m.Map.Plagued && infected.All(p => m.Board[p.x, p.y] == black &&
                    m.Map.Owner[p.x, p.y] == -1 && m.Map.SharedBy[p.x, p.y] == 0 && m.PieceId[p.x, p.y] == 0), "All black squares permanent and unclaimed");
                Check(m.Tray(0).Count + m.Tray(1).Count == m.Remaining, "No extra shapes taken from people");
            }
            long difference = m.Map.Combined - m.Map.Plagued * Unit;
            Check(m.PlayersWin == (difference > 0) && m.PlagueWins == (difference <= 0), "Plague wins equal totals after last response");
            var winners = Enumerable.Range(0, 2).Where(i => difference > 0 && m.Map.Scores[i] == m.Map.Scores.Max());
            Check(m.Winners.OrderBy(i => i).SequenceEqual(winners), "Collective survival before individual victory");
            if (m.PlagueWins) defeats++;
            if (m.PlayersWin) wins++;
            if (difference == 0) equal++;
        }
        Check(outbreaks > 0 && wins > 0 && defeats > 0 && equal > 0, "All outcomes exercised");

        foreach (int players in new[] { 2, 4, 8, 16 })
        {
            var m = new Match(new Rules { Width = 8, Height = 8, Players = players, Rounds = int.MaxValue }, players);
            Check(m.Board.Length >= 32 * players && m.Setup.Deal == m.Setup.MaxRounds, "Safe custom limits");
            while (!m.Finished)
            {
                Check(Build(m), "Maximum-length build");
                int outstanding = Enumerable.Range(0, players).Sum(seat => m.Tray(seat).Sum(shape => shape.Cells.Length));
                Check(m.Filled + m.Map.Plagued + outstanding + m.Remaining <= m.Board.Length, "Space for future actions");
            }
        }
        Console.WriteLine($"Minimum-board outcomes in 200 matches: {wins} human victories, {defeats} Plague victories including {equal} on equal totals.");
    }
}
