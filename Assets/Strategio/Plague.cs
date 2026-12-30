using System;
using System.Collections.Generic;
using System.Linq;

namespace Strategio
{
    // One neutral response per committed action. The deck is a snapshot, so
    // choosing a tactic or spending the last copy cannot starve the Plague.
    public sealed class Plague
    {
        public const int Black = -2;
        public const int JumpPercent = 5;
        public const int MaxSize = 3;
        public enum Growth { None, Seed, Spread, Jump, Contained }
        readonly Shape[] pool;
        readonly int seed;
        readonly double extraDraws, siegeDraws;
        internal double MeanSize { get; }
        internal double SiegeMeanSize { get; }
        internal bool SiegeRelief => siegeDraws > 0;
        readonly List<Cell> candidates = new List<Cell>();

        public Plague(IEnumerable<Shape> deck, int matchSeed, Rules setup)
        {
            // Sample whole eligible pieces, preserving the original deal's frequencies.
            pool = deck.Where(piece => piece.Cells.Length <= MaxSize).ToArray();
            if (pool.Length == 0) throw new ArgumentException("Plague needs at least one shape of up to three tiles.", nameof(deck));
            seed = matchSeed;
            // Many opponents can lose interior tiles to a rival boundary.
            // Longer games also average away the natural swing of the draw.
            // Fix the odds before play, independent of anyone's actual score.
            int turns = setup.Players * setup.Deal;
            double length = Math.Max(0, 1 - 16.0 / turns);
            double fill = turns * 6.0 / (setup.Width * setup.Height);
            double cap = .49 + .10 * Math.Min(1, turns / 400.0);
            double bias = Math.Min(cap, .20 + .035 * (setup.Players - 2) + .185 * length);
            // Custom matches beyond 75% expected coverage leave fewer open
            // routes and a higher proportion of trapped human tiles.
            double crowding = Math.Max(0, (fill - .75) * 4);
            double largeTable = Math.Min(1, (setup.Players - 2) / 3.0) * Math.Clamp((turns - 80) / 160.0, 0, 1);
            extraDraws = bias * Math.Min(1, fill / .75) +
                crowding * (.145 + .18 * length + .012 * setup.Players + .35 * largeTable);

            // The shorter side limits how many open routes the Plague has.
            // Leave boards up to 10 across alone. Stop increasing the effect
            // at 20, and cap the total extra samples in very long games:
            // the effect tapers off on boards larger than 20 x 20.
            double span = Math.Clamp((Math.Min(setup.Width, setup.Height) - 10) / 10.0, 0, 1);
            double seats = 2.0 / setup.Players;
            double duration = Math.Min(1, turns / 18.0) * Math.Min(1, 48.0 / turns);
            extraDraws += .22 * Math.Sqrt(span) * seats * duration * (1 - .7 * crowding);

            // Clearing a rival group takes enemy tiles and costs a future turn.
            // Bias just that response and the following one toward small pieces.
            siegeDraws = 6 * span * span * seats;
            MeanSize = MeanMinimum(extraDraws);
            SiegeMeanSize = siegeDraws > 0 ? MeanMinimum(extraDraws + siegeDraws) : MeanSize;
        }

        // The search estimates growth before fitting or containment. For
        // N draws the minimum reaches a size iff all N draws reach it.
        double MeanMinimum(double extra)
        {
            int draws = 1 + (int)extra;
            double fraction = extra - (int)extra, mean = 0;
            for (int size = 1; size <= MaxSize; size++)
            {
                int count = 0;
                foreach (var piece in pool)
                    if (piece.Cells.Length >= size) count++;
                if (count == 0) break;
                double p = (double)count / pool.Length;
                mean += Math.Pow(p, draws) * (1 - fraction + fraction * p);
            }
            return mean;
        }

        // Only the starting deck is shared. Each branch has its own
        // candidate list, including when several searches run concurrently.
        internal Plague Fork(int? simulatedSeed) => new Plague(this, simulatedSeed ?? seed);

        Plague(Plague source, int matchSeed)
        {
            pool = source.pool;
            seed = matchSeed;
            extraDraws = source.extraDraws;
            siegeDraws = source.siegeDraws;
            MeanSize = source.MeanSize;
            SiegeMeanSize = source.SiegeMeanSize;
        }

        static bool Touches(int[,] board, Cell p)
        {
            foreach (var side in Cell.Sides)
            {
                var q = p + side;
                if (q.Inside(board.GetLength(0), board.GetLength(1)) && board[q.x, q.y] == Black) return true;
            }
            return false;
        }

        // Try the selected shape at randomized open squares, allowing every
        // orientation and every possible point of contact with the frontier.
        Cell[] Find(int[,] board, Shape piece, Growth mode, Random rng)
        {
            int w = board.GetLength(0), h = board.GetLength(1);
            bool Fits(Shape shape, Cell anchor)
            {
                if (anchor.x < 0 || anchor.y < 0 || anchor.x + shape.Width > w || anchor.y + shape.Height > h)
                    return false;
                foreach (var offset in shape.Cells)
                {
                    var q = anchor + offset;
                    if (board[q.x, q.y] != -1 || (mode == Growth.Jump && Touches(board, q))) return false;
                }
                return true;
            }
            Shape shape = rng.Next(2) == 1 ? piece.Flip() : piece;
            for (int i = rng.Next(4); i > 0; i--) shape = shape.Rotate(true);
            for (int r = 0; r < 8; r++)
            {
                if (r == 4) shape = shape.Flip();
                int start = rng.Next(shape.Cells.Length);
                foreach (var p in candidates)
                    for (int i = 0; i < shape.Cells.Length; i++)
                    {
                        var off = shape.Cells[(start + i) % shape.Cells.Length];
                        var anchor = new Cell(p.x - off.x, p.y - off.y);
                        if (Fits(shape, anchor)) return shape.Cells.Select(c => c + anchor).ToArray();
                    }
                shape = shape.Rotate(true);
            }
            return Array.Empty<Cell>();
        }

        public Cell[] Draw(int[,] board, int turn, int blackCount, int capacity, out Growth mode, bool afterSiege = false)
        {
            var rng = new Random(unchecked(seed ^ (turn * 0x3569C193) ^ 0x5F1B7123));
            mode = blackCount == 0 ? Growth.Seed : rng.Next(100) < JumpPercent ? Growth.Jump : Growth.Spread;
            candidates.Clear();
            for (int y = 0; y < board.GetLength(1); y++)
                for (int x = 0; x < board.GetLength(0); x++)
                {
                    if (board[x, y] != -1) continue;
                    var p = new Cell(x, y);
                    if (mode == Growth.Seed || Touches(board, p) == (mode == Growth.Spread)) candidates.Add(p);
                }
            // No remote landing zone left. A jump can still spread locally.
            if (mode == Growth.Jump && candidates.Count == 0)
            {
                mode = Growth.Spread;
                for (int y = 0; y < board.GetLength(1); y++)
                    for (int x = 0; x < board.GetLength(0); x++)
                        if (board[x, y] == -1) candidates.Add(new Cell(x, y));
            }
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }
            // Sample with replacement. A blocked draw retries smaller whole
            // shapes from the same decks, down to a single tile.
            double redraws = extraDraws + (afterSiege ? siegeDraws : 0);
            while (capacity > 0 && candidates.Count > 0)
            {
                Shape pick = pool[rng.Next(pool.Length)];
                // Each extra draw keeps the smaller piece. An expected
                // 1.2 extra draws means one plus a 20% chance of another.
                for (double chance = redraws; chance > 0 && rng.NextDouble() < chance; chance--)
                {
                    var second = pool[rng.Next(pool.Length)];
                    if (second.Cells.Length < pick.Cells.Length) pick = second;
                }
                if (pick.Cells.Length > capacity)
                {
                    int eligible = 0;
                    pick = null;
                    foreach (var shape in pool)
                        if (shape.Cells.Length <= capacity && rng.Next(++eligible) == 0) pick = shape;
                    if (pick == null) break;
                }
                var growth = Find(board, pick, mode, rng);
                if (growth.Length > 0) return growth;
                capacity = pick.Cells.Length - 1;
            }
            mode = Growth.Contained;
            return Array.Empty<Cell>();
        }
    }
}
