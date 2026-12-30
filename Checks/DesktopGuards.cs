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

        // The middle of Pass, Approve and Leave match overlaps playable squares.
        var m = Start();
        Frame("P"); Tap(930, 550); Frame(); Tap(932, 549);
        Check(m.Turn == 1 && m.Filled == 0, "Double-clicking Pass cannot build for the next player");
        Frame("U"); Frame("Enter"); Frame("Undo");
        Check(m.Turn == 1, "Keyboard shortcuts cannot accept an undo");
        Tap(930, 550); Frame(); Tap(930, 550);
        Check(m.Turn == 0 && m.Filled == 0, "Approving undo twice does not spend the replay");
        time += app.DoubleClickSeconds;
        Tap(930, 550);
        Check(m.Turn == 1 && m.Filled > 0 && !m.CanUndo, "A deliberate later click can place the replay");
        Frame("Escape"); Tap(930, 550); Frame(); Tap(930, 550);
        Check(app.Game == m && m.Turn == 1, "Double-clicking New match cannot confirm abandonment");
        time += app.DoubleClickSeconds;
        Tap(930, 550);
        Check(app.Game == null, "A deliberate confirmation leaves the match");

        m = Start(plague: true);
        var opening = m.LastBlack.ToArray();
        Frame("P"); Frame("Enter");
        Check(m.Approver == m.Seat && m.Approver != m.LastActor && !m.Undo(m.LastActor),
            "The player who passed cannot approve undoing a Plague draw");
        Frame("U"); Tap(930, 550);
        Check(m.Turn == 0 && m.LastBlack.SequenceEqual(opening), "Independent approval restores the previous draw");
        Frame("P"); Frame("Enter");
        Check(!m.CanUndo, "One approval cannot be reused to preview more draws");

        // A fortification leaves its payment square empty and usable by the next seat.
        m = Start();
        Pick(m, 1); Tap(765, 420);
        Pick(m, 1); Tap(811, 420);
        Check(m.LastActor == m.Seat && m.Approver != m.LastActor && !m.Undo(m.LastActor),
            "A back-to-back turn still needs a different approver");
        Pick(m, 1); Frame("G"); Tap(811, 420); Tap(856, 420);
        Pick(m, 1); Tap(856, 420);
        Check(m.Turn == 3 && m.Filled == 2 && m.Fortified(2), "Fortifying twice cannot build on the spent square");
        Tap(901, 420);
        Check(m.Turn == 4 && m.Filled == 3, "A different square works immediately after handover");

        m = Start(side: 64);
        Pick(m, 1); Tap(782, 437);
        Pick(m, 1); Tap(793, 437);
        Check(m.Turn == 2 && m.Filled == 2, "Quick clicks on adjacent squares work even on the largest board");
    }
}
