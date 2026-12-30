using System;
using System.Collections.Generic;

namespace Strategio
{
    // One point per exposed square. Inside a wall, each distinct boundary
    // square votes once. Tied regions and captured enemy squares score zero.
    public sealed class Territory
    {
        public readonly int[] Scores;
        public readonly int[,] Owner;
        public readonly bool[,] Enclosed, Occupied;

        public Territory(int[,] seats, int players)
        {
            int w = seats.GetLength(0), h = seats.GetLength(1);
            Owner = new int[w, h];
            Scores = new int[players];
            Enclosed = new bool[w, h];
            Occupied = new bool[w, h];
            var outside = new bool[w, h];
            var queue = new Queue<Cell>();
            bool Border(int x, int y) => x == 0 || y == 0 || x == w - 1 || y == h - 1;
            void Flood(int x, int y)
            {
                if (seats[x, y] >= 0 || outside[x, y]) return;
                outside[x, y] = true;
                queue.Enqueue(new Cell(x, y));
            }
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    Occupied[x, y] = seats[x, y] >= 0;
                    Owner[x, y] = -1;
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

            void Award(int x, int y, int seat)
            {
                Owner[x, y] = seat;
                Scores[seat]++;
            }
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    if (outside[x, y]) continue;
                    bool exposed = Occupied[x, y] && (Border(x, y) || outside[x - 1, y] ||
                        outside[x + 1, y] || outside[x, y - 1] || outside[x, y + 1]);
                    if (exposed) Award(x, y, seats[x, y]);
                    else Enclosed[x, y] = true;
                }

            var visited = new bool[w, h];
            var region = new List<Cell>();
            var boundary = new HashSet<Cell>();
            var votes = new int[players];
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    if (!Enclosed[x, y] || visited[x, y]) continue;
                    region.Clear();
                    boundary.Clear();
                    Array.Clear(votes, 0, players);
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
                            if (Enclosed[q.x, q.y])
                            {
                                if (visited[q.x, q.y]) continue;
                                visited[q.x, q.y] = true;
                                queue.Enqueue(q);
                            }
                            else if (Occupied[q.x, q.y] && boundary.Add(q))
                                votes[seats[q.x, q.y]]++;
                        }
                    }
                    int leader = -1, best = 0;
                    for (int i = 0; i < players; i++)
                    {
                        if (votes[i] > best) { leader = i; best = votes[i]; }
                        else if (votes[i] == best) leader = -1;
                    }
                    if (leader < 0) continue;
                    foreach (var p in region)
                        if (!Occupied[p.x, p.y] || seats[p.x, p.y] == leader)
                            Award(p.x, p.y, leader);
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
