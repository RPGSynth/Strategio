using System.Collections.Generic;
using System.Linq;
using Strategio;

static partial class Tests
{
    static void AdjacentTerritory()
    {
        // With thirty rounds on this board every legal placement is a
        // singleton. Reproduce the position through actual moves so shields,
        // skips and attacks all exercise the same scoring code.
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
            var open = match.Fork();
            Check(open.Seat == 0 && (shield ? open.Fortify(divider, new Cell(3, 2)) : open.Pass()), "Prepare divider");
            Check(open.Map.Scores.SequenceEqual(new[] { 21 * Unit, 12 * Unit }) && open.Map.Owner[2, 2] == 0 &&
                open.Map.Owner[6, 2] == -1, "Only the left pocket is sealed");
            var m = open.Fork();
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
            Check(m.Map.Owner[2, 2] == 0 && m.Board[4, 1] == 0 && m.Fortified(id) == shield &&
                open.Map.Owner[6, 2] == -1 && open.Board[9, 2] == -1 && open.Fortified(id) == shield,
                "A breach in a fork leaves both previous positions intact");
            Check(m.Siege(new Cell(4, 1), new Cell(4, 0)) && SamePosition(m, broken),
                "Committing the breach reproduces both territory scores");
        }

        static Territory Pockets(params string[] board) => new Territory(ScoringBoard(board), 2);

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
        InteriorIslands();
        BuriedPieces();
    }

    static int[,] ScoringBoard(params string[] rows)
    {
        var cells = new int[rows[0].Length, rows.Length];
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                cells[x, y] = rows[y][x] == '#' ? Plague.Black : "AB".IndexOf(rows[y][x]);
        return cells;
    }

    static int[,] SingleTileIds(int[,] board)
    {
        int w = board.GetLength(0), h = board.GetLength(1);
        var ids = new int[w, h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (board[x, y] != -1) ids[x, y] = (1 + y * w + x) * (board[x, y] == Plague.Black ? -1 : 1);
        return ids;
    }

    static void InteriorIslands()
    {
        // The 17–15 wall from the 20×20 match. The last L-shaped build
        // used to turn all 61 remaining empty squares over to B.
        var board = ScoringBoard(
            ".AAAAAAAA.", "B........B", "B........B", "B........B", "B........B",
            "B........B", "B........B", "B........B", "A........B", ".AAAAAAAA.");
        var wall = new Territory(board, 2);
        Check(wall.Scores.SequenceEqual(new[] { 81 * Unit, 15 * Unit }), "The 17–15 wall claims all 64 empty squares");
        board[4, 5] = board[5, 4] = board[5, 5] = 1;
        var ids = SingleTileIds(board);
        ids[4, 5] = ids[5, 4] = ids[5, 5];
        var inside = new Territory(board, 2, pieceIds: ids);
        Check(inside.Scores.SequenceEqual(new[] { 78 * Unit, 15 * Unit }),
            "An isolated three-tile build denies three points without changing the boundary vote");
        for (int y = 1; y <= 8; y++)
            for (int x = 1; x <= 8; x++)
                Check(inside.Enclosed[x, y] && inside.SharedBy[x, y] == 0 &&
                    inside.Owner[x, y] == (board[x, y] == -1 ? 0 : -1), "Only the isolated rival tiles are neutral");
        board[4, 5] = board[5, 4] = board[5, 5] = 0;
        var friendly = new Territory(board, 2, pieceIds: ids);
        Check(friendly.Scores.SequenceEqual(wall.Scores) && friendly.Owner[4, 5] == 0,
            "An isolated friendly build still scores when its owner leads the pocket");

        var diagonal = ScoringBoard(".AAAAA.", "B.....B", "B.B...B", "B..B..B", "B.....B", "A.....B", ".AAAAA.");
        Check(new Territory(diagonal, 2).Scores.SequenceEqual(new[] { 34 * Unit, 9 * Unit }),
            "Detached diagonal tiles cannot tip an 11–9 vote");
        diagonal[1, 1] = 1;
        Check(new Territory(diagonal, 2).Scores.SequenceEqual(new[] { 33 * Unit, 9 * Unit }),
            "Only the first tile is joined to the wall. Diagonal contact alone cannot extend the vote");
        diagonal[2, 1] = diagonal[3, 2] = 1;
        Check(new Territory(diagonal, 2).Scores.SequenceEqual(new[] { 11 * Unit, 34 * Unit }),
            "A continuous edge connection to the wall lets the chain vote");

        var nested = ScoringBoard(".AAAAA.", "B.....B", "B..B..B", "B.B.B.B", "B..B..B", "A.....B", ".AAAAA.");
        var ring = new Territory(nested, 2);
        Check(ring.Owner[3, 3] == 1 && ring.Owner[1, 1] == 0 && ring.Scores.SequenceEqual(new[] { 31 * Unit, 14 * Unit }),
            "A detached inner ring claims its centre without voting on the surrounding pocket");
    }

    static void BuriedPieces()
    {
        var board = ScoringBoard(".AB.", "AAAB", ".AB.");
        var ids = SingleTileIds(board);
        foreach (var map in new[] { new Territory(board, 2), new Territory(board, 2, pieceIds: ids) })
            Check(map.Owner[1, 1] == 0 && map.Owner[2, 1] == -1 &&
                map.Scores.SequenceEqual(new[] { 4 * Unit, 3 * Unit }),
                "Adjacent buried tiles of the same colour vote independently without a shared piece ID");
        ids[2, 1] = ids[1, 1];
        var domino = new Territory(board, 2, pieceIds: ids);
        Check(domino.Owner[1, 1] == 0 && domino.Owner[2, 1] == 0 && domino.Scores.SequenceEqual(new[] { 5 * Unit, 3 * Unit }),
            "A buried domino keeps both tiles on a 3–3 vote around its perimeter");

        board = ScoringBoard(".AB.", "BAAB", "BAA.", ".A..");
        ids = SingleTileIds(board);
        ids[1, 2] = ids[2, 1] = ids[1, 1];
        var elbow = new Territory(board, 2, pieceIds: ids);
        Check(elbow.Scores.SequenceEqual(new[] { 3 * Unit, 4 * Unit }) && elbow.Owner[2, 2] == 0,
            "A tile touching two sides of a buried L casts one vote, so its owner loses 3–4");

        board = ScoringBoard(".A.B.", "AAAAB", ".A.B.");
        ids = SingleTileIds(board);
        ids[2, 1] = ids[3, 1] = ids[1, 1];
        var bridge = new Territory(board, 2, pieceIds: ids);
        Check(bridge.Owner[1, 1] == 0 && bridge.Owner[2, 1] == 0 && bridge.Owner[3, 1] == -1,
            "An exposed middle tile cannot join the two buried ends of a single shape");

        // Check that Match passes the real piece IDs to the evaluator.
        // The middle domino needs the tie on its whole perimeter to score.
        var m = new Match(new Rules { Width = 8, Height = 8, Players = 2, Rounds = 7, PlagueEnabled = false }, 1);
        void Line(int size, int x, int y, bool vertical = false)
        {
            Pick(m, size);
            if ((vertical ? m.Hand.Height : m.Hand.Width) != size) m.Rotate(true);
            Check(m.Place(new Cell(x, y)), "Build the buried domino and surrounding walls");
        }
        Line(2, 1, 1);
        Line(3, 3, 0, true);
        Line(1, 2, 0);
        Line(3, 0, 0, true);
        Line(1, 1, 0);
        Line(1, 2, 2);
        Check(m.Pass(), "Leave the last wall tile for A");
        Line(1, 1, 2);
        Check(m.PieceId[1, 1] == m.PieceId[2, 1] && m.Map.Owner[2, 1] == 0 &&
            m.Map.Scores.SequenceEqual(new[] { 7 * Unit, 5 * Unit }), "Live matches preserve the buried domino vote");
    }
}
