using System;
using System.Collections.Concurrent;
using Strategio;

namespace SelfPlay;

// Transform order matches the game's controls: optional flip, then 0..3 right turns.
// Kind: 0 place, 1 siege, 2 fortify, 3 pass. Scouting is deliberately unavailable.
public readonly record struct Choice(int Slot, int Transform, int X, int Y, int Kind)
{
    public int Cost(Match m) => m.Bag[Slot].Cells.Length;

    public bool Apply(Match m)
    {
        if (!m.CanAct || (uint)Slot >= m.Bag.Count || (uint)Transform >= 8 || (uint)Kind > 3) return false;
        m.Select(Slot);
        var target = new Cell(X, Y);
        switch (Kind)
        {
            case 1: return m.Siege(target);
            case 2: return m.Fortify(target);
            case 3: return m.Pass();
        }
        if (Transform >= 4) m.Flip();
        for (int i = Transform % 4; i > 0; i--) m.Rotate(true);
        return m.Place(target);
    }

    public Cell[] Cells(Match m)
    {
        if (Kind == 3) return Array.Empty<Cell>();
        var output = new Cell[Kind == 0 ? (m.SingleFallback ? 1 : Cost(m)) : m.SizeOf(m.PieceId[X, Y])];
        CopyCells(m, output);
        return output;
    }

    // At most five affected cells. Callers encoding many actions can reuse one span.
    public int CopyCells(Match m, Span<Cell> output)
    {
        if (Kind == 3) return 0;
        Cell p = new(X, Y);
        if (Kind == 0)
        {
            var shape = m.SingleFallback ? m.Footprint : Orientations.Of(m.Bag[Slot]).Shapes[Transform];
            for (int i = 0; i < shape.Cells.Length; i++) output[i] = p + shape.Cells[i];
            return shape.Cells.Length;
        }
        // The entire connected piece is targeted, even when only one end touches us.
        int id = m.PieceId[X, Y], size = m.SizeOf(id), count = 1;
        output[0] = p;
        for (int i = 0; i < count && count < size; i++)
            foreach (var side in Cell.Sides)
            {
                var q = output[i] + side;
                if (m.InBounds(q) && m.PieceId[q.x, q.y] == id && !output[..count].Contains(q))
                    output[count++] = q;
            }
        return count;
    }
}

// Game shapes are normalized connected sets of 1..5 cells. Caching by the
// 5x5 occupancy mask bounds the cache to 91 shapes across all matches.
internal sealed class Orientations
{
    static readonly ConcurrentDictionary<int, Orientations> cache = new();
    public readonly Shape[] Shapes = new Shape[8];
    public readonly int[] Distinct = new int[8];
    public readonly int Key, Count;

    static int Mask(Shape shape)
    {
        int result = 0;
        foreach (var p in shape.Cells) result |= 1 << (5 * p.y + p.x);
        return result;
    }

    public static Orientations Of(Shape shape) =>
        cache.GetOrAdd(Mask(shape), static (_, s) => new Orientations(s), shape);

    Orientations(Shape original)
    {
        // A mask may first appear on any worker. Use a fixed cell order for
        // encoding regardless of that worker's original generation order.
        original = new Shape(original.Cells);
        Array.Sort(original.Cells, static (a, b) => (5 * a.y + a.x).CompareTo(5 * b.y + b.x));
        Key = int.MaxValue;
        Span<int> seen = stackalloc int[8];
        for (int i = 0; i < 8; i++)
        {
            Shapes[i] = i switch { 0 => original, 4 => original.Flip(), _ => Shapes[i - 1].Rotate(true) };
            int mask = Mask(Shapes[i]);
            Key = Math.Min(Key, mask);
            if (seen[..Count].Contains(mask)) continue;
            seen[Count] = mask;
            Distinct[Count++] = i;
        }
    }
}

public static class Actions
{
    // A coprime step traverses every (anchor, unique orientation) pair once.
    // Stop as soon as the sample is full, without enumerating the action space.
    struct Cursor
    {
        public readonly int Slot;
        readonly int stride, length;
        int pos, left;

        public Cursor(int slot, int length, Random rng)
        {
            Slot = slot;
            left = this.length = length;
            pos = rng.Next(length);
            do
            {
                stride = rng.Next(1, length);
            } while (!Coprime(stride, length));
        }

        static bool Coprime(int x, int y)
        {
            while (y != 0) (x, y) = (y, x % y);
            return x == 1;
        }

        public bool Next(Match m, out Choice choice)
        {
            choice = default;
            if (left == 0) return false;
            int w = m.Setup.Width, h = m.Setup.Height;
            var variants = Orientations.Of(m.SingleFallback ? m.Footprint : m.Bag[Slot]);
            while (left > 0)
            {
                left--;
                int transform = variants.Distinct[pos % variants.Count];
                int anchor = pos / variants.Count;
                pos += stride;
                if (pos >= length) pos -= length;
                int x = anchor % w, y = anchor / w;
                var shape = variants.Shapes[transform];
                if (x + shape.Width > w || y + shape.Height > h) continue;
                bool fits = true;
                foreach (var p in shape.Cells)
                    if (m.Board[x + p.x, y + p.y] != -1) { fits = false; break; }
                if (!fits) continue;
                choice = new Choice(Slot, transform, x, y, 0);
                return true;
            }
            return false;
        }
    }

    public static int Generate(Match m, Random rng, Choice[] buffer)
    {
        if (!m.CanAct || buffer.Length == 0) return 0;
        var bag = m.Bag;
        Span<Cursor> cursors = stackalloc Cursor[bag.Count];
        Span<int> keys = stackalloc int[bag.Count];
        int slots = 0;
        for (int i = 0; i < bag.Count; i++)
        {
            var shape = Orientations.Of(bag[i]);
            // Identical, mirrored and rotated copies have the same legal futures.
            if (keys[..slots].Contains(shape.Key)) continue;
            keys[slots] = shape.Key;
            int index = rng.Next(slots + 1);
            if (index != slots) cursors[slots] = cursors[index];
            cursors[index] = new Cursor(i, m.Board.Length * (m.SingleFallback ? 1 : shape.Count), rng);
            slots++;
        }
        int count = 0;
        if (m.CanUseTactics && buffer.Length > 1)
            count = Tactics(m, rng, cursors[..slots], buffer);
        // Interleave distinct shapes so symmetric and awkward pieces get a turn.
        while (count < buffer.Length)
        {
            int before = count;
            for (int i = 0; i < slots && count < buffer.Length; i++)
                if (cursors[i].Next(m, out var choice)) buffer[count++] = choice;
            if (count == before) break;
        }
        rng.Shuffle(buffer.AsSpan(0, count));
        return count;
    }

    static int Tactics(Match m, Random rng, ReadOnlySpan<Cursor> slots, Choice[] buffer)
    {
        int seat = m.Seat;
        int quota = Math.Max(1, Math.Min(m.Turn, buffer.Length / 16));
        Span<Cell> siege = stackalloc Cell[quota];
        Span<Cell> fortify = stackalloc Cell[quota];
        int enemies = 0, friends = 0;
        if (m.TileCount(seat) > 0)
        {
            int maxCost = 0;
            foreach (var s in slots) maxCost = Math.Max(maxCost, m.Bag[s.Slot].Cells.Length);
            bool canSiege = m.SiegeLeft(seat) > 0;
            Span<byte> seen = stackalloc byte[m.Turn + 1];
            seen.Clear();
            for (int x = 0; x < m.Setup.Width; x++)
                for (int y = 0; y < m.Setup.Height; y++)
                {
                    int id = m.PieceId[x, y];
                    if (id == 0 || seen[id] != 0) continue;
                    int owner = m.Board[x, y];
                    var target = new Cell(x, y);
                    if (owner == seat)
                    {
                        seen[id] = 1;
                        if (!m.Fortified(id)) Sample(fortify, ref friends, target, rng);
                    }
                    else if (canSiege && !m.Protected(owner) && m.SizeOf(id) <= maxCost)
                    {
                        foreach (var d in Cell.Sides)
                        {
                            var q = target + d;
                            if (!m.InBounds(q) || m.Board[q.x, q.y] != seat) continue;
                            seen[id] = 1;
                            Sample(siege, ref enemies, target, rng);
                            break;
                        }
                    }
                    else seen[id] = 1;
                }
        }
        // Reserve at least one construction option, even for very small buffers.
        int count = 0, limit = buffer.Length - 1;
        for (int i = 0; i < quota && count < limit; i++)
        {
            if (i < enemies)
            {
                var p = siege[i];
                int cost = m.SizeOf(m.PieceId[p.x, p.y]);
                buffer[count++] = new Choice(Payment(m, slots, cost, rng), 0, p.x, p.y, 1);
            }
            if (i < friends && count < limit)
            {
                var p = fortify[i];
                buffer[count++] = new Choice(Payment(m, slots, 1, rng), 0, p.x, p.y, 2);
            }
        }
        if (count < limit && m.CanPass)
            buffer[count++] = new Choice(Payment(m, slots, 1, rng), 0, 0, 0, 3);
        return count;
    }

    // Reservoir sample whole pieces, independent of their size or board position.
    static void Sample(Span<Cell> targets, ref int count, Cell cell, Random rng)
    {
        int i = count < targets.Length ? count : rng.Next(count + 1);
        if (i < targets.Length) targets[i] = cell;
        count++;
    }

    // The slot order is shuffled. Mix low-cost sacrifices with other legal costs.
    static int Payment(Match m, ReadOnlySpan<Cursor> slots, int minimum, Random rng)
    {
        int pick = -1, best = int.MaxValue;
        bool cheapest = rng.Next(2) == 0;
        foreach (var s in slots)
        {
            int size = m.Bag[s.Slot].Cells.Length;
            if (size < minimum || size >= best) continue;
            pick = s.Slot;
            if (!cheapest || size == minimum) break;
            best = size;
        }
        return pick;
    }
}
