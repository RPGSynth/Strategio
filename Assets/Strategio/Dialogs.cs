using System;
using System.Linq;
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
                        c.Text("Each player takes one turn per round.", 800, 372, 21, Muted, Sans, .5f);
                        c.Text("Rounds", 562, 457, 22, Ivory, Bold);
                        Stepper(3, 827, 425, 210, Options.Validated().Deal, 1, MaxRounds);
                        c.Text((Options.Rounds == 0 ? "Automatic" : "Custom") + "   /   " + Options.Validated().Deal * Options.Players + " pieces in the tray", 800, 535, 19, Gold, Sans, .5f);
                        if (Button(561, 595, 220, 56, "Automatic")) Options.Rounds = 0;
                        if (Button(801, 595, 236, 56, "Done", true) || escape || input.Key == "Enter") Open(Dialog.None);
                        break;
                    }
                case Dialog.Help:
                    {
                        Sheet(888, 800, "How to play");
                        void Row(int index, string heading, string a, string b)
                        {
                            float y = 206 + index * 111;
                            Gem(new Point(430, y), 13, index % 4);
                            c.Text(heading, 468, y, 23, Gold, Bold);
                            c.Text(a, 468, y + 34, 19.5f, Ivory);
                            c.Text(b, 468, y + 62, 19.5f, Ivory);
                        }
                        Row(0, "Place a shape", "Pick a shape from the shared tray, then click an empty spot.",
                            "Rotate with Q or E and flip with F. An X marks a blocked move.");
                        Row(1, "Enclose territory", "Each exposed tile scores one point. Close a region off from",
                            "the board edge to score the empty squares inside it.");
                        Row(2, "Win the boundary", "The player with the most distinct border tiles takes the region.",
                            "Their own tiles count. Trapped rivals and tied regions score zero.");
                        Row(3, "Choose your move", "Instead of placing, right-click to remove a whole piece, or pass.",
                            "Each action spends your selected shape. U undoes the last turn.");
                        Row(4, "Finish ahead", "Use T to inspect territory. Scroll to zoom, drag with the middle",
                            "button to pan. Highest score wins when the tray or board runs out.");
                        if (Button(650, 763, 300, 55, "Got it", true) || escape || input.Key == "Enter" || input.Key == "F1") Open(returnTo);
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
                        int best = Game.Map.Scores[rank[0]];
                        int winners = rank.Count(i => Game.Map.Scores[i] == best);
                        string title = rank.Length == 1 ? "Solo complete" : winners > 1 ? "Shared victory" : names[rank[0]] + " wins";
                        int h = 302 + 30 * rank.Length;
                        float y = 450 - h * .5f;
                        Sheet(768, h, title);
                        c.Text(Game.Turn + " turns   /   " + Game.Filled + " tiles placed", 800, y + 152, 19, Muted, Sans, .5f);
                        int place = 0;
                        for (int i = 0; i < rank.Length; i++)
                        {
                            int seat = rank[i], score = Game.Map.Scores[seat];
                            if (i == 0 || Game.Map.Scores[rank[i - 1]] != score) place = i + 1;
                            float dy = y + 202 + i * 30;
                            c.Text(place.ToString(), 580, dy, 18, Muted, Bold, 1);
                            Gem(new Point(611, dy), 10, seat);
                            PlayerName(seat, 638, dy, 295, 19, score == best ? Gold : Ivory);
                            c.Text(score.ToString(), 1036, dy, 19, score == best ? Gold : Ivory, Bold, 1);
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
