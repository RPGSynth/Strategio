using System;
using static Strategio.Canvas;

namespace Strategio
{
    public sealed partial class Table
    {
        void Popup()
        {
            if (editing >= 0) EditInput();
            bool escape = input.Key == "Escape";
            void Sheet(int w, int h, string title)
            {
                float x = 800 - w / 2f, y = 450 - h / 2f;
                c.Box(c.Left, c.Top, c.Right - c.Left, c.Bottom - c.Top, 0, 0x020815, .78f);
                c.Box(x, y + 8, w, h, 23, 0x040a18);
                c.Box(x, y, w, h, 23, Panel);
                c.Box(x, y, w, h, 23, 0xba965f, 1, 1.8f);
                Ornament(new Point(800, y + 37), 58);
                c.Text(title, 800, y + 91, 45, Ivory, Serif, .5f);
            }
            switch (dialog)
            {
                case Dialog.People:
                    {
                        int columns = Options.Players > 6 ? 2 : 1, rows = (Options.Players + columns - 1) / columns;
                        int h = 250 + 66 * rows;
                        float y = 450 - h * .5f;
                        Sheet(columns == 1 ? 496 : 848, h, "Player names");
                        for (int i = 0; i < Options.Players; i++)
                        {
                            float px = columns == 1 ? 614 : 418 + 392 * (i % 2), py = y + 144 + (i / columns) * 66;
                            bool hot = Hover(px, py, 372, 55), selected = editing == 10 + i;
                            c.Box(px, py, 372, 55, 10, Field);
                            c.Box(px, py, 372, 55, 10, selected || hot ? Gold : Edge, 1, 1.3f);
                            Gem(new Point(px + 28, py + 27), 15, i);
                            if (selected)
                            {
                                float width = c.Measure(draft, 21, Bold);
                                if (selectAll) c.Box(px + 53, py + 9, width + 10, 37, 5, 0x395875);
                                else Caret(px + 62 + width, py + 27);
                                c.Text(draft, px + 58, py + 27, 21, Ivory, Bold);
                            }
                            else c.Text(names[i], px + 58, py + 27, 21, Ivory, Bold);
                            Symbol(new Point(px + 341, py + 27), "edit", 19, hot ? Gold : Muted);
                            if (Hit(hot)) BeginEdit(10 + i, names[i]);
                        }
                        if (Button(662, y + h - 83, 276, 53, "Done", true) || escape || input.Key == "Enter") Open(Dialog.None);
                        break;
                    }
                case Dialog.Length:
                    {
                        Sheet(600, 474, "Match length");
                        c.Text("Each player has one turn per round unless skipped.", 800, 372, 21, Muted, Sans, .5f);
                        c.Text("Rounds", 562, 457, 22, Ivory, Bold);
                        Stepper(3, 827, 425, 210, Options.Validated().Deal, Options.MinDeal, Options.MaxRounds);
                        c.Text((Options.Rounds == 0 ? "Automatic" : "Custom") + "   /   " + Options.Validated().Deal + " per player", 800, 535, 19, Gold, Sans, .5f);
                        if (Button(561, 595, 220, 56, "Automatic")) Options.Rounds = 0;
                        if (Button(801, 595, 236, 56, "Done", true) || escape || input.Key == "Enter") Open(Dialog.None);
                        break;
                    }
                case Dialog.Help:
                case Dialog.Tactics:
                case Dialog.Outbreak:
                    {
                        bool tactics = dialog == Dialog.Tactics;
                        bool outbreak = dialog == Dialog.Outbreak;
                        Sheet(910, 800, outbreak ? "The Plague" : tactics ? "Tactics" : "How to play");
                        void Row(int index, string heading, string a, string b)
                        {
                            float y = outbreak ? 206 + index * 111 : 196 + index * 94;
                            if (outbreak) c.Obsidian(new Point(421, y), new Point(14, 0), new Point(0, 14), index);
                            else Gem(new Point(421, y), 13, index % 4);
                            c.Text(heading, 459, y, 23, Gold, Bold);
                            c.Text(a, 459, y + 34, 19.5f, Ivory);
                            c.Text(b, 459, y + 62, 19.5f, Ivory);
                        }
                        if (outbreak)
                        {
                            Row(0, "The Plague moves first", "Before each turn, even the first and any skips, the Plague tries to",
                                "place a shape of up to three tiles. Its first landing is random.");
                            Row(1, "Box it in", "The Plague spreads only along black edges. Clear the last black piece",
                                "and it can return anywhere on the board before the next turn.");
                            Row(2, "Black walls win territory", "Every black tile scores one point, even inside a rival pocket.",
                                "Black wall tiles vote. Isolated islands inside a pocket do not.");
                            Row(3, "Attack or reinforce", "Before the final round, you can attack a black piece or shield it.",
                                "To shield it, sacrifice a shape along its edge and skip your next turn.");
                            Row(4, "Survive together, win on points", "Your combined score must beat the Plague. It wins ties.",
                                "If you survive, the highest score wins. Tied leaders share victory.");
                        }
                        else if (!tactics)
                        {
                            Row(0, "Take turns", "You each start with the same shapes. The opening player rotates.",
                                "In the final round, build unless you owe a skip.");
                            Row(1, "Build your position", "Pick a shape and click an empty spot. Rotate with Q or E and flip",
                                "with F. If no shape fits anywhere, you can still place one square.");
                            Row(2, "Score each pocket separately", "An intact wall blocks all horizontal and vertical paths to the edge.",
                                "Each wall tile votes once per pocket. Tied leaders split empty cells.");
                            Row(3, "Win with the most votes", "Only the outer wall votes. A detached ring can win the space",
                                "inside it, but has no vote in the surrounding pocket.");
                            Row(4, "Count each tile once", "Exposed tiles score. Interior walls score if you lead or tie on either",
                                "side. Buried tiles are judged by their original piece.");
                            Row(5, "Read the board", "Scroll to zoom, middle-drag to pan and press R to fit. N shows player",
                                "numbers. Highest score wins if you survive any active Plague.");
                        }
                        else
                        {
                            Row(0, "Siege   /   X or right-click", "Select a rival or black piece. Place an equal or larger shape beside it.",
                                "Your shape stays. Remove the target and skip your next turn.");
                            Row(1, "Protection after a loss", "Lose a piece and you are safe until you act or one turn cycle passes,",
                                "whichever comes first. Skipped turns count toward that cycle.");
                            Row(2, "Attacking a shield", "Breaking a shield costs one skip and gives no protection.",
                                "Removing both shield and piece requires two future turns to skip.");
                            Row(3, "Fortify   /   G", "Sacrifice a shape beside your own piece or a black piece and skip",
                                "your next turn. Each piece can hold one shield until it is broken.");
                            Row(4, "Final round", "Only building is allowed. Any skips you owe still apply.",
                                "Until then, T spends a shape to scout. P discards a shape to pass.");
                            Row(5, "Undo   /   U", "A different player must approve undoing the last move.",
                                "A replay, a scouting turn and a finished match cannot be undone.");
                        }
                        if (Button(398, 763, 182, 54, "Basics", false, null, tactics || outbreak)) Open(Dialog.Help);
                        if (Button(593, 763, 182, 54, "Tactics", false, null, !tactics)) Open(Dialog.Tactics);
                        if (Button(788, 763, 211, 54, "The Plague", false, null, !outbreak)) Open(Dialog.Outbreak);
                        if (Button(1012, 763, 190, 54, "Got it", true) || escape || input.Key == "Enter" || input.Key == "F1") Open(returnTo);
                        break;
                    }
                case Dialog.ShieldAttack:
                    {
                        if (!ShieldAttack) { ClearTactic(); Open(Dialog.None); break; }
                        Sheet(768, 500, "Attack a shielded piece");
                        c.Text("Your attacking shape stays on the board.", 800, 359, 21, Ivory, Sans, .5f);
                        c.Line(new Point(800, 395), new Point(800, 557), 1.2f, Edge);
                        c.Text("The piece survives", 625, 414, 21, Ivory, Bold, .5f);
                        c.Text("Skip your next turn", 625, 451, 19, Gold, Sans, .5f);
                        c.Text("The piece is removed", 975, 414, 21, Ivory, Bold, .5f);
                        bool pierce = Game.CanPierce && Game.TacticError(pendingAnchor, marked.Value, false, true) == null;
                        c.Text(pierce ? "Skip your next two turns" : "Requires two future turns", 975, 451, 19, pierce ? Gold : Muted, Sans, .5f);
                        bool strip = Button(481, 490, 288, 60, "Break shield", true, "shield");
                        bool kill = Button(831, 490, 288, 60, "Remove piece", false, "sword", pierce);
                        if (Button(672, 593, 256, 54, "Cancel") || escape) Open(Dialog.None);
                        else if (strip || kill)
                        {
                            Open(Dialog.None);
                            CommitPlacement(pendingAnchor, kill);
                        }
                        break;
                    }
                case Dialog.Consent:
                    {
                        Sheet(730, 400, "Approve undo?");
                        string Player(int seat) => "player " + (seat + 1) + " (" + names[seat] + ")";
                        c.Text("Pass the device to " + Player(Game.Approver) + ".", 800, 423, 23, Gold, Bold, .5f);
                        c.Text("Undo the last move by " + Player(Game.LastActor) + "?", 800, 467, 21, Ivory, Sans, .5f);
                        c.Text("Approve to correct a mistake. The replay is final.", 800, 506, 18, Muted, Sans, .5f);
                        if (Button(524, 544, 260, 59, "Decline") || escape) Open(Dialog.None);
                        if (Button(805, 544, 267, 59, "Approve", true)) Undo(true);
                        break;
                    }
                case Dialog.Scout:
                    {
                        Sheet(685, 406, "Scout territory?");
                        c.Text("Spend your selected shape and this turn to see", 800, 417, 21, Ivory, Sans, .5f);
                        c.Text("the score and territory map. Scouting is final.", 800, 451, 21, Ivory, Sans, .5f);
                        if (Button(519, 542, 263, 58, "Cancel") || escape) Open(Dialog.None);
                        if (Button(802, 542, 276, 58, "Scout", true, "map") || input.Key == "Enter")
                        {
                            if (Game.Scout())
                            {
                                territory = true;
                                placedAt = c.Time;
                                ClearTactic();
                                notice = "";
                            }
                            Open(Dialog.None);
                        }
                        break;
                    }
                case Dialog.Pause:
                    Sheet(510, 488, "Match paused");
                    if (Button(615, 378, 370, 60, "Resume", true, "arrow") || escape) Open(Dialog.None);
                    if (Button(615, 463, 370, 55, "How to play", false, "book")) Help();
                    if (Button(615, 540, 370, 55, "New match")) Open(Dialog.Abandon);
                    c.Text("Esc to resume", 800, 650, 17, Muted, Sans, .5f);
                    break;
                case Dialog.Abandon:
                    Sheet(590, 345, "Leave this match?");
                    c.Text("The current board will be cleared.", 800, 454, 21, Muted, Sans, .5f);
                    if (Button(556, 520, 230, 57, "Keep playing") || escape) Open(Dialog.None);
                    if (Button(807, 520, 235, 57, "Leave match", true)) { Game = null; Open(Dialog.None); }
                    break;
                case Dialog.Pass:
                    Sheet(608, 356, "Pass this turn?");
                    c.Text("Your selected shape will leave the tray.", 800, 449, 21, Muted, Sans, .5f);
                    if (Button(547, 523, 239, 57, "Cancel") || escape) Open(Dialog.None);
                    if (Button(805, 523, 245, 57, "Pass turn", true) || input.Key == "Enter")
                    {
                        Game.Pass();
                        Open(Dialog.None);
                        Next();
                    }
                    break;
                case Dialog.Results:
                    {
                        var rank = Game.Ranking;
                        long best = Game.Map.Scores[rank[0]];
                        int winners = Game.Winners.Length;
                        string title = Game.PlagueWins ? "The Plague wins" : winners > 1 ? "Shared victory" : names[rank[0]] + " wins";
                        int h = 302 + 30 * rank.Length;
                        float y = 450 - h * .5f;
                        Sheet(768, h, title);
                        string summary = Game.Setup.PlagueEnabled
                            ? "Players   " + Game.Map.CombinedPoints + "     /     The Plague   " + Game.Map.PlaguePoints +
                                (Game.Map.Combined == Game.Map.PlagueScore ? "     /     Plague wins ties" : "")
                            : Game.Turn + " turns   /   " + Game.Filled + " tiles placed";
                        c.Text(summary, 800, y + 152, 21, Game.Setup.PlagueEnabled ? Silver : Muted, Bold, .5f);
                        int place = 0;
                        for (int i = 0; i < rank.Length; i++)
                        {
                            int seat = rank[i]; long score = Game.Map.Scores[seat];
                            if (i == 0 || Game.Map.Scores[rank[i - 1]] != score) place = i + 1;
                            float dy = y + 202 + i * 30;
                            c.Text(place.ToString(), 580, dy, 18, Muted, Bold, 1);
                            Gem(new Point(611, dy), 10, seat);
                            PlayerName(seat, 638, dy, 295, 19, Game.PlayersWin && score == best ? Gold : Ivory);
                            c.Text(Game.Map.Points(seat), 1036, dy, 19, Game.PlayersWin && score == best ? Gold : Ivory, Bold, 1);
                        }
                        if (Button(459, y + h - 83, 202, 52, "View board") || escape) Open(Dialog.None);
                        if (Button(676, y + h - 83, 205, 52, "New match")) { Game = null; Open(Dialog.None); }
                        if (Button(896, y + h - 83, 245, 52, "Rematch", true)) Start();
                        break;
                    }
            }
        }
    }
}
