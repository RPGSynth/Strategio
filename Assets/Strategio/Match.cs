using System;
using System.Collections.Generic;
using System.Linq;

namespace Strategio
{
    public sealed class Rules
    {
        public const int Minimum = 4, Maximum = 64, MaxSeats = 16;
        public int Width = 16, Height = 16, Players = 4, Rounds;
        // The recovered scene dealt 75 shapes for 25 x 25. Deal whole rounds.
        public int Deal => Rounds == 0 ? Math.Max(1, (int)Math.Round(0.12 * Width * Height / Players)) : Rounds;
        public Rules Validated()
        {
            var r = (Rules)MemberwiseClone();
            r.Width = Math.Clamp(Width, Minimum, Maximum);
            r.Height = Math.Clamp(Height, Minimum, Maximum);
            r.Players = Math.Clamp(Players, 1, MaxSeats);
            r.Rounds = Math.Clamp(Rounds, 0, Math.Min(999, r.Width * r.Height / r.Players));
            return r;
        }
    }

    public sealed class Shape
    {
        public readonly Cell[] Cells;
        public readonly int Width, Height;
        public Shape(IEnumerable<Cell> cells)
        {
            var points = cells.ToArray();
            int x = points.Min(p => p.x), y = points.Min(p => p.y);
            Cells = points.Select(p => new Cell(p.x - x, p.y - y)).ToArray();
            Width = 1 + Cells.Max(p => p.x);
            Height = 1 + Cells.Max(p => p.y);
        }
        public Shape Rotate(bool right) => new Shape(Cells.Select(p => right ? new Cell(-p.y, p.x) : new Cell(p.y, -p.x)));
        public Shape Flip() => new Shape(Cells.Select(p => new Cell(-p.x, p.y)));
        public Cell Pivot => Cells.OrderBy(p => Math.Abs(2 * p.x - Width + 1) + Math.Abs(2 * p.y - Height + 1)).First();
    }

    public sealed class Match
    {
        public readonly Rules Setup;
        public readonly List<Shape> Bag = new List<Shape>();
        public readonly int[,] Board, PieceId;
        public Territory Map { get; private set; }
        public int Turn => history.Count;
        public int Seat => Turn % Setup.Players;
        public int Round => Math.Min(Setup.Deal, Turn / Setup.Players + 1);
        public int Filled { get; private set; }
        public bool Finished => Bag.Count == 0 || Filled == Board.Length;

        public Shape Hand { get; private set; }
        public int Selected { get; private set; }
        public int LastPlaced => Turn > 0 && history.Peek().Placed ? Turn : -1;
        public bool HasMove { get; private set; }
        public bool CanUndo => Turn > 0;
        public int[] Ranking => Enumerable.Range(0, Setup.Players).OrderByDescending(i => Map.Scores[i]).ToArray();

        sealed class Move
        {
            public int Index, Owner, Id;
            public Shape Original, Oriented;
            public Cell[] Squares;
            public bool Placed;
        }
        readonly Stack<Move> history = new Stack<Move>();

        public Match(Rules rules, int seed)
        {
            Setup = rules.Validated();
            Board = new int[Setup.Width, Setup.Height];
            PieceId = new int[Setup.Width, Setup.Height];
            for (int x = 0; x < Setup.Width; x++)
                for (int y = 0; y < Setup.Height; y++) Board[x, y] = -1;
            var rng = new Random(seed);
            for (int i = 0; i < Setup.Deal * Setup.Players; i++)
            {
                var cells = RandomPolyomino.Generate(rng.Next(1, 6), rng);
                Bag.Add(new Shape(cells.Select(p => new Cell(p.x, p.y))));
            }
            Refresh();
        }

        public void Select(int index)
        {
            if (index < 0 || index >= Bag.Count) return;
            Selected = index;
            Hand = Bag[index];
        }

        public void Rotate(bool right) { if (Hand != null) Hand = Hand.Rotate(right); }
        public void Flip() { if (Hand != null) Hand = Hand.Flip(); }
        public bool InBounds(Cell p) => p.Inside(Setup.Width, Setup.Height);

        bool Fits(Shape shape, Cell anchor)
        {
            if (anchor.x < 0 || anchor.y < 0 || anchor.x + shape.Width > Setup.Width || anchor.y + shape.Height > Setup.Height)
                return false;
            foreach (var off in shape.Cells)
                if (Board[anchor.x + off.x, anchor.y + off.y] >= 0) return false;
            return true;
        }

        public bool CanPlace(Cell anchor) => Hand != null && Fits(Hand, anchor);

        void Refresh()
        {
            Map = new Territory(Board, Setup.Players);
            HasMove = false;
            Hand = null;
            Selected = -1;
            if (Finished) return;
            Select(0);
            // At most a few dozen distinct orientations, even in a very large bag.
            var tried = new HashSet<string>();
            for (int i = 0; i < Bag.Count; i++)
            {
                var shape = Bag[i];
                if (shape.Cells.Length > Board.Length - Filled) continue;
                for (int r = 0; r < 8; r++)
                {
                    if (r == 4) shape = shape.Flip();
                    var key = string.Join(",", shape.Cells.Select(p => p.x + 8 * p.y).OrderBy(n => n));
                    if (tried.Add(key))
                        for (int y = 0; y <= Setup.Height - shape.Height; y++)
                            for (int x = 0; x <= Setup.Width - shape.Width; x++)
                                if (Fits(shape, new Cell(x, y)))
                                {
                                    Select(i);
                                    Hand = shape;
                                    HasMove = true;
                                    return;
                                }
                    shape = shape.Rotate(true);
                }
            }
        }

        void Write(Cell[] squares, int seat, int id)
        {
            foreach (Cell p in squares)
            {
                Board[p.x, p.y] = seat;
                PieceId[p.x, p.y] = id;
            }
            Filled += seat < 0 ? -squares.Length : squares.Length;
        }

        void Spend(Move move)
        {
            move.Index = Selected;
            move.Original = Bag[Selected];
            move.Oriented = Hand;
            Bag.RemoveAt(Selected);
            history.Push(move);
            Refresh();
        }

        public bool Place(Cell anchor)
        {
            if (Finished || !CanPlace(anchor)) return false;
            var cells = Hand.Cells.Select(c => c + anchor).ToArray();
            Write(cells, Seat, Turn + 1);
            Spend(new Move { Squares = cells, Placed = true });
            return true;
        }

        public bool Remove(Cell target)
        {
            if (Finished || !InBounds(target)) return false;
            int id = PieceId[target.x, target.y];
            if (id == 0) return false;
            int owner = Board[target.x, target.y];
            var cells = new List<Cell>();
            for (int x = 0; x < Setup.Width; x++)
                for (int y = 0; y < Setup.Height; y++)
                    if (PieceId[x, y] == id) cells.Add(new Cell(x, y));
            var removed = cells.ToArray();
            Write(removed, -1, 0);
            Spend(new Move { Squares = removed, Owner = owner, Id = id });
            return true;
        }

        public void Pass()
        {
            if (!Finished) Spend(new Move());
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            var move = history.Pop();
            if (move.Placed) Write(move.Squares, -1, 0);
            else if (move.Squares != null) Write(move.Squares, move.Owner, move.Id);
            Bag.Insert(move.Index, move.Original);
            Refresh();
            Select(move.Index);
            Hand = move.Oriented;
            return true;
        }
    }
}
