using System.Linq;
using Strategio;

static partial class Tests
{
    static void ConsecutiveAttacks()
    {
        static Match Start(int side, int rounds) => new Match(new Rules
            { Width = side, Height = side, PlagueEnabled = false, Players = 3, Rounds = rounds },
            24, Match.DrawOpeningSeat(24, 3));
        static void Build(Match game, int seat, int size, int x, int y)
        {
            Pick(game, size);
            Check(game.Seat == seat && game.Place(new Cell(x, y)), "Build the three-player position");
        }

        // All pieces are singletons. B builds twice, then C and A each
        // remove a different B piece in consecutive slots of round two.
        var m = Start(6, 12);
        Build(m, 0, 1, 1, 5);
        Build(m, 1, 1, 1, 1);
        Build(m, 2, 1, 5, 5);
        Build(m, 1, 1, 3, 1);
        Check(m.Seat == 2 && m.Siege(new Cell(1, 1), new Cell(1, 0)) && m.Turn == 5 &&
            m.TileCount(1) == 1 && m.PieceId[1, 1] == 0 && m.SkipsNext(2), "C removes B's first piece");
        var second = new Cell(3, 1);
        var beside = new Cell(3, 0);
        Check(m.Seat == 0 && m.LastActor == 2 && m.TargetError(second, false) == null &&
            m.TacticError(beside, second, false) == null && m.Siege(second, beside) && m.LastActionTurn == 6 &&
            m.TileCount(1) == 0 && m.PieceId[3, 1] == 0 && m.Board[1, 0] == 2 && m.Board[3, 0] == 0,
            "A can immediately remove B's second piece before B can respond");

        // A pierces a shield and owes two turns. B and C attack A on
        // consecutive turns, then all three players pay a skipped turn.
        m = Start(12, 8);
        Build(m, 0, 1, 5, 8);
        Build(m, 1, 2, 0, 0);
        Build(m, 2, 1, 5, 2);
        Build(m, 1, 3, 0, 3);
        Pick(m, 1);
        Check(m.Fortify(new Cell(5, 2), new Cell(6, 2)) && !m.SkipsNext(2), "Set up a shield");
        Build(m, 0, 2, 2, 0);
        Pick(m, 2);
        Check(m.Seat == 2 && m.Turn == 6 && m.Fortified(3) && m.Pass(),
            "C retains the turn after fortifying, leaving the shield for A's later pierce");
        Build(m, 0, 3, 7, 0);
        Build(m, 1, 3, 10, 0);
        Pick(m, 5);
        var target = new Cell(5, 3);
        var anchor = new Cell(3, 3);
        Check(m.Siege(new Cell(5, 2), target, pierce: true) && m.SkipCount(0) == 2, "A owes two turns");
        Pick(m, 5);
        Check(m.Siege(new Cell(5, 8), new Cell(5, 9)) && m.Turn == 11, "B hits the singleton");
        Pick(m, 5);
        var branch = m.Fork();
        Check(branch.Seat == 2 && branch.Siege(target, anchor) && branch.TileCount(0) == 5 &&
            branch.LastActionTurn == 12 && branch.Turn == 15 && branch.LastSkipped.SequenceEqual(new[] { 1, 2, 0 }) &&
            branch.SkipCount(0) == 1, "C removes A's five-tile piece and all three skip costs advance");
        Check(m.Turn == 11 && m.PieceId[5, 3] == 10 && m.PieceId[5, 8] == 0 &&
            m.TileCount(0) == 10 && m.SkipCount(0) == 2 && m.SkipCount(1) == 1 && m.SkipCount(2) == 0,
            "The fork leaves B's hit, C's target and all pending skips intact");
        Check(m.Siege(target, anchor) && SamePosition(m, branch) && m.Seat == m.LastActor,
            "Committing the follow-up advances through the same skips back to C");
    }
}
