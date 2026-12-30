using System;
using System.Linq;
using System.Threading.Tasks;
using Strategio;

static class PlagueSimulation
{
    // Compare uninterrupted construction with an occasional pass. Each pass
    // models a missed placement while the Plague still takes its turn.
    public static void Run(bool holdout, bool longest)
    {
        foreach (var (w, h, n) in new[] { (8, 8, 2), (12, 12, 4), (16, 16, 4), (16, 16, 8), (25, 25, 5), (23, 23, 16), (8, 64, 16), (32, 32, 8), (64, 64, 2), (64, 64, 4), (64, 64, 8), (64, 64, 16) })
        {
            foreach (int tactics in new[] { 0, 10 })
            {
                int samples = w >= 64 ? 80 : w >= 32 ? 160 : 320;
                var config = new Rules { Width = w, Height = h, Players = n };
                if (longest) config.Rounds = config.MaxRounds;
                Simulate(config, samples, tactics, holdout);
            }
        }
    }

    // Same seeds and pass rate for every deal, including the 6-to-7-round
    // transitions that used to change the odds of drawing a singleton.
    public static void CompareDeals()
    {
        foreach (var (w, h, players, rounds) in new[]
        {
            (8, 8, 2, 0), (10, 10, 2, 4), (10, 10, 2, 5), (10, 10, 2, 6), (10, 10, 2, 7),
            (8, 13, 2, 0), (8, 14, 2, 0), (23, 23, 16, 0), (29, 29, 16, 0), (30, 30, 16, 0)
        })
            Simulate(new Rules { Width = w, Height = h, Players = players, Rounds = rounds },
                samples: 2000, tactics: 10, holdout: true);
    }

    static void Simulate(Rules config, int samples, int tactics, bool holdout)
    {
        int w = config.Width, h = config.Height, n = config.Players;
        var scores = new (int wins, int black, double plague, double leader, int conversions, int rescues)[samples];
        Parallel.For(0, samples, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            int seed = i + (holdout ? 50000 : 0);
            var m = new Match(config, seed);
            var rng = new Random(115 + seed * 79);
            int converted = 0, rescued = 0;
            while (!m.Finished)
            {
                if (m.LastGrowth == Plague.Growth.Convert) converted++;
                if (tactics > 0 && m.CanPass && rng.Next(tactics) == 0) m.Pass();
                else
                {
                    if (m.SingleFallback) rescued++;
                    int start = rng.Next(m.Board.Length);
                    int j = 0;
                    for (; j < m.Board.Length; j++)
                    {
                        int pos = (start + j) % m.Board.Length;
                        if (m.Place(new Cell(pos % w, pos / w))) break;
                    }
                    if (j == m.Board.Length) throw new Exception("Stranded player");
                }
            }
            scores[i] = (m.PlagueWins ? 1 : 0, m.Map.Plagued, (double)m.Map.PlagueScore / Territory.Unit,
                (double)m.Map.TopScore / Territory.Unit, converted, rescued);
        });
        Console.WriteLine($"{w}x{h} {n}p {config.Deal}r {samples} matches {(tactics == 0 ? "build" : "mixed")} Plague wins {scores.Average(s => s.wins):P2} black tiles {scores.Average(s => s.black):F1} Plague points {scores.Average(s => s.plague):F1} leader {scores.Average(s => s.leader):F1} conversions {scores.Average(s => s.conversions):F1} rescues {scores.Average(s => s.rescues):F1}");
    }
}
