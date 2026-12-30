using System.IO;
using System.Linq;
using System.Reflection;
using Strategio;

static partial class Tests
{
    static void DesktopGuards()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Types");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var canvas = new Canvas(bytes.ToArray());
        var app = new Table(canvas);
        float time = 1;
        void Frame(string key = "", int x = 0, int y = 0, bool click = false)
        {
            time += .06f;
            app.Frame(1600, 900, time, new InputFrame { Key = key, X = x, Y = y, Click = click });
        }
        void Tap(int x, int y) => Frame("", x, y, true);
        Match Start(bool plague = false, int side = 16)
        {
            app = new Table(canvas) { Seed = 312 };
            app.Options.Width = app.Options.Height = side;
            app.Options.Players = 2;
            app.Options.PlagueEnabled = plague;
            app.Options.Rounds = 10;
            Frame("Enter");
            return app.Game;
        }

        void CheckPreview(Match current, Match before, string action)
        {
            Check(current.Turn == before.Turn && current.Seat == before.Seat && !current.Reveal &&
                current.Filled == before.Filled && current.Map == before.Map &&
                current.Selected == before.Selected && current.Hand.Cells.SequenceEqual(before.Hand.Cells) &&
                current.Board.Cast<int>().SequenceEqual(before.Board.Cast<int>()) &&
                current.PieceId.Cast<int>().SequenceEqual(before.PieceId.Cast<int>()) &&
                current.LastBlack.SequenceEqual(before.LastBlack) &&
                Enumerable.Range(0, current.Setup.Players).All(s =>
                    current.Tray(s).SequenceEqual(before.Tray(s)) && current.SkipCount(s) == before.SkipCount(s)),
                action + " leaves the board, score, Plague, tray, and turn costs unchanged");
        }

        // Pass and Leave match overlap playable squares and other dialogs.
        var m = Start();
        Frame("P"); Tap(930, 550); Frame(); Tap(932, 549); Frame("Enter");
        Check(m.Turn == 1 && m.Filled == 0, "Double-clicking Pass cannot pin a build for the next player");
        Frame("Escape"); Tap(930, 550); Frame(); Tap(930, 550);
        Check(app.Game == m && m.Turn == 1, "Double-clicking New match cannot confirm abandonment");
        time += app.DoubleClickSeconds;
        Tap(930, 550);
        Check(app.Game == null, "A deliberate confirmation leaves the match");

        m = Start();
        Pick(m, 1);
        var before = m.Fork();
        Tap(765, 420); Tap(765, 420); Tap(811, 420);
        CheckPreview(m, before, "Repositioning a pending shape");
        Tap(1384, 825); Frame(); Tap(1384, 825); Frame("Enter");
        CheckPreview(m, before, "Double-clicking Cancel above Pass");
        Tap(765, 420); Tap(811, 420); Frame("", 950, 340);
        Tap(1299, 755); Frame(); Tap(1299, 755);
        Check(m.Turn == 1 && m.Filled == 1 && m.PieceId[8, 7] == 1 && m.PieceId[7, 7] == 0,
            "Confirm places only the repositioned shape and ignores subsequent hover");
        Pick(m, 1); Tap(765, 420); Frame("Enter");
        Check(m.Turn == 2 && m.Filled == 2, "Double-clicking Confirm cannot arm Siege on the next turn");

        // The second player opens round two and can protect the piece just built.
        Pick(m, 1); Frame("G"); Tap(765, 420);
        before = m.Fork();
        Tap(720, 420); Frame("Escape"); Frame("Enter");
        CheckPreview(m, before, "Cancelling a fortification");
        Check(!m.Fortified(2), "A cancelled fortification leaves no shield");
        Tap(720, 420); Frame("Enter");
        Check(m.Turn == 3 && m.Filled == 2 && m.Fortified(2) && !m.SkipsNext(m.LastActor) &&
            m.LastSkipped.Count == 0 && m.Tray(m.LastActor).Count == before.Bag.Count - 1 &&
            m.PieceId[6, 7] == 0, "Confirming a repositioned fortification spends one shape without a build or skip");
        Pick(m, 1); Frame("X"); Tap(765, 420);
        before = m.Fork();
        Tap(765, 465); Frame("Enter"); Tap(1384, 755);
        CheckPreview(m, before, "Trying to confirm without an attack choice");
        Tap(1384, 525); Tap(1384, 620); Tap(1384, 825);
        CheckPreview(m, before, "Changing shield attack costs then cancelling");
        Check(m.Fortified(2), "Choosing a shield attack cannot break the shield");
        Tap(765, 465); Frame("Enter");
        CheckPreview(m, before, "Cancelling clears the previous shield choice");
        Tap(1384, 525); Frame("Enter");
        Check(m.LastActionTurn == 4 && m.Filled == 3 && !m.Fortified(2) && m.PieceId[7, 7] == 2 &&
            m.LastSkipped.SequenceEqual(new[] { m.LastActor }) && m.Seat == m.Board[7, 7],
            "Breaking only the shield skips the attacker and returns control to the defender");

        m = Start(plague: true);
        var target = m.LastBlack[0];
        Pick(m, 5);
        var anchor = Beside(m, target);
        var pivot = anchor + m.Footprint.Pivot;
        void TapCell(Cell cell) => Tap((int)(426 + 45.25 * (cell.x + .5)), (int)(81 + 45.25 * (cell.y + .5)));
        Frame("X"); TapCell(target);
        before = m.Fork();
        TapCell(pivot); Frame(); Tap(1384, 825); Frame("Enter");
        CheckPreview(m, before, "Cancelling a Plague siege");
        TapCell(pivot); Tap(1384, 755);
        Check(m.LastActionTurn == 1 && m.Filled == 5 && m.LastGrowth == Plague.Growth.Seed && !m.SkipsNext(m.LastActor),
            "Only a confirmed siege triggers a fresh outbreak");
        before = m.Fork();
        Frame("U"); Frame("Undo"); Tap(930, 550);
        CheckPreview(m, before, "Former undo shortcuts and approval location after a fresh draw");

        m = Start(side: 64);
        Pick(m, 1); Tap(782, 437); Frame("Enter");
        Pick(m, 1); Tap(793, 437); Frame("Enter");
        Check(m.Turn == 2 && m.Filled == 2, "Quick clicks on adjacent squares work even on the largest board");
    }
}
