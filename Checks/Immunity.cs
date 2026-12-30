using Strategio;

static partial class Tests
{
    static void Immunity()
    {
        static Match Start(int rounds, int seed) => new Match(new Rules
            { Width = 12, Height = 12, PlagueEnabled = false, Players = 3, Rounds = rounds },
            seed, Match.DrawOpeningSeat(seed, 3));
        static void Build(Match game, int seat, int size, int x, int y)
        {
            Pick(game, size);
            Check(game.Seat == seat && game.Place(new Cell(x, y)), "Build the three-player position");
        }

        // Slot 11: B removes A's singleton while A owes two skips for a
        // piercing attack. This once blocked C in rounds 4, 5, 6 and 7.
        var m = Start(8, 24);
        Build(m, 0, 1, 5, 8);
        Build(m, 1, 2, 0, 0);
        Build(m, 2, 1, 5, 2);
        Build(m, 1, 3, 0, 3);
        Pick(m, 1);
        Check(m.Fortify(new Cell(5, 2), new Cell(6, 2)), "Set up a shield");
        Build(m, 0, 2, 2, 0);
        Build(m, 0, 3, 7, 0);
        Build(m, 1, 3, 10, 0);
        Pick(m, 5);
        var target = new Cell(5, 3);
        var anchor = new Cell(3, 3);
        Check(m.Siege(new Cell(5, 2), target, pierce: true) && m.SkipCount(0) == 2, "A owes two turns");
        Pick(m, 5);
        Check(m.Siege(new Cell(5, 8), new Cell(5, 9)) && m.Turn == 11, "B hits the singleton");
        foreach (int slot in new[] { 12, 14 })
        {
            Pick(m, 5);
            Check(m.Turn + 1 == slot && m.Seat == 2 && m.CanPlace(anchor) && m.Protected(0) &&
                !m.Siege(target, anchor), "A recent hit still prevents a pile-on");
            if (slot == 12) Build(m, 2, 2, 11, 4);
        }
        var branch = m.Fork();
        Build(m, 2, 3, 0, 6);
        Check(m.Turn == 15 && !m.Protected(0) && m.Seat == m.LastActor && m.Approver != m.Seat &&
            !m.Undo(m.LastActor), "Auto-skips consume the protection window and cannot grant self-approval");
        Pick(m, 5);
        Check(m.Fork().Siege(target, anchor) && branch.Protected(0), "C can now attack in round six");
        var wait = m.Fork();
        Build(wait, 2, 3, 8, 6);
        Build(wait, 1, 4, 10, 9);
        Build(wait, 1, 1, 0, 11);
        Pick(wait, 5);
        Check(wait.Turn == 19 && wait.Seat == 2 && !wait.Protected(0) && wait.Siege(target, anchor),
            "Waiting until round seven also leaves the attack available");
        Check(m.Undo(m.Approver) && m.Protected(0) && m.Turn == branch.Turn && !m.CanUndo,
            "Undo restores the remaining protection window without resetting it");
        Build(m, 2, 3, 0, 6);
        Pick(m, 5);
        Check(!m.Protected(0) && m.Siege(target, anchor), "Replaying cannot extend immunity");

        // A's cheap hit in the penultimate round cannot shield B's large
        // piece from C after B has already responded, even within that round.
        m = Start(4, 0);
        Build(m, 1, 1, 10, 8);
        Build(m, 2, 4, 5, 9);
        Build(m, 0, 2, 0, 0);
        Build(m, 2, 2, 10, 0);
        Build(m, 0, 4, 0, 10);
        Build(m, 1, 5, 4, 4);
        Pick(m, 5);
        Check(m.Siege(new Cell(10, 8), new Cell(9, 6)) && m.Protected(1), "Hit before B's move");
        Build(m, 1, 4, 7, 4);
        Pick(m, 5);
        Check(m.Seat == 2 && !m.Protected(1) && m.Siege(new Cell(4, 4), new Cell(1, 4)),
            "A response ends protection even before the next round");
    }
}
