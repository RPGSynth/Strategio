using System;
using System.IO;

namespace Strategio
{
    // Deterministic offscreen check using the production renderer. Never reads
    // or writes the user's preferences or starts audio.
    internal static class Preview
    {
        public static void Export(string folder)
        {
            Directory.CreateDirectory(folder);
            using var r = new Renderer(IntPtr.Zero);
            var app = new Table(r.Canvas) { Seed = 312 };
            void Render(string name = "", string key = "", int x = 0, int y = 0, bool click = false, string text = "")
            {
                app.Frame(1600, 900, 2, new InputFrame { X = x, Y = y, Key = key, Click = click, Text = text });
                if (name == "") return;
                r.Render(1600, 900);
                r.Capture(Path.Combine(folder, name + ".png"));
            }
            Render("Setup");
            Render("Rules", "F1");
            Render("", "", 669, 783, true);
            Render("Tactics");
            Render("", "", 870, 783, true);
            Render("Plague");
            Render("", "Escape");
            Render("", "Enter");
            Render("Play");
            int[] xs = { 640, 780, 930, 620, 930, 785, 765, 940, 640, 760, 930, 605 };
            int[] ys = { 304, 300, 300, 460, 460, 465, 610, 625, 625, 175, 185, 170 };
            for (int i = 0; i < xs.Length; i++) Render("", "", xs[i], ys[i], true);
            Render("Match", "", 802, 723);
            Render("Fortify", "G");
            Render("", "Escape");
            Render("", "X");
            Render("Siege", "5", 768, 195);
            Render("", "Escape");
            Render("Consent", "U");
            Render("", "Escape");
            Render("Scout", "T");
            Render("", "Enter");
            Render("Territory");
            Render("", "T");
            Render("");
            Render("Pause", "Escape");

            app = new Table(r.Canvas) { Seed = 1 };
            Render("", "", 215, 420, true); Render("", "", 0, 0, false, "64"); Render("", "Tab");
            Render("", "", 0, 0, false, "22"); Render("", "Tab");
            Render("", "", 0, 0, false, "16"); Render("", "Enter");
            if (app.Options.Width != 64 || app.Options.Height != 22 || app.Options.Players != 16)
                throw new InvalidOperationException("Custom setup did not persist.");
            Render("Players", "", 425, 560, true);
            Render("", "Escape");
            Render("", "Enter");
            Render("Wide");
            app = new Table(r.Canvas) { Seed = 3 };
            app.Options.Width = 8; app.Options.Height = 8; app.Options.Players = 2;
            Render("", "Enter");
            Render("Duel");
            Render("Pass", "P");
            while (!app.Game.FinalRound)
            {
                if (app.Game.Turn != 0) Render("", "P");
                Render("", "Enter");
            }
            Render("Final");
            void BuildNext(int start)
            {
                var m = app.Game;
                int turn = m.Turn;
                for (int i = 0; i < 64 && m.Turn == turn; i++)
                {
                    int pos = (i + start) % 64;
                    var q = new Cell(pos % 8, pos / 8);
                    if (!m.CanPlace(q)) continue;
                    var pivot = q + m.Footprint.Pivot;
                    Render("", "", (int)(426 + 90.5 * (pivot.x + .5)), (int)(81 + 90.5 * (pivot.y + .5)), true);
                }
                if (m.Turn == turn) throw new InvalidOperationException("Stalled during a duel.");
            }
            while (!app.Game.Finished) BuildNext(0);
            Render("Result");
            if (!app.Game.PlagueWins) throw new InvalidOperationException("Missing Plague victory.");
            bool tie = false, win = false;
            for (int seed = 0; seed < 100 && !(tie && win); seed++)
            {
                app = new Table(r.Canvas) { Seed = seed };
                app.Options.Width = app.Options.Height = 8;
                app.Options.Players = 2;
                Render("", "Enter");
                while (!app.Game.Finished) BuildNext(seed + app.Game.Turn * 3);
                if (!tie && app.Game.Map.Combined == Territory.Unit * app.Game.Map.Plagued)
                {
                    if (!app.Game.PlagueWins) throw new InvalidOperationException("The Plague must win ties.");
                    Render("Equal");
                    tie = true;
                }
                if (!win && app.Game.PlayersWin)
                {
                    Render("Victory");
                    win = true;
                }
            }
            if (!tie || !win) throw new InvalidOperationException("Missing result examples.");
            app = new Table(r.Canvas) { Seed = 3 };
            Render("", "", 432, 271, true);
            Render("Classic");
            Render("", "Enter");
            if (app.Game.Setup.PlagueEnabled) throw new InvalidOperationException("Switch did not disable Plague.");
        }
    }
}
