using System;
using System.Collections.Generic;

namespace Strategio
{
    // One point per exposed square. Each distinct tile of a pocket's outer
    // wall votes once. Tied leaders share empty cells and keep their own tiles.
    public sealed class Territory
    {
        // Only empty squares connect pockets. A divider can vote on both
        // sides. A solid interior has no adjacent empty square.
        enum Zone : byte { Wall, Outside, Pocket, Solid }

        // Scoring is synchronous. Independent search workers can reuse their
        // own temporary storage, but every published map keeps its own arrays.
        [ThreadStatic] static Scratch scratch;
        sealed class Scratch
        {
            public readonly Zone[,] Zones;
            public readonly int[,] Visited;
            public readonly Cell[] Queue;
            public readonly HashSet<Cell> Rim = new HashSet<Cell>();
            public readonly HashSet<Cell> Boundary = new HashSet<Cell>();
            public readonly int[] Votes;

            public Scratch(int width, int height, int players)
            {
                Zones = new Zone[width, height];
                Visited = new int[width, height];
                Queue = new Cell[width * height];
                Votes = new int[players + 1];
            }
        }

        // Up to 16 players and the Plague can share a region. LCM(1..17)
        // keeps every split exact, including the final comparison on a tie.
        public const long Unit = 12252240;
        public readonly long[] Scores;
        // Physical black squares count for growth and board capacity. The
        // Plague's victory score also includes any empty territory it wins.
        public readonly int Plagued;
        public readonly long Combined, TopScore, PlagueScore;
        // The Plague has bit 1 << players in shared regions and uses
        // Plague.Black in Owner for its tiles and outright territory.
        public readonly int[,] SharedBy;
        static string Format(long score) => (score / (decimal)Unit).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        public string Points(int seat) => Format(Scores[seat]);
        public string CombinedPoints => Format(Combined);
        public string TopPoints => Format(TopScore);
        public string PlaguePoints => Format(PlagueScore);
        public readonly int[,] Owner;
        public readonly bool[,] Enclosed, Occupied;

        public Territory(int[,] seats, int players, bool shareTies = true, int[,] pieceIds = null)
        {
            int w = seats.GetLength(0), h = seats.GetLength(1);
            if (pieceIds != null && (pieceIds.GetLength(0) != w || pieceIds.GetLength(1) != h))
                throw new ArgumentException("Piece IDs must match the board dimensions.", nameof(pieceIds));
            Owner = new int[w, h];
            SharedBy = new int[w, h];
            Scores = new long[players];
            Enclosed = new bool[w, h];
            Occupied = new bool[w, h];
            var work = scratch;
            if (work == null || work.Zones.GetLength(0) < w || work.Zones.GetLength(1) < h || work.Votes.Length <= players)
                scratch = work = new Scratch(Math.Max(w, work?.Zones.GetLength(0) ?? 0),
                    Math.Max(h, work?.Zones.GetLength(1) ?? 0), Math.Max(players, Rules.MaxSeats));
            var zone = work.Zones;
            var visited = work.Visited;
            var queue = work.Queue;
            int tail = 0;
            bool Border(int x, int y) => x == 0 || y == 0 || x == w - 1 || y == h - 1;
            void Flood(int x, int y)
            {
                if (Occupied[x, y] || zone[x, y] == Zone.Outside) return;
                zone[x, y] = Zone.Outside;
                queue[tail++] = new Cell(x, y);
            }
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    zone[x, y] = Zone.Wall;
                    visited[x, y] = 0;
                    bool black = seats[x, y] == Plague.Black;
                    if (black) Plagued++;
                    Occupied[x, y] = black || seats[x, y] >= 0;
                    Owner[x, y] = black ? Plague.Black : -1;
                    if (Border(x, y)) Flood(x, y);
                }
            for (int head = 0; head < tail; head++)
            {
                Cell p = queue[head];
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
            // If all tiles are exposed and there are no pockets, skip the
            // region pass completely. Otherwise start at its first column.
            int firstRegion = w;
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    if (zone[x, y] == Zone.Outside) continue;
                    if (!Occupied[x, y])
                    {
                        firstRegion = Math.Min(firstRegion, x);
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
                    {
                        firstRegion = Math.Min(firstRegion, x);
                        zone[x, y] = Zone.Solid;
                    }
                }

            int stamp = 0;
            var rim = work.Rim;
            // Trace only the outer edge, starting at the pocket's leftmost
            // square with the wall on our left. A detached ring can win its
            // own interior, but cannot vote in the surrounding pocket.
            void TraceRim(Cell start)
            {
                rim.Clear();
                var p = start;
                var west = new Cell(-1, 0);
                var left = west;
                do
                {
                    var wall = p + left;
                    rim.Add(wall);
                    var step = new Cell(-left.y, left.x);
                    var corner = wall + step;
                    var ahead = p + step;
                    // At a diagonal pinch stay with the same wall, but only
                    // if the diagonal square really belongs to this pocket.
                    if (visited[corner.x, corner.y] == stamp)
                    {
                        p = corner;
                        left = new Cell(left.y, -left.x);
                    }
                    else if (visited[ahead.x, ahead.y] == stamp) p = ahead;
                    else left = step;
                }
                while (!p.Equals(start) || !left.Equals(west));
            }

            var boundary = work.Boundary;
            var votes = work.Votes;
            int candidates = players + (Plagued > 0 ? 1 : 0);
            for (int x = firstRegion; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    Zone kind = zone[x, y];
                    if ((kind != Zone.Pocket && kind != Zone.Solid) || visited[x, y] != 0) continue;
                    // Visit each square once. The queue retains the full
                    // region in traversal order for the scoring pass below.
                    tail = 0;
                    boundary.Clear();
                    Array.Clear(votes, 0, candidates);
                    queue[tail++] = new Cell(x, y);
                    visited[x, y] = ++stamp;
                    for (int head = 0; head < tail; head++)
                    {
                        var p = queue[head];
                        foreach (var d in Cell.Sides)
                        {
                            var q = p + d;
                            if (!q.Inside(w, h)) continue;
                            // Buried cells connect only within the same physical
                            // piece. Without IDs, judge each cell individually.
                            if (zone[q.x, q.y] == kind && (kind == Zone.Pocket ||
                                (pieceIds != null && pieceIds[x, y] != 0 && pieceIds[x, y] == pieceIds[q.x, q.y] &&
                                seats[x, y] == seats[q.x, q.y])))
                            {
                                if (visited[q.x, q.y] != 0) continue;
                                visited[q.x, q.y] = stamp;
                                queue[tail++] = q;
                            }
                            else if (Occupied[q.x, q.y]) boundary.Add(q);
                        }
                    }
                    if (kind == Zone.Pocket) TraceRim(queue[0]);
                    foreach (var p in kind == Zone.Pocket ? rim : boundary)
                    {
                        int voter = seats[p.x, p.y];
                        votes[voter == Plague.Black ? players : voter]++;
                    }
                    int best = 0;
                    for (int i = 0; i < candidates; i++) best = Math.Max(best, votes[i]);
                    if (best == 0) continue;
                    int leaders = 0, mask = 0, leader = -1;
                    for (int i = 0; i < candidates; i++)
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
                    for (int index = 0; index < tail; index++)
                    {
                        var p = queue[index];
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
            foreach (long score in Scores)
            {
                Combined += score;
                TopScore = Math.Max(TopScore, score);
            }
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
