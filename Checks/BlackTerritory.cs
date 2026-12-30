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
    }
}
