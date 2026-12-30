using System.Collections.Generic;
using System.Linq;
using Strategio;

static partial class Tests
{
    static void AdjacentTerritory()
    {
        // With thirty rounds on this board every legal placement is a
        // singleton. Reproduce the position through actual moves so shields,
        // skips, attacks and undo all exercise the same scoring code.
        var rows = new[]
        {
            ".AAA.BBBB.",
            "A...A....B",
            "A...A.....",
            "A...A....B",
            ".AAAB....B",
            ".....BBBB."
        };
        var match = new Match(new Rules { Width = 10, Height = 6, Players = 2, Rounds = 30, PlagueEnabled = false }, 1);
        var moves = new[] { new Queue<Cell>(), new Queue<Cell>() };
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (rows[y][x] != '.') moves[rows[y][x] - 'A'].Enqueue(new Cell(x, y));
        while (match.Turn < 24)
            Check(match.Place(moves[match.Seat].Dequeue()), "Build both boundaries");

        var divider = new Cell(4, 2);
        int id = match.PieceId[4, 2];
        foreach (bool shield in new[] { false, true })
        {
            var m = match.Fork();
            Check(m.Seat == 0 && (shield ? m.Fortify(divider, new Cell(3, 2)) : m.Pass()), "Prepare divider");
            Check(m.Map.Scores.SequenceEqual(new[] { 21 * Unit, 12 * Unit }) && m.Map.Owner[2, 2] == 0 &&
                m.Map.Owner[6, 2] == -1, "Only the left pocket is sealed");
            Check(m.Seat == 1 && m.Place(new Cell(9, 2)), "Close the right pocket");
            Check(m.Map.Scores.SequenceEqual(new[] { 21 * Unit, 29 * Unit }) && m.Fortified(id) == shield,
                "Closing the second pocket preserves the first with or without a shield");
            for (int y = 0; y < 6; y++)
                for (int x = 0; x < 10; x++)
                {
                    int expected = m.Board[x, y];
                    if (x >= 1 && x <= 3 && y >= 1 && y <= 3) expected = 0;
                    if (x >= 5 && x <= 8 && y >= 1 && y <= 4) expected = 1;
                    Check(m.Map.Owner[x, y] == expected && m.Map.SharedBy[x, y] == 0,
                        "Nine left and sixteen right cells score separately, with every wall tile counted once");
                }
            // Attack the top end of the divider from the exterior. The new
            // piece plugs the outside opening, leaving a passage between rooms.
            var broken = m.Fork();
            Check(broken.Seat == 1 && broken.Siege(new Cell(4, 1), new Cell(4, 0)) &&
                broken.Map.Owner[2, 2] == 1 && broken.Map.Owner[4, 1] == 1 && broken.Map.Owner[6, 2] == 1 &&
                broken.Fortified(id) == shield, "A breach joins the pockets even if a different divider tile is shielded");
            Check(broken.Undo(broken.Approver) && broken.Map.Scores.SequenceEqual(m.Map.Scores) &&
                broken.Map.Owner[2, 2] == 0 && broken.Fortified(id) == shield, "Undo repairs the divider");
            Check(m.Undo(m.Approver) && m.Map.Scores.SequenceEqual(new[] { 21 * Unit, 12 * Unit }) &&
                m.Fortified(id) == shield, "Undo reopens only the newly closed pocket");
        }

        static Territory Pockets(params string[] board)
        {
            var cells = new int[board[0].Length, board.Length];
            for (int y = 0; y < board.Length; y++)
                for (int x = 0; x < board[y].Length; x++)
                    cells[x, y] = board[y][x] == '#' ? Plague.Black : "AB".IndexOf(board[y][x]);
            return new Territory(cells, 2);
        }

        var thin = Pockets(".ABB.", "A.A.B", ".ABB.", ".....");
        Check(thin.Owner[1, 1] == 0 && thin.Owner[3, 1] == 1 && thin.Owner[2, 1] == 0 &&
            thin.Scores.SequenceEqual(new[] { 5 * Unit, 6 * Unit }), "A single wall tile separates adjacent pockets");
        var breach = Pockets(".ABB.", "A...B", ".ABB.", ".....");
        Check(breach.Owner[1, 1] == 1 && breach.Owner[2, 1] == 1 && breach.Owner[3, 1] == 1 &&
            breach.Scores.SequenceEqual(new[] { 3 * Unit, 8 * Unit }), "An open breach joins the pockets for one vote");
        var thick = Pockets(".AABB.", "A.AB.B", ".AABB.", "......");
        Check(thick.Owner[1, 1] == 0 && thick.Owner[4, 1] == 1 && thick.Owner[2, 1] == 0 && thick.Owner[3, 1] == 1 &&
            thick.Scores.SequenceEqual(new[] { 7 * Unit, 7 * Unit }), "A two-tile wall also separates neighboring pockets");
        var buried = Pockets(".AAABBB.", "A.AABB.B", ".AAABBB.", "........");
        Check(buried.Owner[1, 1] == 0 && buried.Owner[6, 1] == 1 && buried.Owner[3, 1] == 0 && buried.Owner[4, 1] == 1 &&
            buried.Scores.All(n => n == 10 * Unit), "Solid wall interiors score independently of both pockets");
        var lost = Pockets(".BBB.", "B.A.B", ".BBB.", ".....");
        Check(lost.Owner[2, 1] == -1 && lost.Scores.SequenceEqual(new[] { 0L, 10 * Unit }),
            "A divider tile that loses both local votes still separates the empty spaces");

        var split = Pockets(".ABB.", "B.A.B", ".BBB.", ".....");
        Check(split.SharedBy[1, 1] == 3 && split.Owner[3, 1] == 1 && split.SharedBy[3, 1] == 0 &&
            split.Scores.SequenceEqual(new[] { 5 * Unit / 2, 17 * Unit / 2 }), "A tied vote affects only its own pocket");
        var elbow = Pockets(".AA.", "A..B", "A.B.", ".B..");
        Check(elbow.Scores.SequenceEqual(new[] { 7 * Unit, 3 * Unit }),
            "A single tile touching two sides of an L-shaped pocket casts only one vote there");
        var plague = Pockets(".A#B.", "#.#.#", ".A#B.", ".....");
        Check(plague.SharedBy[1, 1] == 5 && plague.SharedBy[3, 1] == 6 && plague.Owner[2, 1] == Plague.Black &&
            plague.Plagued == 5 && plague.PlagueScore == 6 * Unit && plague.Scores.All(n => n == 5 * Unit / 2),
            "A black divider votes in both pockets, splits each with a different player and scores its tile only once");
    }
}
