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
        public const int SiegeLimit = 3;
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
        public bool PlagueWins => Finished && Setup.PlagueEnabled && Map.Plagued * Territory.Unit >= Map.Combined;
        public bool PlayersWin => Finished && !PlagueWins;
        public Plague.Growth LastGrowth => Turn == 0 ? Plague.Growth.None : history[Turn - 1].Growth;
        public IReadOnlyList<Cell> LastBlack => Turn == 0 ? Array.Empty<Cell>() : history[Turn - 1].Black;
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
        public bool CanUseTactics => CanAct && !FinalRound;
        public bool CanPass => CanAct && !FinalRound;
        public int Remaining => TotalTurns - Turn;
        public IReadOnlyList<Shape> Bag => trays[Seat];
        public IReadOnlyList<Shape> Tray(int seat) => trays[seat];
        public Shape Hand { get; private set; }
        public int Selected { get; private set; }
        public int LastPlaced => Turn > 0 && history[Turn - 1].Kind == Action.Place ? Turn : -1;
        public int LastActor => Turn > 0 ? history[Turn - 1].Actor : -1;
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
        public int SiegeLeft(int seat) => SiegeLimit - attacks[seat];
        public int TileCount(int seat) => tiles[seat];
        public bool Fortified(int id) => shields.Contains(id);
        public int SizeOf(int id) => history[id - 1].Squares.Length;
        public bool CanUndo => Turn > 0 && CanAct && !rewound && history[Turn - 1].Kind != Action.Scout;
        public int Approver => LastActor == Seat ? (Seat + 1) % Setup.Players : LastActor;

        enum Action { Place, Siege, Fortify, Scout, Pass }
        sealed class Move
        {
            public Action Kind;
            public int Index, Actor, Owner, Id, PreviousHit, PreviousTurn;
            public bool Absorbed;
            public bool ClearedGroup => Kind == Action.Siege && !Absorbed && Squares.Length >= 2;
            public Shape Original, Oriented;
            public Cell[] Squares;
            public Cell[] Black = Array.Empty<Cell>();
            public Plague.Growth Growth;
        }

        static readonly Shape single = new Shape(new[] { new Cell(0, 0) });
        readonly List<Move> history;
        readonly List<Shape>[] trays;
        readonly HashSet<int> shields;
        readonly int[] attacks, lastHit, lastTurn, tiles;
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
            lastHit = new int[n]; lastTurn = new int[n]; attacks = new int[n]; tiles = new int[n];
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
            attacks = (int[])source.attacks.Clone();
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
            int delta = erase ? -squares.Length : squares.Length;
            Filled += delta;
            tiles[owner] += delta;
        }
        void Spend(Move move)
        {
            int seat = Seat;
            move.Actor = seat;
            move.Index = Selected;
            move.Original = Bag[Selected];
            move.Oriented = Hand;
            move.PreviousTurn = lastTurn[seat];
            lastTurn[seat] = Turn + 1;
            trays[seat].RemoveAt(Selected);
            history.Add(move);
            if (plague != null)
            {
                // Reserve every unplayed human tile and at least one black
                // square per remaining action, even at the custom round limit.
                unspent -= move.Original.Cells.Length;
                int capacity = Board.Length - Filled - Map.Plagued - unspent - Remaining;
                bool afterSiege = move.ClearedGroup || (Turn >= 2 && history[Turn - 2].ClearedGroup);
                move.Black = plague.Draw(Board, Turn, Map.Plagued, capacity, out move.Growth, afterSiege);
                foreach (var p in move.Black) Board[p.x, p.y] = Plague.Black;
            }
            rewound = false;
            Refresh();
        }

        public bool Place(Cell anchor)
        {
            if (!CanPlace(anchor)) return false;
            var cells = Footprint.Cells.Select(c => c + anchor).ToArray();
            Write(cells, Seat, Turn + 1);
            Spend(new Move { Squares = cells, Kind = Action.Place });
            return true;
        }

        public bool Protected(int owner)
        {
            int hit = lastHit[owner];
            return hit > 0 && ((hit - 1) / Setup.Players == Turn / Setup.Players || hit > lastTurn[owner]);
        }

        // All target checks are shared between the previews, buttons and
        // right-click shortcuts. Adjacency is tested against the whole piece.
        public string TargetError(Cell target, bool fortify)
        {
            if (!CanUseTactics) return FinalRound ? "Final round. Place a shape." : "Tactics unavailable.";
            if (!fortify && SiegeLeft(Seat) == 0) return "No sieges left.";
            if (InBounds(target) && Board[target.x, target.y] == Plague.Black) return "The Plague is permanent.";
            if (!InBounds(target) || PieceId[target.x, target.y] == 0) return "Choose a piece on the board.";
            int id = PieceId[target.x, target.y], owner = Board[target.x, target.y];
            if (fortify)
            {
                if (owner != Seat) return "Fortify one of your own pieces.";
                return Fortified(id) ? "This piece already has a shield." : null;
            }
            if (owner == Seat) return "Choose a rival piece.";
            if (Protected(owner)) return "That player is protected after a siege.";
            if (Hand.Cells.Length < SizeOf(id)) return "Choose a shape with at least " + SizeOf(id) + " tiles.";
            foreach (var p in history[id - 1].Squares)
                foreach (var side in Cell.Sides)
                {
                    var q = p + side;
                    if (InBounds(q) && Board[q.x, q.y] == Seat) return null;
                }
            return "Your tiles must share an edge with that piece.";
        }

        public bool Siege(Cell target)
        {
            if (TargetError(target, false) != null) return false;
            int id = PieceId[target.x, target.y], owner = Board[target.x, target.y];
            var move = new Move
            {
                Kind = Action.Siege,
                Owner = owner,
                Id = id,
                PreviousHit = lastHit[owner],
                Squares = history[id - 1].Squares,
                Absorbed = shields.Remove(id)
            };
            if (!move.Absorbed) Write(move.Squares, owner, id, true);
            lastHit[owner] = Turn + 1;
            attacks[Seat]++;
            Spend(move);
            return true;
        }

        public bool Fortify(Cell target)
        {
            if (TargetError(target, true) != null) return false;
            int id = PieceId[target.x, target.y];
            shields.Add(id);
            Spend(new Move { Kind = Action.Fortify, Id = id });
            return true;
        }
        public bool Scout()
        {
            if (!CanUseTactics) return false;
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
            var move = history[Turn - 1];
            history.RemoveAt(Turn - 1);
            if (plague != null) unspent += move.Original.Cells.Length;
            foreach (var p in move.Black) Board[p.x, p.y] = -1;
            lastTurn[move.Actor] = move.PreviousTurn;
            switch (move.Kind)
            {
                case Action.Place: Write(move.Squares, move.Actor, 0, true); break;
                case Action.Fortify: shields.Remove(move.Id); break;
                case Action.Siege:
                    attacks[move.Actor]--;
                    lastHit[move.Owner] = move.PreviousHit;
                    if (move.Absorbed) shields.Add(move.Id);
                    else Write(move.Squares, move.Owner, move.Id);
                    break;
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
