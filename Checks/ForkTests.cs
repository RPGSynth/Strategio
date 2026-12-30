using System;
using System.Linq;
using System.Threading.Tasks;
using Strategio;

static partial class Tests
{
    static void Forks()
    {
        static bool SamePosition(Match a, Match b, bool lockUndo = false) =>
            a.Turn == b.Turn && a.Seat == b.Seat && a.Filled == b.Filled &&
            a.Scouting == b.Scouting && (a.CanUndo && !lockUndo) == b.CanUndo && a.Selected == b.Selected &&
            a.SingleFallback == b.SingleFallback && a.LastGrowth == b.LastGrowth &&
            a.Board.Cast<int>().SequenceEqual(b.Board.Cast<int>()) &&
            a.PieceId.Cast<int>().SequenceEqual(b.PieceId.Cast<int>()) &&
            a.PieceId.Cast<int>().Distinct().All(id => id == 0 || a.Fortified(id) == b.Fortified(id)) &&
            a.LastBlack.SequenceEqual(b.LastBlack) && a.Map.Scores.SequenceEqual(b.Map.Scores) &&
            a.Map.Plagued == b.Map.Plagued && a.Map.PlagueScore == b.Map.PlagueScore &&
            a.LastSkipped.SequenceEqual(b.LastSkipped) && a.LastActionTurn == b.LastActionTurn &&
            Enumerable.Range(0, a.Setup.Players).All(s => a.SkipCount(s) == b.SkipCount(s) &&
                a.Protected(s) == b.Protected(s) && a.Tray(s).SequenceEqual(b.Tray(s))) &&
            a.Winners.SequenceEqual(b.Winners);

        foreach (bool enabled in new[] { false, true })
        {
            var live = new Match(new Rules { Width = 13, Height = 17, Players = 2, PlagueEnabled = enabled }, 84, 1);
            while (!live.Finished)
            {
                var branch = live.Fork();
                Check(SamePosition(live, branch) && live.Hand.Cells.SequenceEqual(branch.Hand.Cells),
                    "Fork keeps current placement and scores");
                int start = live.Turn * 23;
                int turn = live.Turn, tray = live.Bag.Count;
                Check(Build(branch, start) && live.Turn == turn && live.Bag.Count == tray,
                    "Search leaves live history and hand intact");
                Check(Build(live, start) && SamePosition(live, branch), "Fork reproduces real move and outbreak");
            }
            Check(SamePosition(live, live.Fork()) && !live.Fork().CanAct, "Terminal position remains terminal");
        }

        var root = new Match(new Rules { Width = 25, Height = 25, Players = 2, Rounds = 25 }, 13);
        var victim = new Cell(7, 7);
        Pick(root, 1);
        Check(root.Place(victim), "Fork target");
        Pick(root, 1);
        Check(root.Place(new Cell(7, 8)), "Fork attacker");
        Pick(root, 5);
        root.Rotate(true);
        root.Flip();
        var attack = root.Fork();
        var anchor = Beside(attack, victim);
        Check(attack.Siege(victim, anchor) && attack.Protected(0) && attack.SkipsNext(1), "Fork can siege");
        Check(root.TileCount(0) == 1 && !root.SkipsNext(1) && !root.Protected(0), "Siege stays local");
        var rollback = attack.Fork();
        Check(rollback.Undo(rollback.Approver) && !rollback.Fork().CanUndo && attack.CanUndo,
            "Undo lock copied and isolated");
        Check(SamePosition(root, rollback, lockUndo: true) && rollback.Hand.Cells.SequenceEqual(root.Hand.Cells) &&
            rollback.PieceId[7, 7] == 1 && attack.PieceId[7, 7] <= 0, "Undo preserves orientation and placement IDs");
        Check(rollback.Siege(victim, anchor) && SamePosition(attack, rollback, lockUndo: true) &&
            !rollback.Fork().CanUndo, "Replay reproduces the same outbreak and the replay lock survives a fork");
        var defense = root.Fork();
        var ally = new Cell(7, 8);
        Check(defense.Fortify(ally, Beside(defense, ally)) && defense.Fortified(2) && !root.Fortified(2), "Independent shield");
        Pick(defense, 5);
        var strike = Beside(defense, ally);
        var counter = defense.Fork();
        Check(counter.Siege(ally, strike) && !counter.Fortified(2) && !counter.Protected(1) &&
            counter.PieceId[7, 8] == 2 && defense.Fortified(2), "Breaking a shield stays local to the fork");
        var pierce = defense.Fork();
        Check(pierce.Siege(ally, strike, pierce: true) && pierce.Protected(1) && pierce.TileCount(1) == 0 &&
            pierce.LastSkipped.SequenceEqual(new[] { 0, 1 }) && pierce.SkipCount(0) == 1 && defense.Fortified(2),
            "A pierce spends the first skip immediately and leaves the second pending in this fork");
        var restore = pierce.Fork();
        Check(restore.Undo(restore.Approver) && restore.Fortified(2) && SamePosition(defense, restore, lockUndo: true),
            "Undo restores shield, hit immunity, pending skips and prior outbreaks");
        Check(restore.Siege(ally, strike, pierce: true) && SamePosition(pierce, restore, lockUndo: true),
            "Piercing replay gives the original turn order and Plague draws");
        Check(restore.Pass() && restore.SkipCount(0) == 0 && pierce.SkipCount(0) == 1,
            "The remaining skip belongs to each branch independently");
        var scout = root.Fork();
        Check(scout.Scout() && scout.Fork().Scouting, "Copy scouting state");
        var exit = scout.Fork();
        exit.EndScout();
        Check(scout.Scouting && exit.CanAct && !exit.CanUndo, "Exit scout only in fork");

        var parallel = new Match[32];
        Parallel.For(0, parallel.Length, i =>
        {
            var m = root.Fork(1900 + i % 4);
            if (!SamePosition(root, m)) throw new Exception("Resampling changed the visible start-of-turn growth");
            for (int j = 0; j < 5; j++) m.Pass();
            parallel[i] = m;
        });
        Check(parallel.Select(m => string.Join(",", m.Board.Cast<int>())).Distinct().Count() > 1,
            "Different simulated seeds can yield different future outbreaks");
        for (int i = 0; i < parallel.Length; i++)
        {
            var m = parallel[i];
            Check(SamePosition(m, parallel[i % 4]), "Simulated outbreak reproducible in parallel");
            Check(m.Turn == root.Turn + 5 && m.PieceId[7, 7] == 1 && m.PieceId[7, 8] == 2 &&
                m.Tray(0).All(root.Tray(0).Contains) && m.Tray(1).All(root.Tray(1).Contains) &&
                Enumerable.Range(0, root.TotalTurns).All(t => m.SeatAt(t) == root.SeatAt(t)),
                "Resampling leaves deal, opening order and past actions intact");
        }
        Check(root.Siege(victim, anchor) && SamePosition(root, attack), "Branches cannot change live outcome");
    }
}
