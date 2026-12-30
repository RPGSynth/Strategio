using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using Strategio;

static partial class Tests
{
    static int checks;
    const long Unit = Territory.Unit;
    static void Check(bool success, string what)
    {
        if (!success) throw new Exception(what);
        checks++;
    }

    static void Score()
    {
        int[,] board = new int[7, 5];
        for (int x = 0; x < 7; x++)
            for (int y = 0; y < 5; y++) board[x, y] = -1;
        Check(new Territory(board, 2).Scores.Sum() == 0, "Empty board");
        foreach (var off in Cell.Sides) board[4 + off.x, 2 + off.y] = 0;
        var ring = new Territory(board, 2);
        Check(ring.Scores[0] == 5 * Unit && ring.Owner[4, 2] == 0 && ring.Enclosed[4, 2], "Enclosed empty cell");
        board[4, 2] = 1;
        ring = new Territory(board, 2);
        Check(ring.Scores.SequenceEqual(new[] { 4 * Unit, 0L }) && ring.Owner[4, 2] == -1, "Enclosed rival");
        board[4, 2] = 0;
        Check(new Territory(board, 2).Scores[0] == 5 * Unit, "Protected tile");
        board[3, 2] = board[5, 2] = 1;
        ring = new Territory(board, 2);
        Check(ring.Scores.SequenceEqual(new[] { 3 * Unit, 2 * Unit }) && ring.Owner[4, 2] == 0, "Tied leader keeps own tile");
        board[4, 2] = -1;
        ring = new Territory(board, 2);
        Check(ring.Scores.All(n => n == 5 * Unit / 2) && ring.SharedBy[4, 2] == 3 && ring.Points(0) == "2.5", "Tied leaders split an empty square");
        board[3, 2] = -1;
        Check(!new Territory(board, 2).Enclosed[4, 2], "Opened wall");
        for (int x = 0; x < 7; x++)
            for (int y = 0; y < 5; y++) board[x, y] = 0;
        Check(new Territory(board, 1).Scores[0] == 35 * Unit, "Full rectangle");
        // Six distinct boundary tiles around a two-cell pocket, two per player.
        var pocket = new int[4, 3];
        for (int x = 0; x < 4; x++) for (int y = 0; y < 3; y++) pocket[x, y] = -1;
        pocket[0, 1] = pocket[1, 0] = 0;
        pocket[1, 2] = pocket[2, 0] = 1;
        pocket[2, 2] = pocket[3, 1] = 2;
        var three = new Territory(pocket, 3);
        Check(three.Scores.All(n => n == 8 * Unit / 3) && three.SharedBy[1, 1] == 7, "Three-way split is exact");
    }

    static void Pick(Match m, int size)
    {
        m.Select(Enumerable.Range(0, m.Bag.Count).First(i => m.Bag[i].Cells.Length == size));
        Check(m.Hand.Cells.Length == size, "Selected the right cost");
    }

    static void Combat()
    {
        var a = new Cell(7, 7);
        var b = new Cell(7, 8);
        var c = new Cell(8, 7);
        Match Fresh(int n = 2) => new Match(new Rules { Width = 25, Height = 25, Players = n, Rounds = 25 }, 13);
        var m = Fresh();
        Pick(m, 1);
        Check(m.Place(a), "Place single tile");
        Check(!m.Siege(a) && !m.Fortify(a) && m.Turn == 1, "Cannot attack without a foothold or shield a rival");
        Pick(m, 1);
        Check(m.Place(new Cell(8, 8)) && !m.Siege(a), "Diagonal is not adjacent");
        Check(m.Undo(m.Approver) && !m.Undo(m.Approver), "Only one approved undo");
        Pick(m, 1);
        Check(m.Place(b) && m.Seat == 1, "Starter rotates");
        Check(!m.Siege(b) && m.Siege(a) && m.Filled == 1 && m.SiegeLeft(1) == 2, "Only enemy pieces can be besieged");
        Check(!m.Undo() && !m.Undo(m.Seat) && m.Undo(m.Approver), "Another seat must approve");
        Check(m.Filled == 2 && !m.Protected(0) && m.SiegeLeft(1) == 3 && m.TileCount(0) == 1, "Restore all siege state");
        for (int i = 1; i <= 3; i++)
        {
            Check(m.Seat == 1 && m.Siege(a) && m.SiegeLeft(1) == 3 - i, "Siege budget decremented");
            if (m.Seat == 1) Check(m.Pass(), "Leave back-to-back turn");
            Pick(m, 1);
            Check(m.Place(a), "Rebuild the broken piece");
            if (m.Seat == 0) Check(m.Pass(), "Give opponent a turn");
        }
        Check(!m.Siege(a) && m.SiegeLeft(1) == 0, "Fourth siege rejected");

        m = Fresh();
        Pick(m, 5);
        var end = m.Hand.Cells.OrderByDescending(p => p.x).First() + a;
        Check(m.Place(a), "Place a five-tile target");
        Pick(m, 1);
        Check(m.Place(end + new Cell(1, 0)), "Place adjacent to one end");
        Pick(m, 1);
        Check(!m.Siege(end) && m.Turn == 2 && m.SiegeLeft(1) == 3, "One tile cannot buy a five-tile siege");
        Pick(m, 5);
        Check(m.Siege(end) && m.Filled == 1 && m.Map.Scores[0] == 0, "Remove the whole shape at equal cost");

        // This seed draws A, B, C as openers in each of the first two
        // cycles, so the protected player acts on both sides of a boundary.
        m = new Match(new Rules { Width = 25, Height = 25, Players = 3, Rounds = 25 }, 1);
        foreach (var pos in new[] { a, b, c }) { Pick(m, 1); Check(m.Place(pos), "Three seats build"); }
        Check(m.Pass() && m.Pass() && m.Fortify(a) && m.Fortified(1), "Fortify A");
        Check(m.Undo(m.Approver) && !m.Fortified(1) && m.Fortify(a), "Undo and rebuild a shield");
        Check(m.Seat == 2 && m.Siege(a) && m.Filled == 3 && !m.Fortified(1), "Shield absorbs siege");
        Check(m.Undo(m.Approver) && m.Fortified(1) && m.SiegeLeft(2) == 3 && !m.Protected(0), "Undo shield break");
        Check(m.Siege(a) && m.Pass() && !m.Siege(a), "No second hit in a round after a response");
        Check(m.Pass() && m.Fortify(a) && m.Pass() && m.Siege(a), "Shield ready next round");
        Check(m.Seat == 1 && !m.Siege(a) && m.Protected(0), "New round cannot bypass response protection");
        Check(m.Pass() && m.Pass() && m.Fortify(a), "Spend another turn defending");
        Check(m.Pass() && !m.Fortify(a), "No shield stacking");

        m = Fresh();
        Check(!m.Reveal && m.Scout() && m.Reveal && m.Turn == 1 && m.Tray(0).Count == 24, "Scout costs a shape");
        Check(!m.Place(a) && !m.Pass() && !m.Undo() && !m.Scout(), "Cannot spend twice during reveal");
        m.EndScout();
        Check(!m.Reveal && !m.CanUndo && m.Seat == 1, "No free intelligence via undo");
        m = new Match(new Rules { Players = 2, Rounds = 2, PlagueEnabled = false }, 9);
        Pick(m, 1); Check(m.Place(a), "Build first wall");
        Pick(m, 1); Check(m.Place(b), "Opponent shares an edge");
        Check(m.FinalRound && !m.Siege(a) && !m.Fortify(b) && !m.Scout() && !m.Pass(), "Last round construction only");
        Check(m.Place(new Cell(0, 0)) && m.Place(new Cell(11, 11)) && m.Finished && m.Reveal, "Match reaches showdown");
        Check(!m.CanUndo && !m.Undo(m.Approver), "No post-game rewinds");
    }

    static bool Build(Match m, int start = 0)
    {
        for (int i = 0; i < m.Board.Length; i++)
        {
            int pos = (start + i) % m.Board.Length;
            if (m.Place(new Cell(pos % m.Setup.Width, pos / m.Setup.Width))) return true;
        }
        return false;
    }

    static void Exploits()
    {
        foreach (int width in new[] { 4, 16, 25, 64 })
            for (int seed = 1; seed <= 10; seed++)
            {
                var m = new Match(new Rules { Width = width, Height = width, Players = 2, PlagueEnabled = false }, seed);
                // Repeat the original policy. Seat 2 only attacks or passes,
                // unless a last-round placement is compulsory.
                while (!m.Finished)
                {
                    if (m.Seat == 0 || m.FinalRound) Check(Build(m), "Legal construction");
                    else
                    {
                        var target = Enumerable.Range(0, m.Board.Length)
                            .Select(i => new Cell(i % width, i / width)).First(p => m.Board[p.x, p.y] == 0);
                        Check(!m.Siege(target) && m.Pass(), "Cannot erase every placement");
                    }
                }
                Check(m.Filled > 0 && m.Map.Scores.Sum() > 0 && m.SiegeLeft(1) == 3, "Forced scoreless draw defeated");
            }
        var small = new Match(new Rules { Width = 4, Height = 4, PlagueEnabled = false, Players = 16 }, 225);
        for (int i = 0; i < 16; i++)
            Check(small.Seat == i && small.Hand.Cells.Length == 1 && Build(small), "Crowded board guarantees every seat a placement");
        Check(small.Finished && small.Filled == 16, "Sixteen players finish seed 225");
        // Forced fragmentation: a small number of unconnected gaps can remain
        // after bigger plays. Only a genuinely blocked tray can use the fallback.
        int fallbacks = 0;
        for (int seed = 0; seed < 100; seed++)
        {
            var m = new Match(new Rules { Width = 4, Height = 4, PlagueEnabled = false, Players = 4, Rounds = 2 }, seed);
            var rng = new Random(seed);
            while (!m.Finished)
            {
                if (m.SingleFallback)
                {
                    Check(m.Footprint.Cells.Length == 1 && m.Hand.Cells.Length > 1, "One tile rescue");
                    fallbacks++;
                }
                Check(Build(m, rng.Next(16)), "Crowded board always playable");
            }
        }
        Check(fallbacks > 0, "Exercised no-fit rescue");
        Console.WriteLine("Replayed 40 draw attempts and 101 crowded matches. Single-square rescues: " + fallbacks);
    }

    static void Rounds()
    {
        var original = new Rules { Width = 25, Height = 25, Players = 5 };
        var classic = new Match(original, 0);
        Check(classic.Remaining == 75 && classic.Bag.Count == 15, "Original deal, private trays");
        var extremes = new Rules { Width = -9, Height = 900, Players = 200, Rounds = 5000 }.Validated();
        Check(extremes.Width == 8 && extremes.Height == 64 && extremes.Players == 16 && extremes.Deal == 5, "Bounds");
        foreach (bool enabled in new[] { false, true })
            foreach (int count in Enumerable.Range(2, 15))
                foreach (var size in new[] { (4, 4), (4, 64), (64, 4), (8, 17), (25, 25), (64, 64) })
                {
                    var m = new Match(new Rules { Width = size.Item1, Height = size.Item2, Players = count, PlagueEnabled = enabled }, count);
                    var originalBag = m.Bag.ToArray();
                    Check(originalBag.Sum(p => p.Cells.Length) * count <= m.Board.Length, "Total material fits");
                    var starters = new HashSet<int>();
                    for (int r = 0; r < m.Setup.Deal; r++)
                    {
                        if (r % count == 0) starters.Clear();
                        int start = m.SeatAt(r * count);
                        Check(starters.Add(start), "No repeated opener in a cycle");
                        if (count > 1 && r > 0) Check(start != m.SeatAt((r - 1) * count), "No consecutive repeat across cycles");
                    }
                    var moves = new int[count];
                    var rng = new Random(count);
                    for (int seat = 0; seat < count; seat++) Check(m.Tray(seat).SequenceEqual(originalBag), "Fair trays");
                    while (!m.Finished)
                    {
                        int turn = m.Turn, actor = m.Seat;
                        Check(moves[actor] == turn / count, "Rotating starter");
                        Check(m.Bag.Count == m.Setup.Deal - moves[actor] && m.Filled < m.Board.Length, "Nobody skipped");
                        Check(!m.Place(new Cell(-1, 0)) && !m.Siege(new Cell(-1, 0)), "Out of bounds");
                        int empty = m.Filled;
                        var shape = m.Footprint;
                        Check(shape.Cells.Length >= 1 && shape.Cells.Length <= 5, "Piece size");
                        var connected = new HashSet<Cell> { shape.Cells[0] };
                        for (int i = 0; i < 5; i++)
                            foreach (var p in shape.Cells)
                                if (Cell.Sides.Any(d => connected.Contains(p + d))) connected.Add(p);
                        Check(connected.Count == shape.Cells.Length, "Four-connected polyomino");
                        Check(shape.Cells.SequenceEqual(shape.Rotate(true).Rotate(true).Rotate(true).Rotate(true).Cells)
                            && shape.Cells.SequenceEqual(shape.Flip().Flip().Cells), "Shape transformations");
                        if (!m.FinalRound && turn % 7 == 4) Check(m.Pass(), "Pass");
                        else
                        {
                            Check(Build(m, rng.Next(m.Board.Length)), "Auto-selected legal shape");
                            Check(m.Filled == empty + shape.Cells.Length, "Place count");
                            if (!m.Finished)
                            {
                                var p = Enumerable.Range(0, m.Board.Length).Select(i => new Cell(i % m.Setup.Width, i / m.Setup.Width))
                                    .First(q => m.Board[q.x, q.y] >= 0);
                                var off = m.Footprint.Cells[0];
                                Check(!m.Place(new Cell(p.x - off.x, p.y - off.y)), "Overlap rejected");
                            }
                        }
                        moves[actor]++;
                        Check(m.Turn == turn + 1 && m.Tray(actor).Count == m.Setup.Deal - moves[actor], "One action per turn");
                        Check(m.Map.Combined + m.Map.Plagued * Unit <= m.Board.Length * Unit, "Score cap");
                        Check(m.Map.Plagued == m.Board.Cast<int>().Count(x => x == Plague.Black), "Black count matches board");
                        Check(enabled == (m.LastGrowth != Plague.Growth.None), "Plague follows match setting");
                        int assigned = m.Map.Owner.Cast<int>().Count(x => x >= 0) + m.Map.SharedBy.Cast<int>().Count(mask => mask != 0);
                        Check(m.Map.Scores.Sum() == assigned * Unit, "Map matches exact scores");
                    }
                    Check(m.Remaining == 0 && moves.All(k => k == m.Setup.Deal), "Everyone got all their turns");
                    Check(!m.Place(new Cell(0, 0)) && !m.Siege(new Cell(0, 0)), "Final board locked");
                    Check(!m.CanUndo, "Final turn locked");
                }
    }

    static void UI()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Types");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var canvas = new Canvas(bytes.ToArray());
        var app = new Table(canvas) { Seed = 312 };
        void Frame(string key = "", int x = 0, int y = 0, bool click = false, string text = "", float scroll = 0, bool remove = false)
        {
            app.Frame(1600, 900, 2, new InputFrame { X = x, Y = y, Key = key, Click = click, Text = text, Wheel = scroll, RightClick = remove });
            Check(canvas.Count > 0 && canvas.Count % 6 == 0, "Valid mesh");
        }
        void Tap(int x, int y) => Frame("", x, y, true);
        Check(app.Options.PlagueEnabled, "Plague starts on");
        Tap(148, 567); Tap(148, 567); Tap(148, 567);
        Tap(340, 626);
        Check(app.Options.Players == 2 && app.Options.Width == 8 && app.Options.Height == 8, "Two-seat minimum via controls");
        Tap(288, 565);
        Check(app.Options.Players == 3 && app.Options.Width * app.Options.Height >= 96, "More players reserve more space");
        Tap(220, 420); Frame(text: "25"); Frame("Tab"); Frame(text: "25"); Frame("Tab"); Frame(text: "5"); Frame("Enter");
        Tap(450, 568); Tap(655, 325); Frame(text: "Alice"); Frame("Enter"); Frame("Escape");
        Check(app.Settings().Contains("Alice"), "Name editing");
        var cfg = app.Settings();
        app = new Table(canvas) { Seed = 312 };
        app.Restore(cfg);
        Check(app.Settings() == cfg, "Preference round trip");
        Tap(318, 673);
        var m = app.Game;
        Check(m != null && m.Remaining == 75, "Start using mouse");
        Tap(525, 36); Tap(788, 443);
        Check(m.Turn == 0 && m.Map.Plagued == 0, "Opening Plague help does not advance");
        Frame("Escape");
        Tap(1364, 62); Tap(788, 443); Check(m.Turn == 0, "Pause blocks clicks"); Frame("Escape");
        Tap(1526, 563); Tap(1265, 239); Check(m.Selected == 9, "Tray navigation");
        Frame("E"); Frame("F"); var hand = m.Hand;
        Tap(788, 443); Check(m.Turn == 1 && m.Filled == hand.Cells.Length, "Click to place");
        Frame("", 788, 443, remove: true); Check(m.Turn == 1 && m.Filled > 0, "Right-click cannot bypass siege limits");
        Frame("U"); Frame("U"); Check(m.Turn == 1, "Shortcut cannot self-approve");
        Tap(608, 567); Check(m.Turn == 1, "Decline undo");
        Frame("Undo"); Tap(901, 570);
        Check(m.Turn == 0 && m.Hand == hand && m.Selected == 9, "Approval restores orientation and selection");
        Frame("T"); Frame("Enter"); Tap(640, 350); Check(m.Turn == 1 && m.Scouting && m.Filled == 0, "Scout blocks clicks");
        Frame("T"); Frame("U"); Check(!m.Scouting && m.Turn == 1, "Scouting locked");
        Frame("P"); Frame("Enter"); Check(m.Turn == 2 && m.Filled == 0, "Confirm pass");
        for (int i = 0; i < 15; i++) Frame("", 788, 443, scroll: 1);
        Frame("Left"); Frame("Up"); Frame("R");
        Tap(1364, 62); Tap(745, 557); Tap(942, 541);
        Check(app.Game == null, "Return to setup");
        Tap(452, 271);
        Check(!app.Options.PlagueEnabled, "Switch off Plague");
        var classic = app.Settings();
        app = new Table(canvas) { Seed = 312 };
        app.Restore(classic);
        Check(!app.Options.PlagueEnabled, "Saved classic mode");
        var old = new Table(canvas);
        old.Restore("4|4|1|1|1|" + string.Join("|", Enumerable.Repeat("Player", 16)));
        Check(old.Options.Players == 2 && old.Options.Width == 8 && old.Options.Height == 8 &&
            old.Options.Deal == 4 && old.Options.PlagueEnabled, "Migrate solo settings");
        app.Options.Width = 4; app.Options.Height = 4; app.Options.Players = 16;
        Frame("Enter");
        int first = app.Game.OpeningSeat;
        Frame("P"); Frame("T"); Frame("X"); Frame("G");
        Check(app.Game.Turn == 0 && !app.Game.Reveal, "No non-build shortcuts in final round");
        for (int i = 0; i < 16; i++) Tap(516 + 181 * (i % 4), 171 + 181 * (i / 4));
        Check(app.Game.Finished && app.Game.PlayersWin && app.Game.Map.Plagued == 0, "UI fills crowded classic board");
        Tap(1020, 783);
        Check(app.Game.Turn == 0 && app.Game.OpeningSeat == (first + 1) % 16, "Rematch changes opener");
        app = new Table(canvas) { Seed = 312 };
        app.Options.Players = 2;
        app.Options.Rounds = 10;
        Frame("Enter");
        m = app.Game;
        Pick(m, 1); Tap(765, 420);
        Pick(m, 1); Tap(811, 420);
        Frame("G"); Tap(811, 420);
        Check(m.Fortified(2) && m.Turn == 3, "Fortify through the board");
        Frame("X"); Frame("1"); Tap(811, 420);
        Check(m.Turn == 4 && m.Filled == 2 && !m.Fortified(2) && m.SiegeLeft(m.OpeningSeat) == 2, "Aim, change shape, then break shield");
        app = new Table(canvas) { Seed = 312 };
        app.Options.Width = 64; app.Options.Height = 64; app.Options.Players = 16;
        Frame("Enter"); Frame();
        Check(canvas.Count > 64 * 64 * 6, "All grid cells rendered");
        foreach (var size in new[] { (1024, 768), (1280, 720), (3440, 1440), (1920, 1080) })
        {
            app.Frame(size.Item1, size.Item2, 1, new InputFrame());
            Check(canvas.Vertices.Take(canvas.Count).All(v => float.IsFinite(v.X) && float.IsFinite(v.Y)), "Responsive mesh");
        }
    }

    static void Main(string[] args)
    {
        if (args.Contains("--plague")) { PlagueSimulation.Run(args.Contains("--holdout"), args.Contains("--longest")); return; }
        if (args.Contains("--balance")) { Balance.Run(args.Contains("--compare"), args.Contains("--holdout")); return; }
        Score(); Combat(); Exploits(); Rounds(); Outbreaks(); Forks(); UI();
        Console.WriteLine($"{checks:N0} assertions passed, including 180 full matches, scoring fixtures and UI checks.");
    }
}
