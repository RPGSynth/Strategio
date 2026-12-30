using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Strategio;

// Repeatable seat-order diagnostic for comparing the same bot in each position.
// Each bot samples legal placements for the current selection and tries
// every affordable siege. It maximizes its immediate lead over the best rival.
static class Balance
{
    static int[] Finish(int size, int players, int seed, int rounds)
    {
        var m = new Match(new Rules { PlagueEnabled = false, Width = size, Height = size, Players = players, Rounds = rounds }, seed);
        var random = new Random(seed * 91 + 2);
        while (!m.Finished)
        {
            int seat = m.Seat;
            long best = long.MinValue;
            var target = new Cell(0, 0);
            bool siege = false;
            long Lead(int[,] board)
            {
                var score = new Territory(board, players).Scores;
                return score[seat] - score.Where((n, i) => i != seat).Max();
            }
            int start = random.Next(m.Board.Length);
            int inspected = 0;
            int stride = 2 * random.Next(m.Board.Length / 2) + 1;
            for (int i = 0; i < m.Board.Length && inspected < 12; i++)
            {
                int pos = (start + stride * i) % m.Board.Length;
                var cell = new Cell(pos % size, pos / size);
                if (!m.CanPlace(cell)) continue;
                inspected++;
                var board = (int[,])m.Board.Clone();
                foreach (var off in m.Footprint.Cells) board[cell.x + off.x, cell.y + off.y] = seat;
                long lead = Lead(board);
                if (lead > best) { best = lead; target = cell; }
            }
            if (m.CanUseTactics && m.SiegeLeft(seat) > 0)
            {
                var seen = new HashSet<int>();
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int id = m.PieceId[x, y];
                        var cell = new Cell(x, y);
                        if (id == 0 || !seen.Add(id) || m.TargetError(cell, false) != null) continue;
                        var board = (int[,])m.Board.Clone();
                        for (int a = 0; a < size; a++) for (int b = 0; b < size; b++) if (m.PieceId[a, b] == id) board[a, b] = -1;
                        long lead = Lead(board);
                        if (lead > best) { best = lead; target = cell; siege = true; }
                    }
            }
            if (!(siege ? m.Siege(target) : m.Place(target))) throw new Exception("Invalid simulation move");
        }
        return m.Ranking.Where(i => m.Map.Scores[i] == m.Map.Scores.Max()).ToArray();
    }
    public static void Run(bool compare, bool holdout)
    {
        foreach (var setup in compare ? new[] { (8, 2, 4), (8, 2, 5), (8, 2, 6), (8, 2, 7), (16, 4, 8), (16, 4, 10), (16, 4, 12) } : new[] { (8, 2, 0), (16, 2, 0), (16, 3, 0), (16, 4, 0), (16, 5, 0) })
        {
            var results = new int[1024][];
            Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
                results[seed] = Finish(setup.Item1, setup.Item2, seed + (holdout ? 10000 : 0), setup.Item3));
            var wins = new double[setup.Item2];
            foreach (var leaders in results)
                foreach (int seat in leaders) wins[seat] += 1.0 / leaders.Length;
            int deal = new Rules { PlagueEnabled = false, Width = setup.Item1, Height = setup.Item1, Players = setup.Item2, Rounds = setup.Item3 }.Deal;
            Console.WriteLine($"{setup.Item1}x{setup.Item1}, {setup.Item2} seats, {deal} rounds, {results.Length} matches, {results.Count(r => r.Length > 1)} ties. Win share in opening order: "
                + string.Join(", ", wins.Select(w => (w / results.Length).ToString("P1"))));
        }
    }
}
