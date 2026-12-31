using System;
using System.Collections.Concurrent;
using System.Numerics;
using Strategio;

namespace SelfPlay;

// Transform order matches the game's controls: optional flip, then 0..3 right turns.
// Kind: 0 place, 1 siege, 2 fortify, 3 pass, 4 pierce. Scouting is deliberately unavailable.
public readonly record struct Choice(int Slot, int Transform, int X, int Y, int Kind, int TargetX = -1, int TargetY = -1)
{
    public int Cost(Match m) => m.Bag[Slot].Cells.Length;

    public bool Apply(Match m)
    {
        if (!m.CanAct || (uint)Slot >= m.Bag.Count || (uint)Transform >= 8 || (uint)Kind > 4) return false;
        m.Select(Slot);
        if (Kind == 3) return m.Pass();
        if (Transform >= 4) m.Flip();
        for (int i = Transform % 4; i > 0; i--) m.Rotate(true);
        var anchor = new Cell(X, Y);
        var target = new Cell(TargetX, TargetY);
        return Kind switch
        {
            1 => m.Siege(target, anchor),
            2 => m.Fortify(target, anchor),
            4 => m.Siege(target, anchor, pierce: true),
            _ => m.Place(anchor)
        };
    }

    public Cell[] Cells(Match m)
    {
        if (Kind == 3) return Array.Empty<Cell>();
        var output = new Cell[m.SingleFallback ? 1 : Cost(m)];
        CopyCells(m, output);
        return output;
    }

    // Only the new shape. A targeted piece has its own five slots in Encoder.
    public int CopyCells(Match m, Span<Cell> output)
    {
        if (Kind == 3) return 0;
        var shape = m.SingleFallback ? m.Footprint : Orientations.Of(m.Bag[Slot]).Shapes[Transform];
        Cell p = new(X, Y);
        for (int i = 0; i < shape.Cells.Length; i++) output[i] = p + shape.Cells[i];
        return shape.Cells.Length;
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
        int pos, left, maskOffset, legal;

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

        // On crowded boards a large piece can have no legal anchor anywhere.
        // Intersect shifted rows of empty squares to check up to 64 anchors
        // at once. Keep visiting the survivors in the original random order.
        public void Filter(Orientations variants, ReadOnlySpan<ulong> empty, Span<ulong> masks, ref int used)
        {
            maskOffset = used;
            int height = empty.Length - 4;
            for (int i = 0; i < variants.Count; i++)
            {
                var cells = variants.Shapes[variants.Distinct[i]].Cells;
                for (int y = 0; y < height; y++)
                {
                    ulong row = ulong.MaxValue;
                    foreach (var p in cells) row &= empty[y + p.y] >> p.x;
                    masks[used++] = row;
                    legal += BitOperations.PopCount(row);
                }
            }
            if (legal == 0) left = 0;
        }

        public bool Next(Match m, ReadOnlySpan<ulong> masks, out Choice choice)
        {
            choice = default;
            if (left == 0) return false;
            int w = m.Setup.Width, h = m.Setup.Height;
            var variants = Orientations.Of(m.SingleFallback ? m.Footprint : m.Bag[Slot]);
            int shift = BitOperations.TrailingZeroCount((uint)variants.Count);
            while (left > 0)
            {
                left--;
                // A square's eight symmetries give 1, 2, 4 or 8 variants.
                int orientation = pos & (variants.Count - 1);
                int transform = variants.Distinct[orientation];
                int anchor = pos >> shift;
                pos += stride;
                if (pos >= length) pos -= length;
                int x = anchor % w, y = anchor / w;
                if (legal > 0)
                {
                    if ((masks[maskOffset + orientation * h + y] & (1UL << x)) == 0) continue;
                    if (--legal == 0) left = 0;
                }
                else
                {
                    var shape = variants.Shapes[transform];
                    if (x + shape.Width > w || y + shape.Height > h) continue;
                    bool fits = true;
                    foreach (var p in shape.Cells)
                        if (m.Board[x + p.x, y + p.y] != -1) { fits = false; break; }
                    if (!fits) continue;
                }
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
        int slots = 0, orientations = 0;
        for (int i = 0; i < bag.Count; i++)
        {
            var shape = Orientations.Of(bag[i]);
            // Identical, mirrored and rotated copies have the same legal futures.
            if (keys[..slots].Contains(shape.Key)) continue;
            keys[slots] = shape.Key;
            int index = rng.Next(slots + 1);
            if (index != slots) cursors[slots] = cursors[index];
            cursors[index] = new Cursor(i, m.Board.Length * (m.SingleFallback ? 1 : shape.Count), rng);
            orientations += shape.Count;
            slots++;
        }
        bool dense = !m.SingleFallback && 2 * (m.Filled + m.Map.Plagued) >= m.Board.Length;
        int h = m.Setup.Height;
        Span<ulong> masks = stackalloc ulong[dense ? orientations * h : 0];
        if (dense)
        {
            // Four zero rows catch any overhang of a five-tile shape.
            Span<ulong> empty = stackalloc ulong[h + 4];
            empty.Clear();
            for (int x = 0; x < m.Setup.Width; x++)
                for (int y = 0; y < h; y++)
                    if (m.Board[x, y] == -1) empty[y] |= 1UL << x;
            int used = 0;
            for (int i = 0; i < slots; i++)
                cursors[i].Filter(Orientations.Of(bag[cursors[i].Slot]), empty, masks, ref used);
        }
        int count = 0;
        // Interleave distinct shapes so symmetric and awkward pieces get a turn.
        while (count < buffer.Length)
        {
            int before = count;
            for (int i = 0; i < slots && count < buffer.Length; i++)
                if (cursors[i].Next(m, masks, out var choice)) buffer[count++] = choice;
            if (count == before) break;
        }
        if (m.CanUseTactics && buffer.Length > 1)
            count = Tactics(m, rng, buffer, count);
        rng.Shuffle(buffer.AsSpan(0, count));
        return count;
    }

    // Derive legal tactics from the sampled placements. Keep separate reservoirs
    // for attacks, shields and piercing attacks by target type so a large
    // outbreak can't crowd out all other action types.
    static int Tactics(Match m, Random rng, Choice[] buffer, int builds)
    {
        const int groups = 6;
        int quota = Math.Max(1, buffer.Length / 12);
        Span<Choice> samples = stackalloc Choice[groups * quota];
        Span<int> totals = stackalloc int[groups];
        totals.Clear();
        Span<Cell> cells = stackalloc Cell[5];
        Span<int> seen = stackalloc int[20];
        int seat = m.Seat;
        for (int i = 0; i < builds && (m.Turn > 0 || m.Map.Plagued > 0); i++)
        {
            var move = buffer[i];
            int n = move.CopyCells(m, cells), used = 0;
            for (int j = 0; j < n; j++)
                foreach (var side in Cell.Sides)
                {
                    var q = cells[j] + side;
                    if (!m.InBounds(q)) continue;
                    int id = m.PieceId[q.x, q.y];
                    if (id == 0 || seen[..used].Contains(id)) continue;
                    seen[used++] = id;
                    bool shield = m.Fortified(id);
                    int owner = m.Board[q.x, q.y];
                    bool black = owner == Plague.Black;
                    if (owner != seat && (black || m.CanAttackPlayers) && m.SizeOf(id) <= n)
                    {
                        Sample(samples, totals, quota, black ? 2 : 0, move with { Kind = 1, TargetX = q.x, TargetY = q.y }, rng);
                        if (shield && m.CanPierceTarget(q))
                            Sample(samples, totals, quota, black ? 5 : 4, move with { Kind = 4, TargetX = q.x, TargetY = q.y }, rng);
                    }
                    if (!shield && (owner == seat || black))
                        Sample(samples, totals, quota, black ? 3 : 1, move with { Kind = 2, TargetX = q.x, TargetY = q.y }, rng);
                }
        }
        // Keep at least one regular placement. With very narrow searches,
        // select among the tactic types in random order.
        int max = buffer.Length - 1;
        int nSamples = 0;
        for (int i = 0; i < groups; i++) nSamples += Math.Min(quota, totals[i]);
        bool pass = m.CanPass && max > 0 && (nSamples < max || rng.Next(5) == 0);
        if (pass) max--;
        int count = Math.Min(builds, buffer.Length - (pass ? 1 : 0) - Math.Min(nSamples, max));
        if (pass) buffer[count++] = new Choice(rng.Next(m.Bag.Count), 0, 0, 0, 3);
        int start = rng.Next(groups);
        for (int i = 0; i < quota && count < buffer.Length; i++)
            for (int j = 0; j < groups && count < buffer.Length; j++)
            {
                int group = (start + j) % groups;
                if (totals[group] > i) buffer[count++] = samples[group * quota + i];
            }
        return count;
    }

    static void Sample(Span<Choice> samples, Span<int> totals, int quota, int group, Choice choice, Random rng)
    {
        int n = totals[group]++;
        int index = n < quota ? n : rng.Next(n + 1);
        if (index < quota) samples[group * quota + index] = choice;
    }
}
