using System;
using System.Collections.Generic;

namespace Strategio
{
    // One point per exposed square. Inside a wall, each distinct boundary
    // square votes once. Tied leaders share empty cells and keep their own tiles.
    public sealed class Territory
    {
        // Only empty squares connect pockets. Occupied walls vote on
        // each side. A solid interior has no adjacent empty square.
        enum Zone : byte { Wall, Outside, Pocket, Solid }

        // Up to 16 players and the Plague can share a region. LCM(1..17)
        // keeps every split exact, including the final comparison on a tie.
        public const long Unit = 12252240;
        public readonly long[] Scores;
        // Physical black squares count for growth and board capacity. The
        // Plague's victory score also includes any empty territory it wins.
        public readonly int Plagued;
        public readonly long Combined, PlagueScore;
        // The Plague has bit 1 << players in shared regions and uses
        // Plague.Black in Owner for its tiles and outright territory.
        public readonly int[,] SharedBy;
        static string Format(long score) => (score / (decimal)Unit).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        public string Points(int seat) => Format(Scores[seat]);
        public string CombinedPoints => Format(Combined);
        public string PlaguePoints => Format(PlagueScore);
        public readonly int[,] Owner;
        public readonly bool[,] Enclosed, Occupied;

        public Territory(int[,] seats, int players, bool shareTies = true)
        {
            int w = seats.GetLength(0), h = seats.GetLength(1);
            Owner = new int[w, h];
            SharedBy = new int[w, h];
            Scores = new long[players];
            Enclosed = new bool[w, h];
            Occupied = new bool[w, h];
            var zone = new Zone[w, h];
            var queue = new Queue<Cell>();
            bool Border(int x, int y) => x == 0 || y == 0 || x == w - 1 || y == h - 1;
            void Flood(int x, int y)
            {
                if (Occupied[x, y] || zone[x, y] == Zone.Outside) return;
                zone[x, y] = Zone.Outside;
                queue.Enqueue(new Cell(x, y));
            }
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    bool black = seats[x, y] == Plague.Black;
                    if (black) Plagued++;
                    Occupied[x, y] = black || seats[x, y] >= 0;
                    Owner[x, y] = black ? Plague.Black : -1;
                    if (Border(x, y)) Flood(x, y);
                }
            while (queue.Count > 0)
            {
                Cell p = queue.Dequeue();
                foreach (var d in Cell.Sides)
                {
                    var q = p + d;
                    if (q.Inside(w, h)) Flood(q.x, q.y);
                }
            }

            // Count every black tile exactly once, even inside a rival wall.
            PlagueScore = Plagued * Unit;
            void Award(int x, int y, int seat)
            {
                // A tile can border multiple winning pockets, or already
                // have scored as an exposed tile. Its own point is unique.
                if (Owner[x, y] >= 0) return;
                Owner[x, y] = seat;
                Scores[seat] += Unit;
            }
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    if (zone[x, y] == Zone.Outside) continue;
                    if (!Occupied[x, y])
                    {
                        zone[x, y] = Zone.Pocket;
                        Enclosed[x, y] = true;
                        continue;
                    }
                    bool exposed = Border(x, y) || zone[x - 1, y] == Zone.Outside ||
                        zone[x + 1, y] == Zone.Outside || zone[x, y - 1] == Zone.Outside || zone[x, y + 1] == Zone.Outside;
                    Enclosed[x, y] = !exposed;
                    if (exposed)
                    {
                        if (seats[x, y] >= 0) Award(x, y, seats[x, y]);
                    }
                    else if (Occupied[x - 1, y] && Occupied[x + 1, y] && Occupied[x, y - 1] && Occupied[x, y + 1])
                        zone[x, y] = Zone.Solid;
                }

            var visited = new bool[w, h];
            var region = new List<Cell>();
            var boundary = new HashSet<Cell>();
            var votes = new int[players + (Plagued > 0 ? 1 : 0)];
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    Zone kind = zone[x, y];
                    if ((kind != Zone.Pocket && kind != Zone.Solid) || visited[x, y]) continue;
                    region.Clear();
                    boundary.Clear();
                    Array.Clear(votes, 0, votes.Length);
                    queue.Enqueue(new Cell(x, y));
                    visited[x, y] = true;
                    while (queue.Count > 0)
                    {
                        var p = queue.Dequeue();
                        region.Add(p);
                        foreach (var d in Cell.Sides)
                        {
                            var q = p + d;
                            if (!q.Inside(w, h)) continue;
                            if (zone[q.x, q.y] == kind)
                            {
                                if (visited[q.x, q.y]) continue;
                                visited[q.x, q.y] = true;
                                queue.Enqueue(q);
                            }
                            else if (zone[q.x, q.y] == Zone.Wall && boundary.Add(q))
                            {
                                int voter = seats[q.x, q.y];
                                votes[voter == Plague.Black ? players : voter]++;
                            }
                        }
                    }
                    int best = 0;
                    foreach (int count in votes) best = Math.Max(best, count);
                    if (best == 0) continue;
                    int leaders = 0, mask = 0, leader = -1;
                    for (int i = 0; i < votes.Length; i++)
                        if (votes[i] == best)
                        {
                            leaders++;
                            leader = i;
                            mask |= 1 << i;
                        }
                    if (leaders > 1 && !shareTies) continue;

                    // An enclosed wall tile keeps its point if its owner
                    // leads in at least one pocket it borders. Solid groups
                    // are judged separately and never join empty pockets.
                    if (kind == Zone.Pocket)
                        foreach (var p in boundary)
                        {
                            int seat = seats[p.x, p.y];
                            if (seat >= 0 && votes[seat] == best) Award(p.x, p.y, seat);
                        }
                    foreach (var p in region)
                    {
                        int seat = seats[p.x, p.y];
                        if (seat == Plague.Black) continue;
                        if (seat >= 0)
                        {
                            if (votes[seat] == best) Award(p.x, p.y, seat);
                        }
                        else if (leaders == 1 && leader == players)
                        {
                            Owner[p.x, p.y] = Plague.Black;
                            PlagueScore += Unit;
                        }
                        else if (leaders == 1) Award(p.x, p.y, leader);
                        else
                        {
                            SharedBy[p.x, p.y] = mask;
                            if ((mask & (1 << players)) != 0) PlagueScore += Unit / leaders;
                            for (int i = 0; i < players; i++)
                                if (votes[i] == best) Scores[i] += Unit / leaders;
                        }
                    }
                }
            foreach (long score in Scores) Combined += score;
        }
    }

    public readonly struct Cell : IEquatable<Cell>
    {
        public readonly int x, y;
        public Cell(int x, int y) { this.x = x; this.y = y; }
        public static Cell zero => new Cell(0, 0);
        public static readonly Cell[] Sides = { new Cell(1, 0), new Cell(-1, 0), new Cell(0, 1), new Cell(0, -1) };
        public static Cell operator +(Cell a, Cell b) => new Cell(a.x + b.x, a.y + b.y);
        public bool Inside(int w, int h) => x >= 0 && y >= 0 && x < w && y < h;
        public override int GetHashCode() => (x * 397) ^ y;
        public override bool Equals(object obj) => obj is Cell v && Equals(v);
        public bool Equals(Cell b) => b.x == x && b.y == y;
    }
}
