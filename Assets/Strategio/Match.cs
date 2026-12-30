using System;
using System.Collections.Generic;
using System.Linq;

namespace Strategio
{
    public sealed class Rules
    {
        public const int Minimum = 8, Maximum = 64, MinSeats = 2, MaxSeats = 16;
        public const int SquaresPerPlayer = 32, MinRounds = 4;
        public bool PlagueEnabled = true;
        public int MinSide => PlagueEnabled ? Minimum : 4;
        public int MinDeal => PlagueEnabled ? MinRounds : 1;
        public int Width = 16, Height = 16, Players = 4, Rounds;
        // A balanced set averages three squares per turn for each side.
        // Automatic deals aim for 72% coverage, leaving room for walls.
        public int MaxRounds => Math.Min(999, Width * Height / ((PlagueEnabled ? 6 : 1) * Players));
        public int Deal
        {
            get
            {
                if (Rounds > 0) return Rounds;
                double perSeat = (double)Width * Height / Players;
                int classic = Math.Max(1, (int)Math.Round(.12 * perSeat));
                return PlagueEnabled ? Math.Max(MinRounds, classic) :
                    Math.Max(classic, Math.Min(7, (int)Math.Ceiling(perSeat / 5)));
            }
        }
        public void FitBoard(bool keepHeight = false)
        {
            Players = Math.Clamp(Players, MinSeats, MaxSeats);
            Width = Math.Clamp(Width, MinSide, Maximum);
            Height = Math.Clamp(Height, MinSide, Maximum);
            int area = SquaresPerPlayer * Players;
            if (PlagueEnabled && Width * Height < area)
            {
                if (keepHeight) Width = (area + Height - 1) / Height;
                else Height = (area + Width - 1) / Width;
            }
            Rounds = Rounds <= 0 ? 0 : Math.Clamp(Rounds, MinDeal, MaxRounds);
        }
        public Rules Validated()
        {
            var r = (Rules)MemberwiseClone();
            r.FitBoard(keepHeight: Height > Width);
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
        public readonly int[,] Board, PieceId;
        public Territory Map { get; private set; }
        public int Turn => history.Count;
        public int TotalTurns => Setup.Players * Setup.Deal;
        public readonly int OpeningSeat;
        public static int DrawOpeningSeat(int seed, int players) => new Random(seed ^ 0x3513D72).Next(players);
        // All seats open once per cycle. Draw without replacement, then play
        // clockwise from the drawn opener. Undo never rerolls the order.
        readonly int[] openers;
        static int[] DrawOrder(Rules rules, int seed, int first)
        {
            var rng = new Random(seed ^ 0x5C14B90);
            int seats = rules.Players;
            int[] order = new int[rules.Deal];
            int[] choices = new int[seats];
            int previous = -1;
            for (int start = 0; start < order.Length; start += seats)
            {
                for (int i = 0; i < seats; i++) choices[i] = i;
                int pick = start == 0 ? first : (previous + 1 + rng.Next(seats - 1)) % seats;
                choices[pick] = 0;
                choices[0] = pick;
                for (int i = 1; i < seats; i++)
                {
                    int j = rng.Next(i, seats);
                    (choices[i], choices[j]) = (choices[j], choices[i]);
                }
                Array.Copy(choices, 0, order, start, Math.Min(seats, order.Length - start));
                previous = choices[seats - 1];
            }
            return order;
        }
        public int SeatAt(int turn) => (openers[turn / Setup.Players] + turn % Setup.Players) % Setup.Players;
        public int Seat => SeatAt(Math.Min(Turn, TotalTurns - 1));
        public int Round => Math.Min(Setup.Deal, Turn / Setup.Players + 1);
        public bool FinalRound => Round == Setup.Deal;
        public bool PlagueWins => Finished && Setup.PlagueEnabled && Map.PlagueScore >= Map.Combined;
        public bool PlayersWin => Finished && !PlagueWins;
        public Plague.Growth LastGrowth => Turn == 0 ? Plague.Growth.None : history[Turn - 1].Growth;
        // A tactic can advance over one or several skipped seats, even across a
        // change of opener. Keep one history entry per scheduled turn so IDs,
        // round numbers and outbreak seeds all use the same timeline.
        public int LastActionTurn
        {
            get
            {
                int t = Turn;
                while (t > 0 && history[t - 1].Kind == Action.Skip) t--;
                return t;
            }
        }
        public IReadOnlyList<int> LastSkipped
        {
            get
            {
                int t = LastActionTurn;
                if (Turn == t) return Array.Empty<int>();
                var result = new int[Turn - t];
                for (int i = t; i < Turn; i++) result[i - t] = history[i].Actor;
                return result;
            }
        }
        public IReadOnlyList<Cell> LastBlack
        {
            get
            {
                if (Turn == 0) return Array.Empty<Cell>();
                int t = LastActionTurn;
                if (t == Turn) return history[t - 1].Black;
                var cells = new List<Cell>();
                for (int i = t - 1; i < Turn; i++) cells.AddRange(history[i].Black);
                return cells;
            }
        }
        // Derive the remaining response from history so undo and search
        // branches cannot extend or lose it. Consecutive sieges never stack.
        public bool SmallerNextDraw => plague != null && plague.SiegeRelief && !Finished &&
            Turn > 0 && history[Turn - 1].ClearedGroup;
        internal double ProjectedGrowth => plague == null || Finished ? 0 :
            (Remaining - 1) * plague.MeanSize + (SmallerNextDraw ? plague.SiegeMeanSize : plague.MeanSize);
        public bool Finished => Turn >= TotalTurns;
        public int Filled { get; private set; }
        public bool Scouting { get; private set; }
        public bool Reveal => Finished || Scouting;
        public bool CanAct => !Finished && !Scouting;
        public bool CanUseTactics => CanAct;
        public bool CanScout => CanAct && !FinalRound;
        public bool CanPass => CanAct && !FinalRound;
        public int Remaining => TotalTurns - Turn;
        public IReadOnlyList<Shape> Bag => trays[Seat];
        public IReadOnlyList<Shape> Tray(int seat) => trays[seat];
        public Shape Hand { get; private set; }
        public int Selected { get; private set; }
        public int LastPlaced => Turn > 0 && history[LastActionTurn - 1].Squares != null ? LastActionTurn : 0;
        public int LastActor => Turn > 0 ? history[LastActionTurn - 1].Actor : -1;
        public int[] Ranking => Enumerable.Range(0, Setup.Players).OrderByDescending(i => Map.Scores[i]).ToArray();
        public int[] Winners
        {
            get
            {
                if (!PlayersWin) return Array.Empty<int>();
                long best = Map.Scores.Max();
                return Enumerable.Range(0, Setup.Players).Where(i => Map.Scores[i] == best).ToArray();
            }
        }
        public bool SingleFallback { get; private set; }
        public Shape Footprint => SingleFallback ? single : Hand;
        public bool SkipsNext(int seat) => pendingSkip[seat];
        // A skip consumes time, not another shape. At most the largest N
        // remaining pieces can be played in N available slots.
        internal int PlayableTiles(int seat)
        {
            if (Finished) return 0;
            int slots = Setup.Deal - Turn / Setup.Players - (pendingSkip[seat] ? 1 : 0);
            for (int i = Turn - Turn % Setup.Players; i < Turn; i++)
                if (SeatAt(i) == seat) slots--;
            int omit = trays[seat].Count - slots;
            int tilesLeft = 0;
            Span<int> sizes = stackalloc int[6];
            sizes.Clear();
            foreach (var piece in trays[seat])
            {
                int size = piece.Cells.Length;
                tilesLeft += size;
                sizes[size]++;
            }
            for (int i = 1; i < sizes.Length && omit > 0; i++)
            {
                int drop = Math.Min(omit, sizes[i]);
                tilesLeft -= drop * i;
                omit -= drop;
            }
            return tilesLeft;
        }
        public int TileCount(int seat) => tiles[seat];
        public bool Fortified(int id) => shields.Contains(id);
        // Positive IDs identify the played shape, negative IDs the Plague
        // response on that same turn. Adjacent black shapes stay distinct.
        public IReadOnlyList<Cell> PieceCells(int id) =>
            id < 0 ? history[-id - 1].Black : history[id - 1].Squares;
        public int SizeOf(int id) => PieceCells(id).Count;
        public bool CanUndo => Turn > 0 && CanAct && !rewound && history[LastActionTurn - 1].Kind != Action.Scout;
        public int Approver => LastActor == Seat ? (Seat + 1) % Setup.Players : LastActor;

        enum Action { Place, Siege, Fortify, Scout, Pass, Skip }
        sealed class Move
        {
            public Action Kind;
            public int Index, Actor, Owner, Id, PreviousHit, PreviousTurn;
            public bool Absorbed;
            public bool ClearedGroup => Kind == Action.Siege && Owner >= 0 && !Absorbed && Victim.Length >= 2;
            public Shape Original, Oriented;
            public Cell[] Squares, Victim;
            public Cell[] Black = Array.Empty<Cell>();
            public Plague.Growth Growth;
        }

        static readonly Shape single = new Shape(new[] { new Cell(0, 0) });
        readonly List<Move> history;
        readonly List<Shape>[] trays;
        readonly HashSet<int> shields;
        readonly int[] lastHit, lastTurn, tiles;
        readonly bool[] pendingSkip;
        readonly Plague plague;
        int unspent;
        bool rewound;

        public Match(Rules rules, int seed, int openingSeat = 0)
        {
            Setup = rules.Validated();
            history = new List<Move>();
            shields = new HashSet<int>();
            OpeningSeat = Math.Clamp(openingSeat, 0, Setup.Players - 1);
            openers = DrawOrder(Setup, seed, OpeningSeat);
            Board = new int[Setup.Width, Setup.Height];
            PieceId = new int[Setup.Width, Setup.Height];
            for (int x = 0; x < Setup.Width; x++)
                for (int y = 0; y < Setup.Height; y++) Board[x, y] = -1;
            int n = Setup.Players;
            lastHit = new int[n]; lastTurn = new int[n]; pendingSkip = new bool[n]; tiles = new int[n];
            trays = new List<Shape>[n];
            var deal = DealShapes(new Random(seed));
            for (int i = 0; i < n; i++) trays[i] = new List<Shape>(deal);
            if (Setup.PlagueEnabled)
            {
                plague = new Plague(trays.SelectMany(t => t), seed, Setup);
                unspent = deal.Sum(s => s.Cells.Length) * n;
            }
            Refresh();
        }

        // Search can sample a different future for the Plague without
        // changing the original deal, seat order or any previous outbreak.
        public Match Fork(int? simulatedPlagueSeed = null) => new Match(this, simulatedPlagueSeed);

        Match(Match source, int? simulatedPlagueSeed)
        {
            Setup = source.Setup.Validated();
            OpeningSeat = source.OpeningSeat;
            openers = source.openers;
            Board = (int[,])source.Board.Clone();
            PieceId = (int[,])source.PieceId.Clone();
            lastHit = (int[])source.lastHit.Clone();
            lastTurn = (int[])source.lastTurn.Clone();
            pendingSkip = (bool[])source.pendingSkip.Clone();
            tiles = (int[])source.tiles.Clone();
            shields = new HashSet<int>(source.shields);

            // Committed moves, shapes and territory maps are read-only
            // snapshots. Each branch replaces its map on its next move.
            history = new List<Move>(source.Turn + 1);
            history.AddRange(source.history);
            trays = new List<Shape>[Setup.Players];
            for (int i = 0; i < trays.Length; i++) trays[i] = new List<Shape>(source.trays[i]);
            Map = source.Map;
            Hand = source.Hand;
            Selected = source.Selected;
            SingleFallback = source.SingleFallback;
            plague = source.plague?.Fork(simulatedPlagueSeed);
            unspent = source.unspent;
            rewound = source.rewound;
            Scouting = source.Scouting;
            Filled = source.Filled;
        }

        List<Shape> DealShapes(Random rng)
        {
            // Each full set contains sizes 1..5 in a random order. In a short
            // match use a spread of sizes rather than drawing only tiny pieces.
            int rounds = Setup.Deal;
            int[] sizes = new int[rounds];
            for (int start = 0; start < rounds; start += 5)
            {
                int count = Math.Min(5, rounds - start);
                for (int j = 0; j < count; j++)
                {
                    int k = start + rng.Next(j + 1);
                    sizes[start + j] = sizes[k];
                    sizes[k] = count == 1 ? 3 : 1 + (int)Math.Round(4.0 * j / (count - 1));
                }
            }
            // Crowded classic games can use smaller boards and longer deals.
            int excess = sizes.Sum() - Board.Length / Setup.Players;
            for (int size = 5; size > 1 && excess > 0; size--)
                for (int i = 0; i < rounds && excess > 0; i++)
                    if (sizes[i] == size) { sizes[i]--; excess--; }
            var result = new List<Shape>(rounds);
            foreach (int size in sizes)
            {
                var cells = RandomPolyomino.Generate(size, rng);
                var shape = new Shape(cells.Select(p => new Cell(p.x, p.y)));
                if (Math.Max(shape.Width, shape.Height) > Math.Max(Setup.Width, Setup.Height))
                    shape = new Shape(new[] { new Cell(0, 0), new Cell(0, 1), new Cell(0, 2), new Cell(1, 2), new Cell(2, 2) });
                result.Add(shape);
            }
            return result;
        }

        public void Select(int index)
        {
            if (!CanAct || index < 0 || index >= Bag.Count) return;
            Selected = index;
            Hand = Bag[index];
        }
        public void Rotate(bool right) { if (CanAct) Hand = Hand.Rotate(right); }
        public void Flip() { if (CanAct) Hand = Hand.Flip(); }
        public bool InBounds(Cell p) => p.Inside(Setup.Width, Setup.Height);
        bool Fits(Shape shape, Cell anchor)
        {
            if (anchor.x < 0 || anchor.y < 0 || anchor.x > Setup.Width - shape.Width || anchor.y > Setup.Height - shape.Height)
                return false;
            foreach (var off in shape.Cells)
                if (Board[anchor.x + off.x, anchor.y + off.y] != -1) return false;
            return true;
        }
        public bool CanPlace(Cell anchor) => CanAct && Fits(Footprint, anchor);

        void Refresh()
        {
            Map = new Territory(Board, Setup.Players);
            Hand = null;
            Selected = -1;
            SingleFallback = false;
            if (!CanAct) return;
            Select(0);
            var tried = new HashSet<int>();
            for (int i = 0; i < Bag.Count; i++)
            {
                var shape = Bag[i];
                for (int r = 0; r < 8; r++)
                {
                    if (r == 4) shape = shape.Flip();
                    int key = 0;
                    foreach (var p in shape.Cells) key |= 1 << (p.x + 5 * p.y);
                    if (tried.Add(key))
                        for (int y = 0; y <= Setup.Height - shape.Height; y++)
                            for (int x = 0; x <= Setup.Width - shape.Width; x++)
                                if (Fits(shape, new Cell(x, y)))
                                {
                                    Select(i);
                                    Hand = shape;
                                    return;
                                }
                    shape = shape.Rotate(true);
                }
            }
            // Only if every orientation of every remaining shape is blocked.
            SingleFallback = true;
        }

        void Write(Cell[] squares, int owner, int id, bool erase = false)
        {
            foreach (var p in squares)
            {
                Board[p.x, p.y] = erase ? -1 : owner;
                PieceId[p.x, p.y] = erase ? 0 : id;
            }
            if (owner == Plague.Black) return;
            int delta = erase ? -squares.Length : squares.Length;
            Filled += delta;
            tiles[owner] += delta;
        }
        void Advance(Move move, ref int black)
        {
            int seat = Seat;
            move.Actor = seat;
            move.PreviousTurn = lastTurn[seat];
            lastTurn[seat] = Turn + 1;
            history.Add(move);
            if (plague == null) return;
            // Keep space for every remaining shape and at least one black
            // tile per scheduled slot, including any automatic skips.
            int capacity = Board.Length - Filled - black - unspent - Remaining;
            bool afterSiege = move.ClearedGroup || (Turn >= 2 && history[Turn - 2].ClearedGroup);
            move.Black = plague.Draw(Board, Turn, black, capacity, out move.Growth, afterSiege);
            Write(move.Black, Plague.Black, -Turn);
            black += move.Black.Length;
        }

        void Spend(Move move)
        {
            int actor = Seat;
            move.Index = Selected;
            move.Original = Bag[Selected];
            move.Oriented = Hand;
            trays[actor].RemoveAt(Selected);
            if (plague != null) unspent -= move.Original.Cells.Length;
            int black = Map.Plagued;
            if (move.Kind == Action.Siege && move.Owner == Plague.Black && !move.Absorbed)
                black -= move.Victim.Length;
            if (move.Kind == Action.Siege || move.Kind == Action.Fortify)
                pendingSkip[actor] = !FinalRound;
            Advance(move, ref black);
            while (!Finished && pendingSkip[Seat])
            {
                pendingSkip[Seat] = false;
                Advance(new Move { Kind = Action.Skip }, ref black);
            }
            rewound = false;
            Refresh();
        }

        bool Build(Cell anchor, Move move)
        {
            move.Squares = Footprint.Cells.Select(c => c + anchor).ToArray();
            Write(move.Squares, Seat, Turn + 1);
            Spend(move);
            return true;
        }

        public bool Place(Cell anchor) => CanPlace(anchor) && Build(anchor, new Move { Kind = Action.Place });

        public bool Protected(int owner)
        {
            if (owner == Plague.Black) return false;
            int hit = lastHit[owner];
            return hit > 0 && ((hit - 1) / Setup.Players == Turn / Setup.Players || hit > lastTurn[owner]);
        }

        public string TargetError(Cell target, bool fortify)
        {
            if (!CanUseTactics) return "Tactics unavailable.";
            if (!InBounds(target) || PieceId[target.x, target.y] == 0) return "Choose a piece on the board.";
            int id = PieceId[target.x, target.y], owner = Board[target.x, target.y];
            if (fortify)
            {
                if (owner != Seat && owner != Plague.Black) return "Shield your own piece or the Plague.";
                return Fortified(id) ? "This piece already has a shield." : null;
            }
            if (owner == Seat) return "Attack a rival or the Plague.";
            if (Protected(owner)) return "That player is protected after a siege.";
            if (Footprint.Cells.Length < SizeOf(id)) return "Place at least " + SizeOf(id) + " tiles to attack.";
            return null;
        }

        public string TacticError(Cell anchor, Cell target, bool fortify)
        {
            string reason = TargetError(target, fortify);
            if (reason != null) return reason;
            if (!CanPlace(anchor)) return "Place the entire shape on empty squares.";
            int id = PieceId[target.x, target.y];
            foreach (var offset in Footprint.Cells)
                foreach (var side in Cell.Sides)
                {
                    var q = anchor + offset + side;
                    if (InBounds(q) && PieceId[q.x, q.y] == id) return null;
                }
            return "Your new shape must share an edge with the target.";
        }

        public bool Siege(Cell target, Cell anchor)
        {
            if (TacticError(anchor, target, false) != null) return false;
            int id = PieceId[target.x, target.y], owner = Board[target.x, target.y];
            var move = new Move
            {
                Kind = Action.Siege, Owner = owner, Id = id,
                PreviousHit = owner >= 0 ? lastHit[owner] : 0,
                Victim = id < 0 ? history[-id - 1].Black : history[id - 1].Squares,
                Absorbed = shields.Remove(id)
            };
            if (!move.Absorbed) Write(move.Victim, owner, id, true);
            if (owner >= 0) lastHit[owner] = Turn + 1;
            return Build(anchor, move);
        }

        public bool Fortify(Cell target, Cell anchor)
        {
            if (TacticError(anchor, target, true) != null) return false;
            int id = PieceId[target.x, target.y];
            shields.Add(id);
            return Build(anchor, new Move { Kind = Action.Fortify, Id = id });
        }

        public bool Scout()
        {
            if (!CanScout) return false;
            Scouting = true;
            Spend(new Move { Kind = Action.Scout });
            return true;
        }
        public void EndScout()
        {
            if (!Scouting) return;
            Scouting = false;
            Refresh();
        }
        public bool Pass()
        {
            if (!CanPass) return false;
            Spend(new Move { Kind = Action.Pass });
            return true;
        }

        // Pass-and-play consent. Never permit replaying a revealed scout or
        // rewinding multiple multiplayer moves on a single approval.
        public bool Undo(int approvalSeat = -1)
        {
            if (!CanUndo || approvalSeat != Approver) return false;
            // Roll back the action and all the skipped slots it advanced over.
            // Remove outbreaks before restoring the victim, since the freed
            // squares may already have been occupied by a new black shape.
            Move move;
            do
            {
                move = history[Turn - 1];
                history.RemoveAt(Turn - 1);
                Write(move.Black, Plague.Black, 0, true);
                lastTurn[move.Actor] = move.PreviousTurn;
                pendingSkip[move.Actor] = move.Kind == Action.Skip;
            } while (move.Kind == Action.Skip);
            if (plague != null) unspent += move.Original.Cells.Length;
            if (move.Squares != null) Write(move.Squares, move.Actor, 0, true);
            if (move.Kind == Action.Fortify) shields.Remove(move.Id);
            if (move.Kind == Action.Siege)
            {
                if (move.Owner >= 0) lastHit[move.Owner] = move.PreviousHit;
                if (move.Absorbed) shields.Add(move.Id);
                else Write(move.Victim, move.Owner, move.Id);
            }
            trays[move.Actor].Insert(move.Index, move.Original);
            Refresh();
            Select(move.Index);
            Hand = move.Oriented;
            rewound = true;
            return true;
        }
    }
}
