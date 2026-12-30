using System.Linq;
using Strategio;

static partial class Tests
{
    static void BlackTerritory()
    {
        const int black = Plague.Black;
        var cells = new int[3, 3];
        for (int x = 0; x < 3; x++)
            for (int y = 0; y < 3; y++) cells[x, y] = -1;
        foreach (var side in Cell.Sides) cells[1 + side.x, 1 + side.y] = black;
        var map = new Territory(cells, 2);
        Check(map.Plagued == 4 && map.PlagueScore == 5 * Unit && map.Combined == 0 &&
            map.Owner[1, 1] == black && !map.Occupied[1, 1], "Plague wins empty territory without spawning a new piece");
        cells[1, 1] = 0;
        map = new Territory(cells, 2);
        Check(map.PlagueScore == 4 * Unit && map.Combined == 0 && map.Owner[1, 1] == -1,
            "Plague boundary neutralizes trapped players without claiming their tiles");
        cells[1, 1] = -1;
        cells[1, 0] = cells[1, 2] = 0;
        map = new Territory(cells, 2);
        Check(map.SharedBy[1, 1] == 5 && map.PlagueScore == map.Combined &&
            map.PlaguePoints == "2.5" && map.CombinedPoints == "2.5", "Player and Plague split tied territory");
        cells[0, 1] = -1;
        map = new Territory(cells, 2);
        Check(!map.Enclosed[1, 1] && map.PlagueScore == Unit && map.Combined == 2 * Unit,
            "Removing a black wall opens a shared pocket");
        foreach (var side in Cell.Sides) cells[1 + side.x, 1 + side.y] = 0;
        cells[1, 1] = black;
        map = new Territory(cells, 2);
        Check(map.PlagueScore == Unit && map.Combined == 4 * Unit &&
            map.Owner[1, 1] == black && map.Occupied[1, 1], "Enclosed black tiles still count only for the Plague");

        // Every player has two boundary tiles along the long sides. The
        // remaining pair of votes comes from the two black end caps.
        var strip = new int[18, 3];
        for (int x = 0; x < 18; x++)
        {
            bool end = x == 0 || x == 17;
            strip[x, 0] = strip[x, 2] = end ? -1 : x - 1;
            strip[x, 1] = end ? black : -1;
        }
        map = new Territory(strip, 16);
        Check(map.SharedBy[1, 1] == (1 << 17) - 1 && map.Scores.All(s => s == map.PlagueScore) &&
            map.Combined + map.PlagueScore == 50 * Unit, "Full 17-way split awards every fraction exactly");

        var island = ScoringBoard(".AAAAA.", "#.....#", "#.....#", "#.###.#", "#.....#", "#.....#", ".AAAAA.");
        var ids = SingleTileIds(island);
        ids[2, 3] = ids[4, 3] = ids[3, 3];
        map = new Territory(island, 2, pieceIds: ids);
        Check(map.Plagued == 13 && map.PlagueScore == 24 * Unit && map.Combined == 21 * Unit &&
            map.Owner[3, 3] == black && map.SharedBy[3, 3] == 0 && map.SharedBy[1, 1] == 5,
            "An isolated black shape keeps its three points without breaking the 10–10 wall vote");

        var buried = ScoringBoard(".AA.", "A##A", ".AA.");
        ids = SingleTileIds(buried);
        ids[1, 1] = ids[2, 1];
        map = new Territory(buried, 2, pieceIds: ids);
        Check(map.Plagued == 2 && map.PlagueScore == 2 * Unit && map.Combined == 6 * Unit &&
            map.Owner[1, 1] == black && map.Owner[2, 1] == black, "A buried black domino scores despite a 6–0 defeat");

        CompactPlagueGrowth();
    }

    static void CompactPlagueGrowth()
    {
        // Preserve the actual position from 4.2 (seed 172, slot 28) across
        // changes to the draw algorithm. Each letter represents one piece.
        // The old whole-block vote changed 12–12–12 to 12–12–13 and erased
        // 53 player points when one black tile grew at (13, 2).
        var rows = new[]
        {
            "##aaa#AAAB####..", "C##############.", "bbbbc########...", "..bdee#DDff####.",
            "..EFFeGGDffg###.", "..EFFhiiHjjg##..", ".EEEIhhhjjjJJ#..", "...kIIIlKLJJJ#..",
            "...MMMMlKLL.m##.", "....nMlll...mm##", "....nnn.......#.", "..............#.",
            "................", "................", "................", "................"
        };
        var board = new int[16, 16];
        var ids = new int[16, 16];
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                char tile = rows[y][x];
                board[x, y] = tile == '.' ? -1 : tile == '#' ? Plague.Black : char.IsUpper(tile) ? 0 : 1;
                ids[x, y] = tile == '.' ? 0 : tile == '#' ? -(1 + y * 16 + x) : tile;
            }
        var before = new Territory(board, 2, pieceIds: ids);
        board[13, 2] = Plague.Black;
        ids[13, 2] = -46;
        var after = new Territory(board, 2, pieceIds: ids);
        Check(before.PlagueScore == 47 * Unit && after.PlagueScore == 48 * Unit &&
            before.Scores.SequenceEqual(new[] { 28 * Unit, 34 * Unit }) && after.Scores.SequenceEqual(before.Scores),
            "One black growth cannot overturn the remote block vote");
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                if (x != 13 || y != 2)
                    Check(after.Owner[x, y] == before.Owner[x, y] && after.SharedBy[x, y] == before.SharedBy[x, y],
                        "This outbreak changes no other square's score");
    }
}
