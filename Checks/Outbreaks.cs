using System;
using System.Collections.Generic;
using System.Linq;
using Strategio;

static partial class Tests
{
    static void Schedule()
    {
        foreach (int players in Enumerable.Range(2, 15))
        {
            var rules = new Rules { Width = 24, Height = 24, Players = players };
            var m = new Match(rules, 42);
            int budget = Plague.GrowthBudget(m.Setup);
            int waits = 0;
            while (!m.Finished)
            {
                int expected = (int)Math.Ceiling((m.Turn + 1.0) * budget / m.TotalTurns);
                waits += m.LastWaits;
                Check(m.Map.Plagued == expected && m.ProjectedGrowth == budget - expected &&
                    m.Map.Plagued + waits == m.Turn + 1, "Fixed growth slope through every turn");
                Check(m.FinalRound ? Build(m) : m.Pass(), "Finish scheduled turns");
            }
            Check(m.Map.Plagued == budget && (waits == 0) == (players == 2),
                "Only duels have a growth attempt on every player turn");
        }

        // The second slot at a large table is normally quiet. Only the
        // removal of the final black tile overrides that schedule.
        var table = new Match(new Rules { Width = 24, Height = 24, Players = 16 }, 9);
        var idle = table.Fork();
        Check(idle.Pass() && idle.LastWaits == 1 && idle.Map.Plagued == 1, "A waiting turn keeps the first seed");
        var seed = table.LastBlack.Single();
        Pick(table, 1);
        Check(table.Siege(seed, Beside(table, seed)) && table.LastGrowth == Plague.Growth.Seed &&
            table.Map.Plagued == 1 && table.LastWaits == 0 && table.ProjectedGrowth == idle.ProjectedGrowth,
            "Wiping out the Plague forces a seed without resetting the schedule");
    }

    // The central tile of this L is the newest black square. Its
    // two adjacent wall tiles are closer than every other boundary square.
    static void Containment()
    {
        var rules = new Rules { Width = 8, Height = 8, Players = 2 };
        var board = new int[8,8];
        var ids = new int[8,8];
        var shields = new HashSet<int>();
        for (int x = 0; x < 8; x++)
            for (int y = 0; y < 8; y++)
            {
                ids[x,y] = 1 + x + 8*y;
                if (Math.Abs(x - 3) + Math.Abs(y - 3) <= 2) shields.Add(ids[x,y]);
            }
        board[0,0] = -1;
        board[2,3] = board[3,3] = board[3,4] = Plague.Black;
        ids[2,3] = -1; ids[3,3] = -3; ids[3,4] = -2;
        // A more distant wall has no shield. Proximity takes priority.
        shields.Remove(ids[1,3]);
        foreach (int seed in Enumerable.Range(0, 100))
        {
            var plague = new Plague(seed, rules);
            Cell wall = plague.Draw(board, ids, shields, 4, 3, out var first).Single();
            Check(first == Plague.Growth.BreakShield && (wall.Equals(new Cell(3,2)) || wall.Equals(new Cell(4,3))),
                "Only a closest enclosing tile can be hit, even when shielded");
            var branch = plague.Fork(seed + 777);
            shields.Remove(ids[wall.x,wall.y]);
            Cell second = branch.Draw(board, ids, shields, 5, 3, out var next).Single();
            Check(second.Equals(wall) && next == Plague.Growth.Convert, "Second growth hits the same wall in a search branch");
            board[1,3] = -1;
            var open = plague.Draw(board, ids, shields, 5, 3, out var spread);
            Check(open.Single().Equals(new Cell(1,3)) && spread == Plague.Growth.Spread,
                "A reopened edge cancels a pending conversion");
            board[1,3] = 0;
            shields.Add(ids[wall.x,wall.y]);
        }

        // A 16-seat match has attempts on slots 1, 4 and 7. A wait between
        // the two hits must not make the game reroll an equally close tile.
        var paced = new Plague(32, new Rules { Width = 24, Height = 24, Players = 16 });
        var marked = paced.Draw(board, ids, shields, 4, 3, out var hit).Single();
        Check(hit == Plague.Growth.BreakShield, "Shield absorbs the scheduled attempt");
        shields.Remove(ids[marked.x, marked.y]);
        for (int turn = 5; turn <= 6; turn++)
            Check(paced.Draw(board, ids, shields, turn, 3, out var wait).Length == 0 &&
                wait == Plague.Growth.Waiting && paced.PendingBreach?.Equals(marked) == true,
                "Waiting preserves the broken shield target");
        Check(paced.Fork(45).Draw(board, ids, shields, 7, 3, out var convert).Single().Equals(marked) &&
            convert == Plague.Growth.Convert, "The next attempt converts the marked square");

        // The W seals three tiles in the corner. Fortification consumes the
        // small shape just before the breach. No scoring tile changes hands
        // on the first hit, even if the second draw uses another RNG seed.
        var protectedWall = new Match(rules, 69);
        Check(protectedWall.Pass() && new SelfPlay.Choice(1, 1, 0, 0, 0).Apply(protectedWall) &&
            protectedWall.Map.Plagued == 3 && protectedWall.Filled == 5, "Three black squares behind a W");
        Check(new SelfPlay.Choice(2, 0, 3, 0, 2, 2, 0).Apply(protectedWall) &&
            protectedWall.LastShieldBreaks.SequenceEqual(new[] { new Cell(1, 1) }) &&
            protectedWall.LastBlack.Count == 0 && protectedWall.Filled == 5 && protectedWall.Map.Plagued == 3 &&
            !protectedWall.Fortified(2) && protectedWall.PendingBreach.HasValue, "First hit spends the shield only");
        var retry = protectedWall.Fork(127);
        Check(retry.Pass() && retry.LastConversions.SequenceEqual(protectedWall.LastShieldBreaks) &&
            retry.Map.Plagued == 4 && retry.Filled == 4 && !retry.PendingBreach.HasValue &&
            protectedWall.Board[1, 1] == 1, "Second hit converts exactly the original tile");

        // A single real placement seals the starting tile and is then cut
        // in two. Removing one remnant must never erase the other or black.
        var m = new Match(rules, 69);
        m.Select(1); m.Rotate(false);
        var original = m.Fork();
        Check(m.Place(Cell.zero) && m.LastGrowth == Plague.Growth.Convert && m.LastConversions.Count == 1 &&
            m.Map.Plagued == 2 && m.Filled == 4 && m.TileCount(0) == 4, "One converted square transfers ownership");
        var converted = m.LastConversions[0];
        var tip = converted + converted;
        int small = m.PieceId[tip.x,tip.y], large = m.PieceId[1,1];
        Check(small != large && m.SizeOf(small) == 1 && m.SizeOf(large) == 3 &&
            m.PieceId[converted.x,converted.y] == -2, "A breach splits connected player fragments");
        Check(original.Board[tip.x,tip.y] == -1 && original.Place(Cell.zero) && SamePosition(original,m),
            "Forks convert independently");
        Pick(m,1);
        Check(m.Siege(tip,tip + converted) && m.TileCount(0) == 3 && m.SizeOf(large) == 3 &&
            m.PieceId[converted.x,converted.y] == -2 && original.TileCount(0) == 4, "Only the targeted fragment is removed");
    }
    static void PlagueTactics()
    {
        var m = new Match(new Rules { Width = 20, Height = 20, Players = 2 }, 9);
        Check(m.Turn == 0 && m.LastBlack.Count == 1 && m.SizeOf(-1) == 1 && !m.Fortified(-1),
            "Seed a single unshielded black square");
        var target = m.LastBlack[0];
        var attack = m.Fork();
        Pick(attack, 3);
        var first = Beside(attack, target);
        var predicted = attack.Fork();
        Check(attack.Siege(target, first) && !attack.PieceId.Cast<int>().Contains(-1) && attack.TileCount(0) == 3 &&
            attack.LastGrowth == Plague.Growth.Seed && attack.LastBlack.Count == 1 &&
            attack.LastBlack.All(c => attack.PieceId[c.x, c.y] == -2) && !attack.Fortified(-2) &&
            attack.Map.Plagued == attack.LastBlack.Count && attack.Turn == 1 && !attack.SkipsNext(0),
            "Elimination costs no skip and the next slot receives an unshielded seed");
        var respawn = attack.LastBlack.ToArray();
        Check(predicted.PieceId.Cast<int>().SequenceEqual(m.PieceId.Cast<int>()) &&
            predicted.LastBlack.SequenceEqual(m.LastBlack) && predicted.Siege(target, first) && SamePosition(predicted, attack),
            "Independent attacks on the original black shape produce the same fresh seed");
        Pick(attack, 3);
        var next = respawn[0];
        Check(attack.Siege(next, Beside(attack, next)) && attack.LastSkipped.Count == 0 &&
            attack.Turn == 2 && attack.Seat == 1 && !attack.SkipsNext(1) && attack.LastGrowth == Plague.Growth.Seed &&
            attack.SizeOf(-3) == 1 && !attack.Fortified(-3) &&
            attack.Pass() && attack.LastGrowth == Plague.Growth.Spread &&
            attack.PieceCells(-4).Any(c => Cell.Sides.Any(d => attack.PieceCells(-3).Contains(c + d))),
            "Back-to-back attacks preserve the next seat, reseed once, then spread contiguously");

        Check(m.Pass() && m.LastGrowth == Plague.Growth.Spread, "Two adjacent black shapes");
        var other = m.LastBlack[0];
        var original = m.PieceId.Cast<int>().ToArray();
        var defense = m.Fork();
        Pick(defense, 1);
        var anchor = Beside(defense, target);
        Check(defense.Fork().Siege(target, anchor) && defense.Fortify(target, anchor) && defense.Fortified(-1),
            "One tile can attack or reinforce a black singleton");
        Check(defense.Turn == 2 && defense.LastPlaced == 0 && defense.Filled == 0 && defense.LastSkipped.Count == 0 &&
            defense.Seat == 1 && !defense.SkipsNext(1) && defense.Bag.Count == m.Bag.Count - 1 &&
            defense.PieceCells(-3).Count > 0 && defense.LastBlack.SequenceEqual(defense.PieceCells(-3)),
            "Reinforcing black spends a shape, preserves the next turn and triggers just one draw");
        Check(!m.Fortified(-1) && m.Turn == 1 && m.PieceId.Cast<int>().SequenceEqual(original),
            "The shield and growth stay local to the fork");
        Pick(defense, 3);
        var counter = Beside(defense, target);
        var durable = defense.Fork();
        Check(durable.Seat == 1 && durable.Fortified(-1) &&
            durable.Pass() && durable.Fortified(-1), "A black shield persists when its reinforcing player acts again");
        var direct = defense.Fork();
        Check(!defense.Fortify(target, counter) && defense.Siege(target, counter) && !defense.Fortified(-1) &&
            defense.PieceCells(-1).All(p => defense.PieceId[p.x, p.y] == -1) &&
            defense.Turn == 3 && !defense.SkipsNext(1) && defense.TileCount(1) == 3,
            "The black shield cannot stack and breaking it costs no skip");
        Check(direct.Fortified(-1) && direct.PieceCells(-1).All(p => direct.PieceId[p.x, p.y] == -1),
            "The independent piercing branch retains the shield and original black target");
        Check(direct.Siege(target, counter, pierce: true) && !direct.Fortified(-1) && !direct.PieceId.Cast<int>().Contains(-1) &&
            direct.Turn == 3 && direct.TileCount(1) == 3 && !direct.SkipsNext(1),
            "Piercing a black piece costs no skips and gives no growth discount");

        Check(m.Pass() && m.LastGrowth == Plague.Growth.Spread, "Advance to the next round");
        Pick(m, 3);
        Check(m.Siege(target, Beside(m, target)) && !m.SkipsNext(1) &&
            m.PieceCells(-2).All(p => m.PieceId[p.x, p.y] == -2) && !m.PieceId.Cast<int>().Contains(-1),
            "Remove just the targeted black shape without a siege growth discount");
        Pick(m, 1);
        var prior = m.Fork();
        var guard = Beside(m, other);
        Check(m.Fortify(other, guard) && m.Fortified(-2) && m.LastSkipped.Count == 0 &&
            m.Turn == 4 && m.LastActionTurn == 4 && m.LastPlaced == 0 && !m.SkipsNext(0) && !m.SkipsNext(1) &&
            m.Tray(0).Count == m.Setup.Deal - 2 && m.Tray(1).Count == m.Setup.Deal - 2,
            "Consecutive black tactics preserve both players' future turns");
        Check(m.SizeOf(-5) == 1 && m.LastBlack.SequenceEqual(m.PieceCells(-5)),
            "One capped outbreak after a black fortification");
        Check(prior.Turn == 3 && !prior.SkipsNext(0) && !prior.SkipsNext(1) && !prior.Fortified(-2) &&
            prior.Fortify(other, guard) && SamePosition(m, prior),
            "Independent fortification produces the same next outbreak");

        var guards = new Match(new Rules { Width = 20, Height = 20, Players = 2, Rounds = 4 }, 9);
        foreach (int cost in new[] { 1, 1, 3, 3 })
        {
            Pick(guards, cost);
            Check(guards.Pass(), "Keep a five-tile shape for the final round");
        }
        var black = guards.LastBlack[0];
        Pick(guards, 3);
        Check(guards.Fortify(black, Beside(guards, black)) && guards.Turn == 5 && !guards.SkipsNext(0),
            "A penultimate Plague reinforcement preserves its owner's final turn");
        Pick(guards, 3);
        var pierce = guards.Fork();
        Check(!pierce.CanPierce && pierce.CanPierceTarget(black) && pierce.Siege(black, Beside(pierce, black), pierce: true) &&
            pierce.FinalRound && pierce.Seat == 1 && pierce.Turn == 6 && !pierce.SkipsNext(1) &&
            !pierce.Fortified(-5) && !pierce.PieceId.Cast<int>().Contains(-5) && pierce.TileCount(1) == 3,
            "With only one turn left a player may still pierce a black shield without losing that turn");
        Check(guards.Pass() && guards.FinalRound && guards.Seat == 1 && !guards.CanPierceTarget(black),
            "A black shield cannot be pierced in the build-only final round");
        CheckFinalTarget(guards, black);
        CheckFinalTarget(guards, guards.LastBlack.Last());
        Check(Build(guards) && Build(guards) && guards.Finished && guards.Fortified(-5),
            "Both players get their final builds and leave the black shield intact");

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
        Schedule();
        Containment();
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
        // All of these tables beat the Plague when pooled. Check the exact
        // leader, including a tie decided by the Plague's half of a pocket.
        foreach (var (players, seed, top, plague, winnerCount) in new[]
        {
            (2, 122, 10m, 16m, 0), (2, 27, 13m, 13m, 0), (2, 19, 12.5m, 8m, 2),
            (2, 12, 13.5m, 8.5m, 1), (4, 100, 13.5m, 13.5m, 0), (4, 1, 14.5m, 13m, 1)
        })
        {
            var match = new Match(new Rules { Width = 8, Height = 8, Players = players }, seed);
            while (!match.Finished)
                Check(Build(match, seed + 3 * match.Turn), "Territory victory setup");
            Check(match.Map.Combined > match.Map.PlagueScore && match.Map.TopScore == top * Unit &&
                match.Map.PlagueScore == plague * Unit && (seed != 100 || match.Map.Plagued == 13),
                "Leader and Plague scores include exact fractional territory");
            Check(match.PlagueWins == (winnerCount == 0) && match.Winners.Length == winnerCount &&
                match.Winners.All(i => match.Map.Scores[i] == top * Unit),
                "Only individual leaders strictly ahead of the Plague win");
        }
        var game = new Match(rules, 123);
        Check(!game.PlayersWin && !game.PlagueWins && game.Winners.Length == 0, "No premature winner");
        var seedCells = game.LastBlack.ToArray();
        Check(game.Turn == 0 && game.LastGrowth == Plague.Growth.Seed && seedCells.Length > 0 &&
            seedCells.All(c => game.PieceId[c.x, c.y] == -1), "The first player sees outbreak one");
        var passed = game.Fork();
        Check(passed.Pass() && passed.LastGrowth == Plague.Growth.Spread,
            "Passing advances the schedule");
        var second = passed.LastBlack.ToArray();
        Check(game.Turn == 0 && game.Map.Plagued == seedCells.Length && game.LastBlack.SequenceEqual(seedCells),
            "Simulating a pass preserves the opening seed");
        Check(game.Pass() && SamePosition(game, passed), "The committed pass produces the same outbreak");
        var target = seedCells[0];
        Pick(game, 1);
        Check(!game.Siege(target, target) && !game.Fortify(target, target) && !game.Place(target) && game.Turn == 1 &&
            game.Map.Plagued == seedCells.Length + second.Length, "Illegal targeting cannot trigger growth");
        Check(game.Scout() && game.Map.Plagued == seedCells.Length + second.Length + game.LastBlack.Count &&
            game.LastGrowth == Plague.Growth.Spread,
            "Scouting advances the schedule exactly once");
        int scouted = game.Map.Plagued;
        game.EndScout();
        Check(game.Map.Plagued == scouted && game.Turn == 2 && game.CanAct, "Closing scout does not spread");

        // A siege can open the sole square under a Plague draw. In that case
        // the new black ID must replace the victim's ID only in that branch.
        bool reclaimed = false;
        for (int seed = 0; seed < 1000 && !reclaimed; seed++)
        {
            var m = new Match(rules, seed);
            var victim = new Cell(3, 3);
            Pick(m, 1);
            if (!m.Place(victim)) continue;
            Pick(m, 1);
            var anchor = new Cell(3, 4);
            var branch = m.Fork();
            if (!branch.Siege(victim, anchor) || branch.Board[3, 3] != black) continue;
            Check(m.Board[3, 3] == 0 && m.PieceId[3, 3] == 1 && branch.PieceId[3, 3] < 0,
                "The Plague takes the victim's square only in the attacking branch");
            Check(m.Siege(victim, anchor) && SamePosition(m, branch), "The live siege produces the same black piece ID");
            reclaimed = true;
        }
        Check(reclaimed, "Exercised siege overlap");

        int wins = 0, equal = 0, defeats = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var m = new Match(rules, seed);
            var infected = new HashSet<Cell>();
            while (!m.Finished)
            {
                int turn = m.Turn;
                var growth = m.LastBlack;
                Check(growth.Count == 1, "One black square per duel slot");
                bool touches = growth.Any(p => Cell.Sides.Any(side => infected.Contains(p + side)));
                Check(turn == 0 ? m.LastGrowth == Plague.Growth.Seed :
                    touches && m.LastGrowth is Plague.Growth.Spread or Plague.Growth.Convert,
                    "Both conversion and spread stay adjacent to existing black squares");
                Check(m.LastConversions.Count == (m.LastGrowth == Plague.Growth.Convert ? 1 : 0) &&
                    m.LastShieldBreaks.Count == 0, "Conversion reports the square taken");
                foreach (var cell in growth) Check(infected.Add(cell) && m.PieceId[cell.x, cell.y] == -(turn + 1),
                    "Every outbreak receives a distinct piece ID without overlap");
                Check(infected.Count == m.Map.Plagued && infected.All(p => m.Board[p.x, p.y] == black &&
                    m.Map.Owner[p.x, p.y] == black && m.Map.SharedBy[p.x, p.y] == 0 && m.PieceId[p.x, p.y] < 0), "Black pieces score exclusively for Plague");
                Check(m.Tray(0).Count + m.Tray(1).Count == m.Remaining, "No extra shapes taken from people");
                Check(Build(m, seed + turn * 3), "Legal turn");
            }
            Check(m.LastGrowth == Plague.Growth.None && m.LastBlack.Count == 0 && m.Map.Plagued == infected.Count &&
                m.ProjectedGrowth == 0, "No additional outbreak after the last scheduled turn");
            long difference = m.Map.Scores.Max() - m.Map.PlagueScore;
            Check(m.PlayersWin == (difference > 0) && m.PlagueWins == (difference <= 0), "Plague beats a tied leader after the last action");
            var winners = Enumerable.Range(0, 2).Where(i => difference > 0 && m.Map.Scores[i] == m.Map.Scores.Max());
            Check(m.Winners.OrderBy(i => i).SequenceEqual(winners), "Winners must individually beat the Plague");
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
        Console.WriteLine($"Minimum-board outcomes in 200 matches: {wins} player victories, {defeats} Plague victories including {equal} on ties with the leader.");
    }
}
