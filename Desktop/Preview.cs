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
            void Render(string name = "", string key = "", int x = 0, int y = 0, bool click = false, string text = "", bool rightClick = false)
            {
                app.Frame(1600, 900, 2, new InputFrame { X = x, Y = y, Key = key, Click = click, RightClick = rightClick, Text = text });
                if (name == "") return;
                r.Render(1600, 900);
                r.Capture(Path.Combine(folder, name + ".png"));
            }
            Render("Setup");
            Render("", "", 454, 777, true);
            Render("Length");
            Render("", "", 855, 406, true);
            if (app.Options.Rounds != 15) throw new InvalidOperationException("Expected a shorter custom match.");
            Render("CustomLength");
            Render("", "", 672, 635, true);
            Render("", "Enter");
            if (app.Options.Rounds != 0 || app.Options.Deal != 16)
                throw new InvalidOperationException("Automatic length did not restore full coverage.");
            Render("Rules", "F1");
            Render("", "", 669, 783, true);
            Render("Tactics");
            Render("", "", 870, 783, true);
            Render("Plague");
            Render("", "Escape");
            Render("", "Enter");
            if (app.Game.TotalTurns != 64 || app.Game.Bag.Count != 16)
                throw new InvalidOperationException("A 16 × 16 four-player match should deal 16 shapes per player.");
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
                int hand = duel.Bag.Count;
                bool penultimate = duel.Round == duel.Setup.Deal - 1;
                bool choice = !shield && duel.Fortified(opening);
                int before = duel.Filled;
                Render("", shield ? "G" : "X");
                for (int slot = 0; slot < duel.Bag.Count; slot++)
                {
                    Render("", (slot + 1).ToString());
                    for (int x = 0; x < duel.Setup.Width; x++)
                        for (int y = 0; y < duel.Setup.Height; y++)
                        {
                            var anchor = new Cell(x, y);
                            if (duel.TacticError(anchor, target, shield, pierce) != null) continue;
                            Render("", "", X(target.x), Y(target.y), true);
                            if (duel.Turn != turn) throw new InvalidOperationException("Picking a target spent a turn.");
                            var pivot = anchor + duel.Footprint.Pivot;
                            int cost = duel.Footprint.Cells.Length;
                            if (!penultimate && opening < 0)
                                Render(shield ? "Reinforce" : choice ? "TargetShield" : "AttackSeed", "", X(pivot.x), Y(pivot.y));
                            Render("", "", X(pivot.x), Y(pivot.y), true);
                            if (shield && !penultimate)
                                Render(opening < 0 ? "FortifyPlague" : "FortifyOwn");
                            if (duel.Turn != turn || duel.Bag.Count != hand || duel.Filled != before || duel.Fortified(opening) != choice)
                                throw new InvalidOperationException("A tactic preview changed the board.");
                            if (choice)
                            {
                                Render(penultimate ? "PenultimateShield" : "ShieldAttack");
                                Render("", "Enter");
                                if (duel.Turn != turn) throw new InvalidOperationException("A shield attack requires an explicit choice.");
                                if (!duel.CanPierceTarget(target))
                                    throw new InvalidOperationException("Piercing the Plague needs no future turns.");
                                Render("", "Escape");
                                if (duel.Turn != turn || !duel.Fortified(opening))
                                    throw new InvalidOperationException("Cancelling a shield attack changed the board.");
                                Render("", "", X(pivot.x), Y(pivot.y), true);
                                Render("", "", 1384, pierce ? 620 : 525, true);
                                if (duel.Turn != turn || !duel.Fortified(opening))
                                    throw new InvalidOperationException("Choosing an attack must wait for confirmation.");
                            }
                            Render("", "", 1384, 755, true);
                            if (duel.Turn != turn + 1 || duel.SkipCount(actor) != 0 || duel.Tray(actor).Count != hand - 1 ||
                                duel.Filled != before + (shield ? 0 : cost) - duel.LastConversions.Count ||
                                duel.Fortified(opening) != shield)
                                throw new InvalidOperationException("Tactic target, shape or turn cost mismatch.");
                            return;
                        }
                }
                throw new InvalidOperationException("No placement beside the target.");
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

            // Both players keep their final build, even after a direct attack.
            StartTactics(4);
            while (duel.Round < duel.Setup.Deal - 1)
            {
                Render("", duel.Bag[0].Cells.Length == 5 ? "2" : "1");
                Render("", "P");
                Render("", "Enter");
            }
            // Negative piece IDs decrease with turn number, so the lowest
            // live ID is the newest even when there was no recent growth.
            int newest = 0;
            foreach (int id in duel.PieceId) newest = Math.Min(newest, id);
            if (newest == 0) throw new InvalidOperationException("No Plague piece available to shield.");
            target = duel.PieceCells(newest)[0];
            opening = duel.PieceId[target.x, target.y];
            PlayTactic(true);
            PlayTactic(false, true);
            if (duel.PieceId[target.x, target.y] == opening) throw new InvalidOperationException("Penultimate pierce failed.");
            while (!duel.FinalRound) { Render("", "P"); Render("", "Enter"); }
            Render("BuildOnly", "G");
            int builds = 0;
            while (!duel.Finished)
            {
                if (duel.CanUseTactics)
                    throw new InvalidOperationException("Final round allowed tactics.");
                foreach (int x in new[] { 1299, 1469 })
                {
                    Render("", "", x, 755, true);
                    if (app.Pointer) throw new InvalidOperationException("Final-round tactic button is active.");
                }
                BuildNext(0);
                builds++;
            }
            if (builds != duel.Setup.Players)
                throw new InvalidOperationException("Plague tactics must leave all final builds available.");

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
            void StartDuel(int seed, int rounds = 0)
            {
                app = new Table(r.Canvas) { Seed = seed };
                app.Options.Width = app.Options.Height = 8;
                app.Options.Players = 2;
                app.Options.Rounds = rounds;
                Render("", "Enter");
            }
            StartDuel(3);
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
            bool loss = false, tie = false, win = false;
            void CheckResult()
            {
                var game = app.Game;
                var map = game.Map;
                if (!game.Finished || game.PlagueWins != (map.PlagueScore >= map.TopScore))
                    throw new InvalidOperationException("The Plague must beat or tie the top player.");
                if (!loss && map.PlagueScore > map.TopScore) { Render("Result"); loss = true; }
                if (!win && map.PlagueScore < map.TopScore) { Render("Victory"); win = true; }
                // A tie with a nonzero runner-up distinguishes individual
                // scoring from a comparison against the combined scores.
                if (!tie && map.TopScore == map.PlagueScore && map.Combined > map.TopScore)
                {
                    Render("Equal");
                    tie = true;
                }
            }
            CheckResult();
            for (int seed = 0; seed < 128 && !(loss && tie && win); seed++)
            {
                StartDuel(seed);
                // Vary early passes to reach a range of scores.
                for (int i = 0; i < 2 * (seed % 4); i++) { Render("", "P"); Render("", "Enter"); }
                while (!app.Game.Finished) BuildNext(seed + app.Game.Turn * 3);
                CheckResult();
            }
            if (!loss || !tie || !win) throw new InvalidOperationException("Missing result examples.");

            // The opening is in the top-left corner. Rotate the first shape to
            // close both open edges and force a conversion on the next turn.
            StartDuel(2, 4);
            Render("", "1");
            Render("", "E");
            Render("", "E");
            int placed = app.Game.Footprint.Cells.Length;
            BuildNext(0);
            if (app.Game.LastGrowth != Plague.Growth.Convert || app.Game.LastConversions.Count != 1 ||
                app.Game.LastBlack.Count != 1 || app.Game.Map.Plagued != 2 || app.Game.Filled != placed - 1)
                throw new InvalidOperationException("The Plague must convert exactly one player tile.");
            var cell = app.Game.LastConversions[0];
            if (cell.x + cell.y != 1 || !cell.Equals(app.Game.LastBlack[0]) ||
                app.Game.Board[0, 0] != Plague.Black || app.Game.Board[cell.x, cell.y] != Plague.Black)
                throw new InvalidOperationException("Conversion must share an edge with the Plague.");
            Render("Conversion", "", X(cell.x), Y(cell.y));

            // Build a five-tile wall in the corner, then shield it before
            // the Plague runs out of empty neighbours.
            StartDuel(69, 4);
            Render("", "P"); Render("", "Enter");
            Render("", "2"); Render("", "E");
            BuildNext(0);
            Render("", "3"); Render("", "G");
            Render("", "", X(1), Y(1), true);
            Render("", "", X(3), Y(0), true);
            Render("", "Enter");
            if (app.Game.LastGrowth != Plague.Growth.BreakShield || app.Game.LastShieldBreaks.Count != 1 ||
                app.Game.LastBlack.Count != 0 || app.Game.Map.Plagued != 3 || app.Game.Filled != 5)
                throw new InvalidOperationException("A shield must absorb the first conversion attempt.");
            var hit = app.Game.LastShieldBreaks[0];
            Render("ShieldLost", "", X(hit.x), Y(hit.y));
            Render("", "P"); Render("", "Enter");
            if (app.Game.LastConversions.Count != 1 || !app.Game.LastConversions[0].Equals(hit))
                throw new InvalidOperationException("A sealed Plague must follow up on the same square.");
            Render("FollowUp", "", X(hit.x), Y(hit.y));
            app = new Table(r.Canvas) { Seed = 3 };
            Render("", "", 432, 271, true);
            Render("Classic");
            app.Options.Players = 2;
            Render("", "Enter");
            if (app.Game.Setup.PlagueEnabled) throw new InvalidOperationException("Switch did not disable Plague.");

            // The second player opens round two and shields their own piece.
            duel = app.Game;
            BuildNext(0);
            // An opponent is present but neither the button, keyboard nor
            // direct targeting should start an attack in the opening round.
            Render("OpeningRound", "", 1299, 755, true);
            if (app.Pointer) throw new InvalidOperationException("Round-one siege button enabled in Classic.");
            Render("", "X");
            Cell rival = duel.PieceCells(duel.LastPlaced)[0];
            Render("OpeningRival", "", X(rival.x), Y(rival.y), rightClick: true);
            BuildNext(128);
            Render("", "", 1299, 755);
            if (!app.Pointer) throw new InvalidOperationException("Round-two siege button disabled in Classic.");
            opening = duel.LastPlaced;
            target = duel.PieceCells(opening)[0];
            if (duel.Board[target.x, target.y] != duel.Seat || duel.TacticSkipCost(target) != 0)
                throw new InvalidOperationException("Protecting your own piece must keep your next turn.");
            PlayTactic(true);
            Render("Protected");
        }
    }
}
