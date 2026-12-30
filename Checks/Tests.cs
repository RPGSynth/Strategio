using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using Strategio;

static class Tests
{
    static int checks;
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
        Check(ring.Scores[0] == 5 && ring.Owner[4, 2] == 0 && ring.Enclosed[4, 2], "Enclosed empty cell");
        board[4, 2] = 1;
        ring = new Territory(board, 2);
        Check(ring.Scores.SequenceEqual(new[] { 4, 0 }) && ring.Owner[4, 2] == -1, "Enclosed rival");
        board[4, 2] = 0;
        Check(new Territory(board, 2).Scores[0] == 5, "Protected tile");
        board[3, 2] = board[5, 2] = 1;
        ring = new Territory(board, 2);
        Check(ring.Scores.SequenceEqual(new[] { 2, 2 }) && ring.Owner[4, 2] == -1, "Tied boundary");
        board[3, 2] = -1;
        Check(!new Territory(board, 2).Enclosed[4, 2], "Opened wall");
        for (int x = 0; x < 7; x++)
            for (int y = 0; y < 5; y++) board[x, y] = 0;
        Check(new Territory(board, 1).Scores[0] == 35, "Full rectangle");
    }

    static void Rounds()
    {
        var original = new Rules { Width = 25, Height = 25, Players = 5 };
        Check(new Match(original, 0).Bag.Count == 75, "Original scene deal");
        var extremes = new Rules { Width = -9, Height = 900, Players = 200, Rounds = 5000 }.Validated();
        Check(extremes.Width == 4 && extremes.Height == 64 && extremes.Players == 16 && extremes.Deal == 16, "Bounds");
        foreach (int count in Enumerable.Range(1, 16))
        {
            foreach (var size in new[] { (4, 4), (4, 64), (64, 4), (8, 17), (25, 25), (64, 64) })
            {
                var m = new Match(new Rules { Width = size.Item1, Height = size.Item2, Players = count }, count);
                int initial = m.Bag.Count;
                Check(initial > 0 && initial % count == 0, "Equal rounds");
                var originalBag = m.Bag.ToArray();
                var rng = new Random(count);
                while (!m.Finished)
                {
                    int turn = m.Turn;
                    Check(m.Seat == turn % count && m.Bag.Count + turn == initial, "Turn and tray sync");
                    Check(!m.Place(new Cell(-1, 0)) && !m.Remove(new Cell(-1, 0)), "Out of bounds");
                    var empty = m.Filled;
                    var shape = m.Hand;
                    Check(shape.Cells.Length >= 1 && shape.Cells.Length <= 5, "Piece size");
                    var connected = new HashSet<Cell> { shape.Cells[0] };
                    for (int i = 0; i < 5; i++)
                        foreach (var p in shape.Cells)
                            if (Cell.Sides.Any(d => connected.Contains(p + d))) connected.Add(p);
                    Check(connected.Count == shape.Cells.Length, "Four-connected polyomino");
                    Check(shape.Cells.SequenceEqual(shape.Rotate(true).Rotate(true).Rotate(true).Rotate(true).Cells)
                        && shape.Cells.SequenceEqual(shape.Flip().Flip().Cells), "Shape transformations");
                    bool madeMove = false;
                    if (m.HasMove && turn % 7 != 4)
                    {
                        int start = rng.Next(m.Board.Length);
                        for (int i = 0; i < m.Board.Length; i++)
                        {
                            int pos = (start + i) % m.Board.Length;
                            var p = new Cell(pos % size.Item1, pos / size.Item1);
                            if (!m.Place(p)) continue;
                            madeMove = true;
                            Check(m.Filled == empty + shape.Cells.Length, "Place count");
                            if (!m.Finished)
                            {

                                var offset = m.Hand.Cells[0]; var prev = shape.Cells[0];
                                var conflict = new Cell(p.x + prev.x - offset.x, p.y + prev.y - offset.y);
                                Check(!m.Place(conflict), "Overlap rejected");
                            }
                            break;
                        }
                        Check(madeMove, "Move finder returns a playable choice");
                    }
                    else if (m.Filled > 0 && turn % 2 == 0)
                    {
                        for (int x = 0; x < size.Item1 && !madeMove; x++)
                            for (int y = 0; y < size.Item2 && !madeMove; y++)
                                madeMove = m.Remove(new Cell(x, y));
                        Check(madeMove && m.Filled < empty, "Removal count");
                    }
                    if (!madeMove) m.Pass();
                    Check(m.Turn == turn + 1, "One action per turn");
                    Check(m.Map.Scores.Sum() <= m.Board.Length, "Score cap");
                    Check(m.Map.Scores.Sum() == m.Map.Owner.Cast<int>().Count(x => x >= 0), "Map matches scores");
                }
                Check(m.Bag.Count == 0 || m.Filled == m.Board.Length, "End conditions");
                Check(!m.Place(new Cell(0, 0)) && !m.Remove(new Cell(0, 0)), "Final board locked");
                while (m.CanUndo) Check(m.Undo(), "Undo to start");
                Check(!m.Undo() && m.Filled == 0 && m.Map.Scores.Sum() == 0 && m.Board.Cast<int>().All(n => n < 0)
                    && m.Bag.SequenceEqual(originalBag), "Undo restores every piece, seat and score");
            }
        }
        var tiny = new Match(new Rules { Players = 1, Width = 4, Height = 4, Rounds = 16 }, 0);
        for (int i = 0; i < 16; i++) tiny.Bag[i] = new Shape(new[] { new Cell(0, 0) });
        for (int i = 0; i < 16; i++)
        {
            tiny.Select(0);
            Check(tiny.Place(new Cell(i % 4, i / 4)), "Fill every square");
        }
        Check(tiny.Finished && tiny.Map.Scores[0] == 16 && tiny.Undo() && !tiny.Finished, "Undo from results");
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
        Tap(220, 420); Frame(text: "25"); Frame("Tab"); Frame(text: "25"); Frame("Tab"); Frame(text: "5"); Frame("Enter");
        Tap(450, 568); Tap(655, 325); Frame(text: "Alice"); Frame("Enter"); Frame("Escape");
        Check(app.Settings().Contains("Alice"), "Name editing");
        var cfg = app.Settings();
        app = new Table(canvas) { Seed = 312 };
        app.Restore(cfg);
        Check(app.Settings() == cfg, "Preference round trip");
        Tap(318, 673);
        var m = app.Game;
        Check(m != null && m.Bag.Count == 75, "Start using mouse");
        Tap(1364, 62); Tap(788, 443); Check(m.Turn == 0, "Pause blocks clicks"); Frame("Escape");
        Tap(1526, 563); Tap(1265, 239); Check(m.Selected == 9, "Tray navigation");
        Frame("E"); Frame("F"); var hand = m.Hand;
        Tap(788, 443); Check(m.Turn == 1 && m.Filled == hand.Cells.Length, "Click to place");
        Frame("T"); Tap(640, 350); Check(m.Turn == 1, "Territory view blocks clicks"); Frame("T");
        Frame("", 788, 443, remove: true); Check(m.Turn == 2 && m.Filled == 0, "Right-click removal");
        Frame("U"); Frame("U");
        Check(m.Turn == 0 && m.Hand == hand && m.Selected == 9, "Undo orientation and selection");
        Frame("P"); Frame("Enter"); Check(m.Turn == 1 && m.Filled == 0, "Confirm pass");
        for (int i = 0; i < 15; i++) Frame("", 788, 443, scroll: 1);
        Frame("Left"); Frame("Up"); Frame("R");
        Tap(1364, 62); Tap(745, 557); Tap(942, 541);
        Check(app.Game == null, "Return to setup");
        app.Options.Width = 64; app.Options.Height = 64; app.Options.Players = 16;
        Frame("Enter"); Frame();
        Check(canvas.Count > 64 * 64 * 6, "All grid cells rendered");
        foreach (var size in new[] { (1024, 768), (1280, 720), (3440, 1440), (1920, 1080) })
        {
            app.Frame(size.Item1, size.Item2, 1, new InputFrame());
            Check(canvas.Vertices.Take(canvas.Count).All(v => float.IsFinite(v.X) && float.IsFinite(v.Y)), "Responsive mesh");
        }
    }

    static void Main()
    {
        Score(); Rounds(); UI();
        Console.WriteLine($"{checks:N0} assertions passed across 96 complete matches, scoring fixtures and UI checks.");
    }
}
