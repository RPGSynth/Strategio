using System;
using System.Linq;
using System.Threading.Tasks;
using Strategio;

static partial class Tests
{
    static bool SamePosition(Match a, Match b) =>
        a.Turn == b.Turn && a.Seat == b.Seat && a.Filled == b.Filled &&
        a.Scouting == b.Scouting && a.Selected == b.Selected &&
        (a.Hand == null ? b.Hand == null : b.Hand != null && a.Hand.Cells.SequenceEqual(b.Hand.Cells)) &&
        a.SingleFallback == b.SingleFallback && a.LastGrowth == b.LastGrowth &&
        a.Board.Cast<int>().SequenceEqual(b.Board.Cast<int>()) &&
        a.PieceId.Cast<int>().SequenceEqual(b.PieceId.Cast<int>()) &&
        a.PieceId.Cast<int>().Distinct().All(id => id == 0 || a.Fortified(id) == b.Fortified(id)) &&
        a.LastBlack.SequenceEqual(b.LastBlack) && a.Map.Scores.SequenceEqual(b.Map.Scores) &&
        a.Map.Plagued == b.Map.Plagued && a.Map.PlagueScore == b.Map.PlagueScore &&
        a.LastConversions.SequenceEqual(b.LastConversions) && a.LastShieldBreaks.SequenceEqual(b.LastShieldBreaks) &&
        a.ProjectedGrowth == b.ProjectedGrowth && Nullable.Equals(a.PendingBreach, b.PendingBreach) &&
        a.LastSkipped.SequenceEqual(b.LastSkipped) && a.LastActionTurn == b.LastActionTurn &&
        a.LastActor == b.LastActor && a.LastPlaced == b.LastPlaced &&
        Enumerable.Range(0, a.Setup.Players).All(s => a.SkipCount(s) == b.SkipCount(s) &&
            a.TileCount(s) == b.TileCount(s) && a.Tray(s).SequenceEqual(b.Tray(s))) &&
        a.Winners.SequenceEqual(b.Winners);

    static void Forks()
    {
        foreach (bool enabled in new[] { false, true })
        {
            var live = new Match(new Rules { Width = 13, Height = 17, Players = 2, PlagueEnabled = enabled }, 84, 1);
            while (!live.Finished)
            {
                var branch = live.Fork();
                Check(SamePosition(live, branch), "Fork keeps current placement and scores");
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
        var original = root.Fork();
        var attack = root.Fork();
        var anchor = Beside(attack, victim);
        Check(attack.Siege(victim, anchor) && attack.TileCount(0) == 0 && attack.SkipsNext(1), "Fork can siege");
        Check(SamePosition(root, original) && root.TileCount(0) == 1 && !root.SkipsNext(1) &&
            root.PieceId[7, 7] == 1 && attack.PieceId[7, 7] <= 0,
            "A siege in a fork preserves the live orientation, placement IDs and turn");
        var defense = root.Fork();
        var ally = new Cell(7, 8);
        Check(defense.Fortify(ally, Beside(defense, ally)) && defense.Fortified(2) && !root.Fortified(2) &&
            !defense.SkipsNext(1) && defense.Tray(1).Count == root.Bag.Count - 1 &&
            defense.PlayableTiles(1) == root.PlayableTiles(1) - 5 && defense.Filled == root.Filled &&
            defense.Turn == root.Turn + 1 && defense.LastBlack.Count == 1,
            "A fork sacrifices the selected five-tile shape, preserving the next turn and advancing the Plague once");
        Pick(defense, 5);
        var strike = Beside(defense, ally);
        var counter = defense.Fork();
        Check(counter.Siege(ally, strike) && !counter.Fortified(2) && counter.Seat == 1 &&
            counter.LastSkipped.SequenceEqual(new[] { 0 }) && !counter.SkipsNext(0) && !counter.SkipsNext(1) &&
            counter.PieceId[7, 8] == 2 && defense.Fortified(2), "Breaking a shield stays local to the fork");
        var pierce = defense.Fork();
        Check(pierce.Siege(ally, strike, pierce: true) && !pierce.Fortified(2) && pierce.TileCount(1) == 0 &&
            pierce.LastSkipped.SequenceEqual(new[] { 0 }) && pierce.SkipCount(0) == 1 && defense.Fortified(2) &&
            pierce.Seat == 1 && !pierce.SkipsNext(1) && pierce.LastBlack.Count == 2,
            "Only the attacker skips and owes another skip, with one outbreak per scheduled turn");
        Check(defense.Siege(ally, strike, pierce: true) && SamePosition(pierce, defense),
            "Committing the piercing attack reproduces the predicted turn order and Plague draws");
        Check(defense.Pass() && defense.Seat == 1 && defense.LastSkipped.Count == 0 &&
            defense.SkipCount(0) == 1 && defense.Pass() && defense.LastSkipped.SequenceEqual(new[] { 0 }) &&
            defense.SkipCount(0) == 0 && pierce.SkipCount(0) == 1,
            "The defender keeps both back-to-back turns and only this branch resolves the second skip");
        var scout = root.Fork();
        Check(scout.Scout() && scout.Fork().Scouting, "Copy scouting state");
        var exit = scout.Fork();
        exit.EndScout();
        Check(scout.Scouting && exit.CanAct && exit.Turn == scout.Turn &&
            exit.LastBlack.SequenceEqual(scout.LastBlack), "Exiting scout in a fork leaves the turn and growth unchanged");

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
