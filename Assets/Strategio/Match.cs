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
        // Each turn budgets one three-tile shape and, when enabled, one
        // Plague tile. Deal only complete rounds with identical trays.
        public int AutomaticRounds => Math.Max(MinDeal, Width * Height / Players / (PlagueEnabled ? 4 : 3));
        public int MaxRounds => PlagueEnabled ? AutomaticRounds : Math.Min(999, Width * Height / Players);
        public int Deal => Rounds > 0 ? Rounds : AutomaticRounds;
        public int TilesPerPlayer
        {
            get
            {
                int capacity = Width * Height / Players - (PlagueEnabled ? Deal : 0);
                // Spend the evenly divisible remainder on the full-length
                // deal. Shorter custom deals keep the regular mix of sizes.
                return Deal == AutomaticRounds ? capacity : Math.Min(3 * Deal, capacity);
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
            Cells = cells.ToArray();
            if (Cells.Length == 0) throw new InvalidOperationException("A shape needs at least one tile.");
            int x = Cells[0].x, y = Cells[0].y, right = x, bottom = y;
            foreach (var p in Cells)
            {
                x = Math.Min(x, p.x); y = Math.Min(y, p.y);
                right = Math.Max(right, p.x); bottom = Math.Max(bottom, p.y);
            }
            if (x != 0 || y != 0)
                for (int i = 0; i < Cells.Length; i++)
                    Cells[i] = new Cell(Cells[i].x - x, Cells[i].y - y);
            Width = right - x + 1;
            Height = bottom - y + 1;
        }

        // Transformed coordinates already start at zero. Preserve cell order
        // because the first equally central tile wins the pivot tie.
        Shape(int count, int width, int height)
        {
            Cells = new Cell[count];
            Width = width;
            Height = height;
        }
        public Shape Rotate(bool right)
        {
            var result = new Shape(Cells.Length, Height, Width);
            for (int i = 0; i < Cells.Length; i++)
            {
                var p = Cells[i];
                result.Cells[i] = right ? new Cell(Height - 1 - p.y, p.x) : new Cell(p.y, Width - 1 - p.x);
            }
            return result;
        }
        public Shape Flip()
        {
            var result = new Shape(Cells.Length, Width, Height);
            for (int i = 0; i < Cells.Length; i++)
                result.Cells[i] = new Cell(Width - 1 - Cells[i].x, Cells[i].y);
            return result;
        }
        public Cell Pivot
        {
            get
            {
                int best = int.MaxValue;
                var pivot = Cells[0];
                foreach (var p in Cells)
                {
                    int distance = Math.Abs(2 * p.x - Width + 1) + Math.Abs(2 * p.y - Height + 1);
                    if (distance < best) { best = distance; pivot = p; }
                }
                return pivot;
            }
        }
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
        // clockwise from the drawn opener.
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
        public bool PlagueWins => Finished && Setup.PlagueEnabled && Map.PlagueScore >= Map.TopScore;
        public bool PlayersWin => Finished && !PlagueWins;
        public Plague.Growth LastGrowth => Turn == 0 ? opening.Growth : history[Turn - 1].Growth;
        // A tactic can advance over one or several skipped seats, even across a
        // change of opener. Keep one history entry per scheduled turn so IDs,
        // round numbers and outbreak seeds all use the same timeline.
        public int LastActionTurn
        {
            get
            {
                int t = Turn;
                while (t > 0 && history[t - 1].Skipped) t--;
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
        public IReadOnlyList<Cell> LastBlack => RecentBlack(false);
        public IReadOnlyList<Cell> LastConversions => RecentBlack(true);
        internal Cell? PendingBreach => plague?.PendingBreach;
        public IReadOnlyList<Cell> LastShieldBreaks
        {
            get
            {
                if (Turn == 0) return Array.Empty<Cell>();
                int start = LastActionTurn - 1;
                if (start == Turn - 1) return history[start].ShieldBreak;
                var hits = new List<Cell>();
                for (int i = start; i < Turn; i++) hits.AddRange(history[i].ShieldBreak);
                return hits;
            }
        }
        IReadOnlyList<Cell> RecentBlack(bool convertedOnly)
        {
            Cell[] Cells(Move m) => !convertedOnly || m.Growth == Plague.Growth.Convert ? m.Black : Array.Empty<Cell>();
            if (Turn == 0) return Cells(opening);
            int t = LastActionTurn;
            if (t == Turn) return Cells(history[t - 1]);
            var cells = new List<Cell>();
            for (int i = t - 1; i < Turn; i++) cells.AddRange(Cells(history[i]));
            return cells;
        }
        internal int ProjectedGrowth => plague == null || Finished ? 0 : Remaining - 1;
        public bool Finished => Turn >= TotalTurns;
        public int Filled { get; private set; }
        public bool Scouting { get; private set; }
        public bool Reveal => Finished || Scouting;
        public bool CanAct => !Finished && !Scouting;
        // The last round is build-only, including against black pieces.
        public bool CanUseTactics => CanAct && !FinalRound;
        // Everyone gets an opening turn before attacks on other players begin.
        public bool CanAttackPlayers => CanUseTactics && Round > 1;
        // A rival's shield needs two later turns. Black targets never cost a skip.
        public bool CanPierce => CanAttackPlayers && Setup.Deal - Round >= 2;
        public bool CanPierceTarget(Cell target) => CanUseTactics && InBounds(target) &&
            (Board[target.x, target.y] == Plague.Black ||
             (CanPierce && Board[target.x, target.y] >= 0 && Board[target.x, target.y] != Seat));
        // Only attacks against another player cost future turns.
        public int TacticSkipCost(Cell target, bool pierce = false) =>
            Board[target.x, target.y] >= 0 && Board[target.x, target.y] != Seat ? (pierce ? 2 : 1) : 0;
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
                return Enumerable.Range(0, Setup.Players).Where(i => Map.Scores[i] == Map.TopScore).ToArray();
            }
        }
        public bool SingleFallback { get; private set; }
        public Shape Footprint => SingleFallback ? single : Hand;
        public int SkipCount(int seat) => pendingSkip[seat];
        public bool SkipsNext(int seat) => SkipCount(seat) > 0;
        // A skip consumes time, not another shape. At most the largest N
        // remaining pieces can be played in N available slots.
        internal int PlayableTiles(int seat)
        {
            if (Finished) return 0;
            int slots = Setup.Deal - Turn / Setup.Players - pendingSkip[seat];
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
        // Positive IDs are builds. Negative IDs are the black pieces that
        // arrived BEFORE the matching slot. The opener precedes all history.
        Cell[] SquaresOf(int id) => id == -1 ? opening.Black :
            id < 0 ? history[-id - 2].Black :
            fragments != null && fragments.TryGetValue(id, out var cells) ? cells : history[id - 1].Squares;
        public IReadOnlyList<Cell> PieceCells(int id) => SquaresOf(id);
        public int SizeOf(int id) => SquaresOf(id).Length;

        sealed class Move
        {
            public int Actor;
            public bool Skipped;
            public Cell[] Squares;
            public Cell[] Black = Array.Empty<Cell>();
            public Cell[] ShieldBreak = Array.Empty<Cell>();
            public Plague.Growth Growth;
        }

        static readonly Shape single = new Shape(new[] { new Cell(0, 0) });
        readonly List<Move> history;
        readonly List<Shape>[] trays;
        readonly Move opening;
        readonly int[] tiles, pendingSkip;
        readonly HashSet<int> shields;
        readonly Plague plague;
        // Only pieces fractured by a conversion need to override their
        // original move. Fragment arrays, like move history, are immutable.
        Dictionary<int, Cell[]> fragments;
        int extraIds;

        public Match(Rules rules, int seed, int openingSeat = 0)
        {
            Setup = rules.Validated();
            history = new List<Move>();
            shields = new HashSet<int>();
            opening = new Move();
            OpeningSeat = Math.Clamp(openingSeat, 0, Setup.Players - 1);
            openers = DrawOrder(Setup, seed, OpeningSeat);
            Board = new int[Setup.Width, Setup.Height];
            PieceId = new int[Setup.Width, Setup.Height];
            for (int x = 0; x < Setup.Width; x++)
                for (int y = 0; y < Setup.Height; y++) Board[x, y] = -1;
            int n = Setup.Players;
            pendingSkip = new int[n]; tiles = new int[n];
            trays = new List<Shape>[n];
            var deal = DealShapes(new Random(seed));
            for (int i = 0; i < n; i++) trays[i] = new List<Shape>(deal);
            if (Setup.PlagueEnabled)
            {
                plague = new Plague(seed);
                int black = 0;
                BeginTurn(opening, ref black);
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
            pendingSkip = (int[])source.pendingSkip.Clone();
            tiles = (int[])source.tiles.Clone();
            shields = new HashSet<int>(source.shields);
            opening = source.opening;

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
            if (source.fragments != null) fragments = new Dictionary<int, Cell[]>(source.fragments);
            extraIds = source.extraIds;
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
                    // Keep the four-round Plague deal at 1/3/3/5.
                    if (Setup.PlagueEnabled && rounds == 4 && (j == 1 || j == 2)) sizes[k] = 3;
                }
            }
            // Fold up to three spare squares per seat into the already
            // shuffled deal. Keep the 1- and 5-tile options when possible.
            int excess = sizes.Sum() - Setup.TilesPerPlayer;
            while (excess < 0)
                foreach (int size in new[] { 3, 2, 1, 4 })
                    for (int i = 0; i < rounds && excess < 0; i++)
                        if (sizes[i] == size) { sizes[i]++; excess++; }
            // Crowded classic games can use smaller boards and longer deals.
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

        bool FitsAnywhere(Shape shape)
        {
            int lastX = Setup.Width - shape.Width, lastY = Setup.Height - shape.Height;
            for (int y = 0; y <= lastY; y++)
                for (int x = 0; x <= lastX; x++)
                    if (Fits(shape, new Cell(x, y))) return true;
            return false;
        }

        void Refresh()
        {
            Map = new Territory(Board, Setup.Players, pieceIds: PieceId);
            Hand = null;
            Selected = -1;
            SingleFallback = false;
            if (!CanAct) return;
            Select(0);
            // Most turns end the search here. Only track duplicate orientations
            // on crowded boards where the tray's first shape fails to fit.
            if (FitsAnywhere(Hand)) return;
            var tried = new HashSet<int>();
            var bag = Bag;
            for (int i = 0; i < bag.Count; i++)
            {
                var shape = bag[i];
                for (int r = 0; r < 8; r++)
                {
                    if (r == 4) shape = bag[i].Flip();
                    else if (r != 0) shape = shape.Rotate(true);
                    int key = 0;
                    foreach (var p in shape.Cells) key |= 1 << (p.x + 5 * p.y);
                    if (!tried.Add(key))
                    {
                        if (r == 0) break; // an earlier shape covered this whole family
                        continue;
                    }
                    if ((i != 0 || r != 0) && FitsAnywhere(shape))
                    {
                        Selected = i;
                        Hand = shape;
                        return;
                    }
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
        // Converting an interior tile can cut a shape into several pieces.
        // Give each remaining edge-connected component its own target ID.
        void ConvertWall(Cell wall)
        {
            int id = PieceId[wall.x, wall.y];
            var left = new List<Cell>(SquaresOf(id));
            left.Remove(wall);
            shields.Remove(id);
            tiles[Board[wall.x, wall.y]]--;
            Filled--;
            fragments ??= new Dictionary<int, Cell[]>();
            fragments[id] = Array.Empty<Cell>();
            bool first = true;
            while (left.Count > 0)
            {
                var part = new List<Cell> { left[0] };
                left.RemoveAt(0);
                for (int i = 0; i < part.Count; i++)
                    foreach (var side in Cell.Sides)
                    {
                        var neighbor = part[i] + side;
                        if (left.Remove(neighbor)) part.Add(neighbor);
                    }
                int key = first ? id : TotalTurns + ++extraIds;
                first = false;
                fragments[key] = part.ToArray();
                foreach (var p in part) PieceId[p.x, p.y] = key;
            }
        }

        void Advance(Move move, ref int black)
        {
            move.Actor = Seat;
            if (move.Skipped) pendingSkip[move.Actor]--;
            history.Add(move);
            BeginTurn(move, ref black);
        }

        // Attach each start-of-turn draw to the event that caused it so the
        // black piece ID stays tied to its slot, including skipped turns.
        void BeginTurn(Move move, ref int black)
        {
            if (plague == null || Finished) return;
            var change = plague.Draw(Board, PieceId, shields, Turn + 1, black, out move.Growth);
            if (move.Growth == Plague.Growth.BreakShield)
            {
                var wall = change[0];
                shields.Remove(PieceId[wall.x, wall.y]);
                move.ShieldBreak = change;
                return;
            }
            move.Black = change;
            if (move.Growth == Plague.Growth.Convert) ConvertWall(move.Black[0]);
            Write(move.Black, Plague.Black, -(Turn + 1));
            black += move.Black.Length;
        }

        // Called only after validation. A missing anchor spends the selected
        // shape without placing it, as in fortification, scouting or passing.
        bool Commit(Cell? anchor = null, int skipCost = 0, int removedBlack = 0)
        {
            int actor = Seat;
            var move = new Move();
            if (anchor.HasValue)
            {
                var origin = anchor.Value;
                var offsets = Footprint.Cells;
                move.Squares = new Cell[offsets.Length];
                for (int i = 0; i < offsets.Length; i++) move.Squares[i] = offsets[i] + origin;
                Write(move.Squares, actor, Turn + 1);
            }
            trays[actor].RemoveAt(Selected);
            pendingSkip[actor] = skipCost;
            int black = Map.Plagued - removedBlack;
            Advance(move, ref black);
            while (!Finished && SkipsNext(Seat))
                Advance(new Move { Skipped = true }, ref black);
            Refresh();
            return true;
        }

        public bool Place(Cell anchor) => CanPlace(anchor) && Commit(anchor);

        public string TargetError(Cell target, bool fortify, bool pierce = false)
        {
            if (!CanUseTactics) return CanAct ? "Final round. Place a shape to finish your turn." : "Tactics unavailable.";
            if (!InBounds(target) || PieceId[target.x, target.y] == 0) return "Choose a piece on the board.";
            int id = PieceId[target.x, target.y], owner = Board[target.x, target.y];
            if (fortify)
            {
                if (pierce) return "Choose either a shield or an attack.";
                if (owner != Seat && owner != Plague.Black) return "Shield your own piece or the Plague.";
                return Fortified(id) ? "This piece already has a shield." : null;
            }
            if (owner == Seat) return "Attack a rival or the Plague.";
            if (owner != Plague.Black && !CanAttackPlayers) return "Attacks on rivals begin in round 2.";
            if (pierce && !Fortified(id)) return "Choose a shielded piece to pierce.";
            if (pierce && !CanPierceTarget(target)) return "Piercing a rival's shield requires two future turns to skip.";
            if (Footprint.Cells.Length < SizeOf(id)) return "Place at least " + SizeOf(id) + " tiles to attack.";
            return null;
        }

        public string TacticError(Cell anchor, Cell target, bool fortify, bool pierce = false)
        {
            string reason = TargetError(target, fortify, pierce);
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

        public bool Siege(Cell target, Cell anchor, bool pierce = false)
        {
            if (TacticError(anchor, target, false, pierce) != null) return false;
            int id = PieceId[target.x, target.y], owner = Board[target.x, target.y];
            int cost = TacticSkipCost(target, pierce);
            // Stripping a shield never counts as a player losing a piece.
            if (shields.Remove(id) && !pierce) return Commit(anchor, skipCost: cost);
            var victim = SquaresOf(id);
            Write(victim, owner, id, erase: true);
            return Commit(anchor, skipCost: cost, removedBlack: owner == Plague.Black ? victim.Length : 0);
        }

        public bool Fortify(Cell target, Cell anchor)
        {
            if (TacticError(anchor, target, true) != null) return false;
            int id = PieceId[target.x, target.y];
            // Placement establishes contact. The paid shape leaves the tray
            // without becoming a wall or adding territory.
            shields.Add(id);
            return Commit();
        }

        public bool Scout()
        {
            if (!CanScout) return false;
            Scouting = true;
            return Commit();
        }
        public void EndScout()
        {
            if (!Scouting) return;
            Scouting = false;
            Refresh();
        }
        public bool Pass() => CanPass && Commit();
    }
}
