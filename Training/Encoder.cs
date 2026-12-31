using Strategio;

namespace SelfPlay;

// Pack one observation into a mapped row. The network gets the exact map for
// free, both trays and the original deal. No seed or future draws are exposed.
static class Encoder
{
    internal const int Globals = 96, ActionShorts = 32, Planes = 12;
    public static int Bytes(int side, int k) => 4 * Globals + 2 * ActionShorts * k + side * side * Planes;

    static int Mask(Shape s)
    {
        int bits = 0;
        foreach (var p in s.Cells) bits |= 1 << (5 * p.y + p.x);
        return bits;
    }

    // Enumerate the 21 free polyominoes through size five. Index by a
    // normalized bitmask so rotations/reflections share one inventory slot.
    static readonly Dictionary<int, int> Types = IndexShapes();
    static Dictionary<int, int> IndexShapes()
    {
        var index = new Dictionary<int, int>();
        var queue = new Queue<Shape>();
        queue.Enqueue(new Shape(new[] { Cell.zero }));
        int type = 0;
        while (queue.TryDequeue(out var shape))
        {
            if (index.ContainsKey(Mask(shape))) continue;
            for (int i = 0; i < 4; i++)
            {
                index[Mask(shape)] = index[Mask(shape.Flip())] = type;
                shape = shape.Rotate(true);
            }
            type++;
            if (shape.Cells.Length == 5) continue;
            foreach (var p in shape.Cells)
                foreach (var side in Cell.Sides)
                    if (!shape.Cells.Contains(p + side)) queue.Enqueue(new Shape(shape.Cells.Append(p + side)));
        }
        if (type != 21) throw new InvalidOperationException("Unexpected inventory vocabulary.");
        return index;
    }

    public static int TypeOf(Shape shape) => Types[Mask(shape)];

    public static unsafe void Write(byte* row, int side, Match game, Node node, int[] deal)
    {
        int me = game.Seat, other = 1 - me;
        var map = game.Map;
        int w = game.Setup.Width, h = game.Setup.Height;
        int k = node.Choices.Length;
        new Span<byte>(row, Bytes(side, k)).Clear();
        float* g = (float*)row;
        float unit = MathF.Sqrt(w * h);
        g[0] = game.Setup.PlagueEnabled ? 1 : 0;
        g[1] = w / 64f; g[2] = h / 64f;
        g[3] = game.Turn / (float)game.TotalTurns;
        g[4] = game.FinalRound ? 1 : 0;
        g[5] = game.Remaining > 1 && game.SeatAt(game.Turn + 1) == me ? 1 : 0;
        g[6] = game.SingleFallback ? 1 : 0;
        g[7] = game.Setup.Deal / 256f;
        g[8] = (float)map.PlagueScore / Territory.Unit / unit;
        g[9] = game.Filled / unit;
        for (int i = 0; i < 2; i++)
        {
            int seat = me ^ i;
            int baseIndex = 10 + i * 7;
            g[baseIndex] = (float)map.Scores[seat] / Territory.Unit / unit;
            g[baseIndex + 1] = game.TileCount(seat) / unit;
            g[baseIndex + 2] = game.SkipCount(seat);
            // Slots 13 and 20 carry board positions, filled in after the scan.
            var tray = game.Tray(seat);
            g[baseIndex + 4] = tray.Count / (float)game.Setup.Deal;
            int tiles = 0;
            for (int j = 0; j < tray.Count; j++)
            {
                var shape = tray[j];
                g[32 + i * 21 + TypeOf(shape)] += 1;
                tiles += shape.Cells.Length;
            }
            g[baseIndex + 5] = tiles / unit;
            g[baseIndex + 6] = g[baseIndex] + game.PlayableTiles(seat) / unit;
        }
        g[24] = g[10] - g[17];
        g[25] = (float)(map.TopScore - map.PlagueScore) / Territory.Unit / unit;
        g[26] = g[16] - g[23];
        g[27] = game.Remaining / unit;
        g[28] = game.Turn % 2;
        // Retired opener identity. Keep this slot zero even on reused rows.
        g[29] = 0;
        g[30] = game.Round / (float)game.Setup.Deal;
        g[31] = (w * h - game.Filled - map.Plagued) / (float)(w * h);
        for (int i = 0; i < deal.Length; i++) g[74 + i] = deal[i];

        // A public rule of the current position. Individual targets and
        // skip costs are still checked when generating the legal actions.
        g[95] = game.CanAttackPlayers ? 1 : 0;
        short* actions = (short*)(g + Globals);
        byte* board = (byte*)(actions + k * ActionShorts);
        // Pack the three neighbor counts into five bits each. An action
        // touches at most 5 * 4 neighbors, so additions cannot carry between
        // the fields. A zero border also handles corners and diagonals.
        int pitch = w + 2;
        ushort* colors = stackalloc ushort[pitch * (h + 2)];
        new Span<ushort>(colors, pitch * (h + 2)).Clear();
        int newestId = 0, newestIndex = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                byte* a = board + Planes * (y * side + x);
                a[0] = 1;
                int seat = game.Board[x, y], id = game.PieceId[x, y];
                if (id != 0)
                {
                    if (id < newestId)
                    {
                        newestId = id;
                        newestIndex = 1 + x + w * y;
                    }
                    colors[(y + 1) * pitch + x + 1] = (ushort)(seat == me ? 1 : seat == other ? 32 : 1024);
                    a[seat == Plague.Black ? 3 : seat == me ? 1 : 2] = 1;
                    if (game.Fortified(id)) a[8] = 1;
                    a[9] = (byte)game.SizeOf(id);
                    if (x + 1 < w && game.PieceId[x + 1, y] == id) a[10] = 1;
                    if (y + 1 < h && game.PieceId[x, y + 1] == id) a[11] = 1;
                }
                // Multiple ownership planes can be set for split pockets.
                int mask = map.SharedBy[x, y], owner = map.Owner[x, y];
                if (owner == me || (mask & 1 << me) != 0) a[4] = 1;
                if (owner == other || (mask & 1 << other) != 0) a[5] = 1;
                if (owner == Plague.Black || (mask & 4) != 0) a[6] = 1;
                if (map.Enclosed[x, y]) a[7] = 1;
            }
        // Use the unpadded board in both slots. Zero means no such square.
        g[13] = newestIndex / (float)(w * h);
        g[20] = game.PendingBreach is Cell wall ? (1 + wall.x + w * wall.y) / (float)(w * h) : 0;

        Span<Cell> cells = stackalloc Cell[5];
        var bag = game.Bag;
        for (int i = 0; i < node.Count; i++)
        {
            short* a = actions + i * ActionShorts;
            var move = node.Choices[i];
            int count = move.CopyCells(game, cells);
            a[5] = 1;
            // Distinguish a piercing kill from a shield break. The target flag
            // at 29 identifies black pieces, whose tactics never incur a skip.
            a[6 + (move.Kind == 4 ? 1 : move.Kind)] = 1;
            if (move.Kind == 4) a[23] = 1;
            var shape = bag[move.Slot];
            a[10] = (short)shape.Cells.Length;
            a[11] = (short)count;
            a[12] = (short)move.X;
            a[13] = (short)move.Y;
            a[14] = (short)TypeOf(shape);
            if (move.Kind is 1 or 2 or 4)
            {
                int targetId = game.PieceId[move.TargetX, move.TargetY];
                var target = game.PieceCells(targetId);
                if (game.Fortified(targetId)) a[22] = 1;
                for (int j = 0; j < target.Count; j++)
                {
                    var q = target[j];
                    a[24 + j] = (short)(1 + q.x + side * q.y);
                    if (map.Enclosed[q.x, q.y]) a[31]++;
                }
                a[29] = (short)(targetId < 0 ? 1 : 0);
                a[30] = (short)target.Count;
            }
            int adjacent = 0, diagonal = 0;
            for (int j = 0; j < count; j++)
            {
                var p = cells[j];
                a[j] = (short)(1 + p.x + side * p.y);
                if (map.Enclosed[p.x, p.y]) a[15]++;
                if (p.x == 0 || p.y == 0 || p.x == w - 1 || p.y == h - 1) a[16]++;
                ushort* q = colors + (p.y + 1) * pitch + p.x + 1;
                adjacent += q[-1] + q[1] + q[-pitch] + q[pitch];
                diagonal += q[-pitch - 1] + q[-pitch + 1] + q[pitch - 1] + q[pitch + 1];
            }
            a[17] = (short)(adjacent & 31);
            a[18] = (short)((adjacent >> 5) & 31);
            a[19] = (short)(adjacent >> 10);
            a[20] = (short)(diagonal & 31);
            a[21] = (short)((diagonal >> 5) & 31);
        }
    }
}
