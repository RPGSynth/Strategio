using System;
using System.Linq;
using static System.MathF;
using static Strategio.Canvas;

namespace Strategio
{
    public sealed partial class Table
    {
        const int PerPage = 9;
        bool territory, removing, dragging, labels;
        int page, zoom;
        float focusX, focusY, placedAt;
        string notice = "";
        float until;

        void Note(string s) { notice = s; until = c.Time + 2.25f; }
        void ResetView()
        {
            zoom = 0;
            focusX = Game.Setup.Width * .5f;
            focusY = Game.Setup.Height * .5f;
        }

        void Next()
        {
            territory = removing = false;
            placedAt = c.Time;
            notice = "";
            page = Math.Max(0, Game.Selected / PerPage);
            if (Game.Finished) Open(Dialog.Results);
            else if (!Game.HasMove) removing = true;
        }

        void Undo()
        {
            if (Game.Undo())
            {
                Open(Dialog.None);
                Next();
                placedAt = -10;
                Note("Turn undone");
            }
        }
        void ToggleMap()
        {
            territory = !territory;
            removing = false;
            notice = "";
        }
        void Select(int slot)
        {
            if (slot >= Game.Bag.Count || Game.Finished) return;
            Game.Select(slot);
            page = slot / PerPage;
            territory = removing = false;
            notice = "";
        }
        void Play()
        {
            if (interactive)
            {
                string key = input.Key;
                if (key == "Escape")
                {
                    if (territory || removing) { territory = removing = false; }
                    else Open(Dialog.Pause);
                }
                else if (key == "F1") Help();
                else if (key == "U" || key == "Undo") Undo();
                else if (key == "T" || key == "F8") ToggleMap();
                else if (key == "R") ResetView();
                else if (key == "N") labels = !labels;
                else if (!Game.Finished)
                {
                    if (key == "Q" || key == "E") { Game.Rotate(key == "E"); SelectPage(); }
                    if (key == "F") { Game.Flip(); SelectPage(); }
                    if (key == "X") { removing = !removing; territory = false; }
                    if (key == "P") Open(Dialog.Pass);
                    if (key.Length == 1 && key[0] >= '1' && key[0] <= '9') Select(page * PerPage + key[0] - '1');
                }
                if (dialog != Dialog.None) interactive = false;
            }

            Board();
            Scoreboard();
            Tray();
        }

        void Board()
        {
            const float cx = 788, cy = 443, space = 724;
            int w = Game.Setup.Width, h = Game.Setup.Height;
            int extent = Math.Max(w, h);
            int maxZoom = (int)Ceiling(Log(Max(1, extent / 5f)) / Log(1.33f));
            int Span(int level) => Math.Min(extent, Math.Max(5, (int)Round(extent / Pow(1.33f, level))));
            int span = Span(zoom);
            float step = space / span;
            bool area = Over(cx - space / 2, cy - space / 2, space, space);
            if (Small(cx - 119, 39, "minus", zoom > 0, false, 18)) zoom--;
            if (Small(cx + 119, 39, "plus", zoom < maxZoom, false, 18)) zoom++;
            if (Small(cx + 172, 39, "fit", true, false, 18)) ResetView();
            c.Text(w + " × " + h + "   /   " + (int)Round(100f * extent / span) + "%", cx, 39, 17, Muted, Bold, .5f);
            if (interactive && !used)
            {
                int change = area ? Math.Sign(input.Wheel) : 0;
                if (input.Key == "W" || input.Key == "Z" || input.Key == "Plus") change = 1;
                if (input.Key == "S" || input.Key == "Minus") change = -1;
                if (change != 0)
                {
                    zoom = Math.Clamp(zoom + change, 0, maxZoom);
                    if (area)
                    {
                        float delta = 1 / step - Span(zoom) / space;
                        focusX += (mouse.X - cx) * delta;
                        focusY += (mouse.Y - cy) * delta;
                    }
                }
                if (input.Key == "Left") focusX--;
                if (input.Key == "Right") focusX++;
                if (input.Key == "Up") focusY--;
                if (input.Key == "Down") focusY++;
                if (dragging && input.Middle)
                {
                    focusX += (previous.X - mouse.X) / step;
                    focusY += (previous.Y - mouse.Y) / step;
                }
                dragging = input.Middle && (area || dragging);
            }
            else dragging = false;

            span = Span(zoom);
            step = space / span;
            int cols = Math.Min(span, w), rows = Math.Min(span, h);
            focusX = Math.Clamp(focusX, cols * .5f, w - cols * .5f);
            focusY = Math.Clamp(focusY, rows * .5f, h - rows * .5f);
            int startX = (int)Round(focusX - cols * .5f), startY = (int)Round(focusY - rows * .5f);
            float wide = step * cols, tall = step * rows;
            float left = cx - wide / 2, top = cy - tall / 2;
            Point Center(int x, int y) => new Point(left + (x - startX + .5f) * step, top + (y - startY + .5f) * step);
            bool Visible(int x, int y) => x >= startX && y >= startY && x < startX + cols && y < startY + rows;
            void Base(float pad, float drop, int color, float rad) =>
                c.Box(left - pad, top - pad + drop, wide + 2 * pad, tall + 2 * pad, rad, color);
            c.Shade(new Point(cx, cy + 18), new Point(wide * .5f + 12, 0), new Point(0, tall * .5f + 12), .12f, .84f);
            Base(16, 8, 0x513717, 14);
            Base(16, 5, 0xa57442, 14);
            Base(16, 1, Gold, 14);
            Base(14, 1, 0x18283c, 12);
            Base(5, 0, 0x967951, 5);
            Base(4, 0, 0x060f1b, 4);
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2) c.Star(new Point(cx + (wide / 2 + 8) * i, cy + (tall / 2 + 8) * j), 6, Pale);
            if (cols < w) c.Box(left + wide * startX / w, top + tall + 8, wide * cols / w, 3, 1.5f, Gold);
            if (rows < h) c.Box(left + wide + 8, top + tall * startY / h, 3, tall * rows / h, 1.5f, Gold);

            bool active = !Game.Finished && !territory && !used && interactive && !dragging;
            var target = new Cell((int)Floor((mouse.X - left) / step) + startX, (int)Floor((mouse.Y - top) / step) + startY);
            bool inGrid = Visible(target.x, target.y);
            int delete = active && removing && inGrid ? Game.PieceId[target.x, target.y] : 0;
            var half = new Point(step * .473f, 0);
            var side = new Point(0, half.X);
            float bounce = Math.Clamp((c.Time - placedAt) * 5, 0, 1);
            int last = Game.LastPlaced;
            int inspect = -1;
            float pitch = Min(66, 376f / Game.Setup.Players);
            if (Over(38, 330, 322, pitch * Game.Setup.Players))
                inspect = (int)((mouse.Y - 330) / pitch);
            for (int y = startY; y < startY + rows; y++)
                for (int x = startX; x < startX + cols; x++)
                {
                    var p = Center(x, y);
                    int owner = Game.Board[x, y], id = Game.PieceId[x, y];
                    int shade = (x + y) % 2 == 0 ? 0x314960 : 0x344c64;
                    c.Well(p, half, side, territory ? 0x172b42 : shade, x * 31 + y);
                    if (territory)
                    {
                        int seat = Game.Map.Owner[x, y];
                        if (seat >= 0)
                        {
                            c.Box(p.X - step * .435f, p.Y - step * .435f, step * .87f, step * .87f, step * .09f, Colors[seat],
                                Game.Map.Occupied[x, y] ? 1 : .57f);
                            if (!Game.Map.Occupied[x, y]) c.Star(p, step * .29f, Ivory);
                        }
                        else if (owner >= 0) Symbol(p, "x", step * .7f, Colors[owner]);
                    }
                    else if (owner >= 0)
                    {
                        float scale = id == last ? 1 + .16f * Sin(PI * bounce) : 1;
                        c.Jewel(p, half * scale, side * scale, Colors[owner], x + 17 * y);
                        if (inspect >= 0 && owner != inspect)
                            c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .09f, Ink, .79f);
                        if ((labels || inspect == owner) && step >= 16 && id != delete)
                            Number(p, step * .34f, owner);
                        if (id == delete)
                        {
                            c.Dot(p, step * .32f, Ink, .85f);
                            Symbol(p, "x", step * .48f, Ivory);
                        }
                    }
                }
            string hint = zoom > 0 ? "Middle-drag or arrows to pan    /    R to fit" : "Scroll to zoom    /    Right-click a piece to remove it";
            if (Game.Finished) hint = "Match complete";
            if (removing) hint = Game.HasMove ? "Choose a piece to remove    /    Esc to cancel" : "No shape fits. Remove a piece or pass.";
            if (territory) hint = "Starred cells score territory. Crossed pieces score zero.";
            if (inspect >= 0) hint = names[inspect] + "   /   " + Game.Map.Scores[inspect] + " points     ·     N to toggle player numbers";
            if (active && inGrid)
            {
                Pointer = true;
                var pivot = Game.Hand.Pivot;
                var anchor = new Cell(target.x - pivot.x, target.y - pivot.y);
                bool valid = Game.CanPlace(anchor);
                bool cut = removing || input.RightClick;
                if (!cut)
                {
                    foreach (var offset in Game.Hand.Cells)
                    {
                        var q = anchor + offset;
                        if (!Visible(q.x, q.y)) continue;
                        var p = Center(q.x, q.y);
                        c.Jewel(p, half, side, valid ? Colors[Game.Seat] : 0xf94651, 17, 0, .68f);
                        c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .09f, valid ? Ivory : Rose, 1, 2);
                        if (!valid) Symbol(p, "x", step * .54f, Ivory);
                    }
                }
                if (input.Click || input.RightClick)
                {
                    used = true;
                    if (cut ? Game.Remove(target) : Game.Place(anchor))
                    {
                        SoundAt(cut ? 2 : 1);
                        Next();
                        interactive = false;
                    }
                    else Note(cut ? "Choose an occupied square." : "The shape needs empty squares inside the board.");
                }
            }
            c.Text(c.Time < until && notice != "" ? notice : hint, cx, 856, 18, c.Time < until ? Pale : Muted, Sans, .5f);
        }

        void PlayerName(int seat, float x, float y, float max, float size, int color = Ivory, int face = Bold)
        {
            var name = names[seat];
            c.Text(name, x, y, Min(size, size * max / Max(1, c.Measure(name, size, face))), color, face);
        }

        void Number(Point p, float radius, int seat)
        {
            c.Dot(p, radius, 0x07121e, .72f);
            c.Text((seat + 1).ToString(), p.X, p.Y, radius * 1.12f, Ivory, Bold, .5f);
        }

        void Scoreboard()
        {
            const float x = 48, w = 302;
            c.Text("Strategio", x, 65, 57, Ivory, Serif, 0, -1);
            c.Star(new Point(x + 247, 60), 10, Gold);
            c.Text("ROUND  " + Game.Round + "  /  " + Game.Setup.Deal, x, 147, 17, Gold, Bold, 0, 2.4f);
            c.Line(new Point(x, 179), new Point(x + w, 179), 1.2f, Edge);
            if (Game.Finished) c.Text("Final scores", x, 222, 32, Ivory, Serif);
            else
            {
                Gem(new Point(x + 24, 233), 23, Game.Seat);
                PlayerName(Game.Seat, x + 66, 226, w - 66, 31, Ivory, Serif);
                c.Text("Your turn", x + 66, 258, 17, Muted);
            }
            c.Text("PLAYERS", x, 309, 15, Muted, Bold, 0, 2);
            c.Text("POINTS", x + w, 309, 15, Muted, Bold, 1, 2);
            bool toggle = Hover(x + 93, 292, 41, 33);
            if (Hit(toggle)) labels = !labels;
            c.Box(x + 98, 296, 29, 25, 6, toggle || labels ? Gold : Edge, 1, 1.3f);
            c.Text("#", x + 112.5f, 309, 17, toggle || labels ? Gold : Muted, Bold, .5f);
            int count = Game.Setup.Players;
            float pitch = Min(66, 376f / count);
            float size = Min(22, pitch * .68f);
            for (int seat = 0; seat < count; seat++)
            {
                float y = 330 + pitch * (seat + .5f);
                bool turn = seat == Game.Seat && !Game.Finished;
                if (turn)
                {
                    c.Box(x - 10, y - pitch * .46f, w + 20, pitch * .92f, 7, Colors[seat], .165f);
                    c.Box(x - 10, y - pitch * .46f, w + 20, pitch * .92f, 7, Colors[seat], .64f, 1.5f);
                }
                Gem(new Point(x + 18, y), Min(14, pitch * .34f), seat);
                if (labels) Number(new Point(x + 18, y), Min(12, pitch * .34f), seat);
                PlayerName(seat, x + 46, y, w - 125, size, turn ? Ivory : 0xc2d1e4);
                c.Text(Game.Map.Scores[seat].ToString(), x + w - 6, y, size + 1, Ivory, Bold, 1);
            }
            if (Button(x, 727, w, 56, territory ? "Show pieces" : "Territory map", false, "map")) ToggleMap();
            if (Button(x, 798, w, 56, "Undo", false, "undo", Game.CanUndo)) Undo();
        }

        void DrawShape(Shape shape, Point p, int seat, float maximum)
        {
            float step = Min(25, maximum / Math.Max(shape.Width, shape.Height));
            foreach (var off in shape.Cells)
            {
                var center = p + new Point((off.x - (shape.Width - 1) * .5f) * step, (off.y - (shape.Height - 1) * .5f) * step);
                c.Jewel(center, new Point(step * .48f, 0), new Point(0, step * .48f), Colors[seat], off.x * 7 + off.y);
            }
        }
        void Tray()
        {
            const float x = 1220, w = 328;
            TopControls();
            if (Small(1364, 62, "pause")) Open(Dialog.Pause);
            if (Small(1424, 62, "book")) Help();
            if (Game.Finished)
            {
                c.Text("Match complete", x, 194, 34, Ivory, Serif);
                if (Button(x, 252, w, 60, "See results", true)) Open(Dialog.Results);
                if (Button(x, 334, w, 56, "New match")) { Game = null; Open(Dialog.None); }
                return;
            }
            c.Text("Piece tray", x, 150, 37, Ivory, Serif);
            c.Text(Game.Bag.Count + " left", x + w, 154, 19, Muted, Bold, 1);
            int pages = (Game.Bag.Count + PerPage - 1) / PerPage;
            if (Over(x, 189, w, 388) && input.Wheel != 0) page = Math.Clamp(page - Math.Sign(input.Wheel), 0, pages - 1);
            if (interactive && input.Key == "PageDown") page = Math.Min(pages - 1, page + 1);
            if (interactive && input.Key == "PageUp") page = Math.Max(0, page - 1);
            for (int i = 0; i < PerPage; i++)
            {
                int index = page * PerPage + i;
                int col = i % 3, row = i / 3;
                float px = x + 112 * col, py = 193 + 112 * row;
                bool selected = index == Game.Selected;
                bool occupied = index < Game.Bag.Count;
                bool hot = occupied && Hover(px, py, 104, 104);
                c.Box(px, py, 104, 104, 12, selected ? 0x27405a : hot ? 0x213a54 : Field, occupied ? 1 : .46f);
                c.Box(px, py, 104, 104, 12, selected ? Gold : hot ? Pale : Edge, occupied ? 1 : .48f, selected ? 2.6f : 1.2f);
                if (occupied)
                {
                    DrawShape(selected ? Game.Hand : Game.Bag[index], new Point(px + 52, py + 52), Game.Seat, 79);
                    if (Hit(hot)) Select(index);
                }
            }
            if (Small(x + 22, 563, "left", page > 0, false, 20)) page--;
            if (Small(x + w - 22, 563, "right", page < pages - 1, false, 20)) page++;
            bool back = Hover(x + 50, 539, w - 100, 48);
            c.Text("Page " + (page + 1) + " of " + pages, x + w / 2, 563, 18, back ? Gold : Muted, Bold, .5f);
            if (Hit(back)) page = Game.Selected / PerPage;
            if (Button(x, 617, 158, 55, "Rotate", false, "turn")) { Game.Rotate(true); SelectPage(); }
            if (Button(x + 170, 617, 158, 55, "Flip", false, "flip")) { Game.Flip(); SelectPage(); }
            c.Text("Q  /  E", x + 79, 698, 15, Muted, Bold, .5f, 1);
            c.Text("F", x + 249, 698, 15, Muted, Bold, .5f, 1);
            if (Button(x, 727, w, 56, removing ? "Cancel removal" : "Remove a piece", false, "x"))
            {
                removing = !removing;
                territory = false;
            }
            if (Button(x, 798, w, 56, "Pass turn")) Open(Dialog.Pass);
        }

        void SelectPage()
        {
            page = Game.Selected / PerPage;
            territory = removing = false;
        }
    }
}
