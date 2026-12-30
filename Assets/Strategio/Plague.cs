using System;
using System.Collections.Generic;

namespace Strategio
{
    // One square per growth. Pick squares uniformly, so a bay touching
    // several black edges never receives extra lottery entries.
    public sealed class Plague
    {
        public const int Black = -2;
        public enum Growth { None, Seed, Spread, Convert, BreakShield }
        readonly int seed;
        readonly List<Cell> candidates = new List<Cell>();
        Cell? breachedWall;
        internal Cell? PendingBreach => breachedWall;

        public Plague(int matchSeed) => seed = matchSeed;

        Plague(Plague source, int matchSeed)
        {
            seed = matchSeed;
            breachedWall = source.breachedWall;
        }

        internal Plague Fork(int? simulatedSeed) => new Plague(this, simulatedSeed ?? seed);

        static bool Touches(int[,] board, Cell p)
        {
            foreach (var side in Cell.Sides)
            {
                var q = p + side;
                if (q.Inside(board.GetLength(0), board.GetLength(1)) && board[q.x, q.y] == Black) return true;
            }
            return false;
        }

        internal Cell[] Draw(int[,] board, int[,] pieceIds, HashSet<int> shields,
            int turn, int blackCount, out Growth mode)
        {
            var rng = new Random(unchecked(seed ^ (turn * 0x3569C193) ^ 0x5F1B7123));
            mode = blackCount == 0 ? Growth.Seed : Growth.Spread;
            candidates.Clear();
            int w = board.GetLength(0), h = board.GetLength(1);
            int newestId = 0;
            Cell newest = default;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (pieceIds[x, y] < newestId)
                    {
                        newestId = pieceIds[x, y];
                        newest = new Cell(x, y);
                    }
                    if (board[x, y] != -1) continue;
                    var p = new Cell(x, y);
                    if (blackCount == 0 || Touches(board, p)) candidates.Add(p);
                }

            // Only a completely closed frontier permits a conversion.
            // Never jump over the wall or replace an entire player piece.
            Cell? pending = breachedWall;
            breachedWall = null;
            if (candidates.Count == 0 && blackCount > 0)
            {
                int nearest = int.MaxValue;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var p = new Cell(x, y);
                        if (board[x, y] < 0 || !Touches(board, p)) continue;
                        int distance = Math.Abs(x - newest.x) + Math.Abs(y - newest.y);
                        if (distance < nearest)
                        {
                            candidates.Clear();
                            nearest = distance;
                        }
                        if (distance == nearest) candidates.Add(p);
                    }
                // Remember the first hit across turn boundaries and search
                // forks. A reopened edge or a closer wall takes precedence.
                Cell wall = pending.HasValue && candidates.Contains(pending.Value) ?
                    pending.Value : candidates[rng.Next(candidates.Count)];
                if (shields.Contains(pieceIds[wall.x, wall.y]))
                {
                    mode = Growth.BreakShield;
                    breachedWall = wall;
                }
                else mode = Growth.Convert;
                return new[] { wall };
            }
            if (candidates.Count == 0) throw new InvalidOperationException("No available square for Plague growth.");
            return new[] { candidates[rng.Next(candidates.Count)] };
        }
    }
}
