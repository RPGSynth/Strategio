using System;
using System.Linq;
using System.Threading.Tasks;
using Strategio;
using SelfPlay;

// A one-ply benchmark independent of any trained weights. Evaluate territory
// immediately after the placement, without seeing the next Plague draw.
static class GeometryBalance
{
    const double Unit = Territory.Unit;
    record Result(bool Win, bool Tie, int Attacks, int Conversions, double Top, double Black);

    static long Rival(Territory map, int seat)
    {
        long best = 0;
        for (int i = 0; i < map.Scores.Length; i++)
            if (i != seat) best = Math.Max(best, map.Scores[i]);
        return best;
    }

    static double Evaluate(Match m, Choice move)
    {
        int seat = m.Seat, owner = -1;
        var squares = move.Cells(m);
        var board = (int[,])m.Board.Clone();
        var ids = (int[,])m.PieceId.Clone();
        if (move.Kind == 1)
        {
            owner = board[move.TargetX, move.TargetY];
            foreach (var p in m.PieceCells(ids[move.TargetX, move.TargetY]))
            {
                board[p.x, p.y] = -1;
                ids[p.x, p.y] = 0;
            }
        }
        int edges = 0, diagonals = 0;
        foreach (var p in squares)
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var q = new Cell(p.x + dx, p.y + dy);
                    if (!m.InBounds(q) || board[q.x, q.y] != seat) continue;
                    if (dx * dy == 0) edges++; else diagonals++;
                }
        foreach (var p in squares)
        {
            board[p.x, p.y] = seat;
            ids[p.x, p.y] = m.Turn + 1;
        }
        var before = m.Map;
        var after = new Territory(board, m.Setup.Players, pieceIds: ids);
        // Discount the face value of the shape, favouring enclosures and
        // diagonal walls. Rival sieges also spend a future placement.
        double value = (after.Scores[seat] - before.Scores[seat]) / Unit - .85 * squares.Length;
        value -= .83 * (Rival(after, seat) - Rival(before, seat)) / Unit +
            .5 * (after.PlagueScore - before.PlagueScore) / Unit;
        if (owner >= 0) value -= 3.1;
        return value + .12 * diagonals - .08 * edges;
    }

    static Result Play(int width, int height, int players, int seed)
    {
        var rules = new Rules { Width = width, Height = height, Players = players };
        var m = new Match(rules, seed, Match.DrawOpeningSeat(seed, players));
        var rng = new Random(seed ^ 0x6884946);
        var options = new Choice[48];
        int attacks = 0, conversions = 0;
        while (!m.Finished)
        {
            int count = Actions.Generate(m, rng, options);
            double best = double.NegativeInfinity;
            Choice chosen = default;
            for (int i = 0; i < count; i++)
            {
                var move = options[i];
                if (move.Kind > 1) continue; // builds and sieges, no shields or passes
                double score = Evaluate(m, move);
                if (score > best) { chosen = move; best = score; }
            }
            if (chosen.Kind == 1 && m.Board[chosen.TargetX, chosen.TargetY] == Plague.Black) attacks++;
            if (!chosen.Apply(m)) throw new InvalidOperationException("Illegal benchmark choice");
            conversions += m.LastConversions.Count;
        }
        return new(m.PlagueWins, m.Map.PlagueScore == m.Map.TopScore, attacks, conversions,
            m.Map.TopScore / Unit, m.Map.PlagueScore / Unit);
    }

    public static void Run(bool holdout, bool extended)
    {
        int first = extended ? 736583401 : holdout ? 239578321 : 127354999;
        var tables = extended ? new[]
        {
            (8,64,16), (12,12,4), (16,16,8), (20,20,5), (20,20,6), (20,20,7),
            (20,20,9), (20,20,10), (20,20,11), (20,20,12), (24,24,13), (24,24,14),
            (24,24,15), (32,32,2), (32,32,4), (32,32,8), (32,32,16), (40,40,4),
            (40,40,16), (64,64,2), (64,64,16)
        } : new[]
        {
            (8,8,2), (10,10,2), (12,12,2), (14,14,2), (16,16,2), (18,18,2),
            (20,20,2), (20,20,3), (20,20,4), (20,20,8), (24,24,16)
        };
        foreach (var (width, height, players) in tables)
        {
            var results = new Result[extended ? 64 : 256];
            Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 },
                i => results[i] = Play(width, height, players, first + i * 65537));
            Console.WriteLine($"{width}x{height} {players}p Plague wins {results.Count(x => x.Win)}/{results.Length} " +
                $"(ties {results.Count(x => x.Tie)}), leader {results.Average(x => x.Top):F2}, " +
                $"Plague {results.Average(x => x.Black):F2}, attacks on black {results.Average(x => x.Attacks):F2}, " +
                $"conversions {results.Average(x => x.Conversions):F2}");
        }
    }
}
