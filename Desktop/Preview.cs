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
            for (int i = 0; i < xs.Length; i++)
            {
                Render("", "", xs[i], ys[i], true);
                Render("", "Enter");
            }
            Render("Match", "", 802, 723);
            Render("Fortify", "G");
            Render("", "Escape");
            Render("", "X");
            Render("Siege", "5", 768, 195);
            Render("", "Escape");
            BuildNext(13 * 16 + 7, previewOnly: true);
            Render("Scout", "T");
            Render("", "Enter");
            Render("Territory");
            Render("", "T");
            Render("");
            Render("Pause", "Escape");

            // Exercise opening tactics on the random seed through the real UI.
            Match duel = null;
            Cell target = default;
            int opening = 0;
            void StartTactics(int rounds = 0)
            {
                app = new Table(r.Canvas) { Seed = 312 };
                app.Options.Rounds = rounds;
                Render("", "Enter");
                duel = app.Game;
                if (duel.Turn != 0 || duel.LastGrowth != Plague.Growth.Seed || duel.LastBlack.Count == 0)
                    throw new InvalidOperationException("The Plague must start before the first move.");
                target = duel.LastBlack[0];
                opening = duel.PieceId[target.x, target.y];
                if (opening >= 0 || duel.Fortified(opening)) throw new InvalidOperationException("Expected an unshielded opening piece.");
            }
            int X(int col) => (int)(426 + 724d / app.Game.Setup.Width * (col + .5));
            int Y(int row) => (int)(81 + 724d / app.Game.Setup.Height * (row + .5));
            void PlayTactic(bool shield, bool pierce = false)
            {
                int turn = duel.Turn;
                int actor = duel.Seat;
                int skips = pierce ? 2 : 1;
                bool choice = !shield && duel.Fortified(opening);
                int before = duel.Filled;
                Render("", shield ? "G" : "X");
                for (int slot = 0; slot < duel.Bag.Count; slot++)
                {
                    Render("", (slot + 1).ToString());
                    for (int x = 0; x < 16; x++)
                        for (int y = 0; y < 16; y++)
                        {
                            var anchor = new Cell(x, y);
                            if (duel.TacticError(anchor, target, shield, pierce) != null) continue;
                            Render("", "", X(target.x), Y(target.y), true);
                            if (duel.Turn != turn) throw new InvalidOperationException("Picking a target spent a turn.");
                            var pivot = anchor + duel.Footprint.Pivot;
                            int cost = duel.Footprint.Cells.Length;
                            if (duel.CanPierce)
                                Render(shield ? "Reinforce" : choice ? "TargetShield" : "AttackSeed", "", X(pivot.x), Y(pivot.y));
                            Render("", "", X(pivot.x), Y(pivot.y), true);
                            if (duel.Turn != turn || duel.Filled != before || duel.Fortified(opening) != choice)
                                throw new InvalidOperationException("A tactic preview changed the board.");
                            if (choice)
                            {
                                Render(duel.CanPierce ? "ShieldAttack" : "PenultimateShield");
                                Render("", "Enter");
                                if (duel.Turn != turn) throw new InvalidOperationException("A shield attack requires an explicit choice.");
                                if (!duel.CanPierce)
                                {
                                    Render("", "", 1384, 620, true);
                                    Render("", "Enter");
                                    if (duel.Turn != turn) throw new InvalidOperationException("Insufficient turns for a direct attack.");
                                }
                                Render("", "Escape");
                                if (duel.Turn != turn || !duel.Fortified(opening))
                                    throw new InvalidOperationException("Cancelling a shield attack changed the board.");
                                Render("", "", X(pivot.x), Y(pivot.y), true);
                                Render("", "", 1384, pierce ? 620 : 525, true);
                                if (duel.Turn != turn || !duel.Fortified(opening))
                                    throw new InvalidOperationException("Choosing an attack must wait for confirmation.");
                            }
                            Render("", "", 1384, 755, true);
                            if (duel.LastActionTurn != turn + 1 || duel.SkipCount(actor) != skips ||
                                duel.Filled != before + (shield ? 0 : cost) ||
                                duel.Fortified(opening) != shield)
                                throw new InvalidOperationException("Black target, shield or turn cost mismatch.");
                            return;
                        }
                }
                throw new InvalidOperationException("No placement beside the Plague.");
            }
            StartTactics();
            PlayTactic(false);
            if (duel.LastGrowth != Plague.Growth.Seed || duel.LastBlack.Count == 0 ||
                duel.Map.Plagued != duel.LastBlack.Count || duel.PieceId[target.x, target.y] == opening)
                throw new InvalidOperationException("A fresh seed must replace the cleared Plague.");
            Render("Return");
            StartTactics();
            PlayTactic(true);
            Render("Shielded");
            if (duel.TargetError(target, true) == null) throw new InvalidOperationException("Shields cannot stack.");
            PlayTactic(false);
            if (duel.PieceId[target.x, target.y] != opening) throw new InvalidOperationException("Shield break removed its target.");
            Render("Broken");
            StartTactics();
            PlayTactic(true);
            PlayTactic(false, true);
            if (duel.PieceId[target.x, target.y] == opening) throw new InvalidOperationException("Direct attack left its target.");
            Render("Pierced");

            // Both the shield and the attack cost a final-round turn.
            StartTactics(4);
            while (duel.Round < duel.Setup.Deal - 1)
            {
                Render("", duel.Bag[0].Cells.Length == 5 ? "2" : "1");
                Render("", "P");
                Render("", "Enter");
            }
            target = duel.LastBlack[0];
            opening = duel.PieceId[target.x, target.y];
            int defender = duel.Seat;
            PlayTactic(true);
            int attacker = duel.Seat;
            PlayTactic(false);
            if (duel.PieceId[target.x, target.y] != opening) throw new InvalidOperationException("Shield break removed its target.");
            while (!duel.FinalRound) { Render("", "P"); Render("", "Enter"); }
            Render("BuildOnly", "G");
            int builds = 0;
            while (!duel.Finished)
            {
                if (duel.Seat == defender || duel.Seat == attacker || duel.CanUseTactics)
                    throw new InvalidOperationException("Final round allowed a skipped player or tactics.");
                foreach (int x in new[] { 1299, 1469 })
                {
                    Render("", "", x, 755, true);
                    if (app.Pointer) throw new InvalidOperationException("Final-round tactic button is active.");
                }
                BuildNext(0);
                builds++;
            }
            if (builds != duel.Setup.Players - 2)
                throw new InvalidOperationException("Expected two final-round skips.");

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
            Render("Final", "X");
            void BuildNext(int start, bool previewOnly = false)
            {
                var m = app.Game;
                int turn = m.Turn;
                for (int i = 0; i < m.Board.Length && m.Turn == turn; i++)
                {
                    int pos = (i + start) % m.Board.Length;
                    var q = new Cell(pos % m.Setup.Width, pos / m.Setup.Width);
                    if (!m.CanPlace(q)) continue;
                    var pivot = q + m.Footprint.Pivot;
                    Render("", "", X(pivot.x), Y(pivot.y), true);
                    if (m.Turn != turn) throw new InvalidOperationException("Build committed before confirmation.");
                    if (previewOnly)
                    {
                        Render("Preview", "", 1384, 755);
                        Render("", "Escape");
                        if (m.Turn != turn) throw new InvalidOperationException("Cancelling a build changed the turn.");
                        return;
                    }
                    Render("", "Enter");
                }
                if (m.Turn == turn) throw new InvalidOperationException("Stalled during a build.");
            }
            while (app.Game.Remaining > 1) BuildNext(0);
            int lastBlack = app.Game.Map.Plagued;
            BuildNext(0);
            if (app.Game.Map.Plagued != lastBlack || app.Game.LastBlack.Count != 0)
                throw new InvalidOperationException("Unexpected growth after the last move.");
            Render("Result");
            if (!app.Game.PlagueWins) throw new InvalidOperationException("Missing Plague victory.");
            bool tie = false, win = false;
            for (int seed = 0; seed < 100 && !(tie && win); seed++)
            {
                app = new Table(r.Canvas) { Seed = seed };
                app.Options.Width = app.Options.Height = 8;
                app.Options.Players = 2;
                Render("", "Enter");
                // Four early passes let the three-tile Plague draw level with
                // builders on this short board, exercising the exact tie rule.
                if (win) for (int i = 0; i < 4; i++) { Render("", "P"); Render("", "Enter"); }
                while (!app.Game.Finished) BuildNext(seed + app.Game.Turn * 3);
                if (!tie && app.Game.Map.Combined == app.Game.Map.PlagueScore)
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
