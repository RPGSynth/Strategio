using System;
using System.Collections.Generic;
using System.Linq;
using static System.MathF;
using static Strategio.Canvas;

namespace Strategio
{
    public sealed partial class Table
    {
        const int PerPage = 9;
        bool territory, removing, fortifying, dragging, labels;
        readonly Dictionary<int, string> targetErrors = new Dictionary<int, string>();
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
            territory = removing = fortifying = false;
            placedAt = c.Time;
            notice = "";
            page = Math.Max(0, Game.Selected / PerPage);
            if (Game.Finished) Open(Dialog.Results);
            else if (Game.SingleFallback) Note("No whole shape fits. Your move covers one square.");
            else if (Game.LastActor == Game.Seat) Note(names[Game.Seat] + " starts the next round and plays again.");
            else if (Game.FinalRound) Note("Final round. Everyone places one last shape.");
        }

        void Undo(bool approved = false)
        {
            if (!Game.CanUndo) return;
            if (!approved) { Open(Dialog.Consent); return; }
            if (Game.Undo(Game.Approver))
            {
                Open(Dialog.None);
                Next();
                placedAt = -10;
                Note("Turn undone");
            }
        }
        void ToggleMap()
        {
            if (Game.Scouting) { Game.EndScout(); Next(); used = true; return; }
            if (!Game.Reveal)
            {
                if (Game.CanUseTactics) Open(Dialog.Scout);
                else Note("Final round. Scores appear after the last placement.");
                return;
            }
            territory = !territory;
            removing = fortifying = false;
            notice = "";
        }
        void Aim(bool shield)
        {
            if (!Game.CanUseTactics) { Note(Game.FinalRound ? "Final round. Place a shape." : "Tactics are for multiplayer."); return; }
            if (Game.TileCount(Game.Seat) == 0) { Note("Place your first piece before using this action."); return; }
            if (!shield && Game.SiegeLeft(Game.Seat) == 0) { Note("No sieges left."); return; }
            if (shield) { fortifying = !fortifying; removing = false; }
            else { removing = !removing; fortifying = false; }
            territory = false;
            notice = "";
        }
        void Select(int slot)
        {
            if (slot >= Game.Bag.Count || !Game.CanAct) return;
            Game.Select(slot);
            page = slot / PerPage;
            territory = false;
            notice = "";
        }
        void Play()
        {
            if (interactive)
            {
                string key = input.Key;
                if (key == "Escape")
                {
                    if (Game.Scouting) ToggleMap();
                    else if (territory || removing || fortifying) { territory = removing = fortifying = false; }
                    else Open(Dialog.Pause);
                }
                else if (key == "F1") Help();
                else if (key == "U" || key == "Undo") Undo();
                else if (key == "T" || key == "F8") ToggleMap();
                else if (key == "R") ResetView();
                else if (key == "N") labels = !labels;
                else if (Game.CanAct)
                {
                    if (!removing && !fortifying && !Game.SingleFallback && (key == "Q" || key == "E")) { Game.Rotate(key == "E"); SelectPage(); }
                    if (!removing && !fortifying && !Game.SingleFallback && key == "F") { Game.Flip(); SelectPage(); }
                    if (key == "X") Aim(false);
                    if (key == "G") Aim(true);
                    if (key == "P" && Game.CanPass) Open(Dialog.Pass);
                    if (key.Length == 1 && key[0] >= '1' && key[0] <= '9') Select(page * PerPage + key[0] - '1');
                }
                if (dialog != Dialog.None) interactive = false;
            }

            Board();
            Scoreboard();
            Tray();
        }

        void PlagueStatus()
        {
            bool hot = Hover(409, 15, 222, 46);
            c.Box(409, 15, 222, 46, 12, 0x0b111c);
            c.Box(409, 15, 222, 46, 12, hot ? Ivory : 0x64748a, 1, 1.4f);
            c.Obsidian(new Point(434, 38), new Point(15, 0), new Point(0, 15), 3);
            c.Text("The Plague", 461, 38, 18, Silver, Bold);
            c.Text(Game.Map.Plagued.ToString(), 615, 38, 21, Ivory, Bold, 1);
            if (Hit(hot)) { returnTo = Dialog.None; Open(Dialog.Outbreak); }
            string status = Game.LastGrowth == Plague.Growth.Seed ? "First seed" :
                Game.LastGrowth == Plague.Growth.Jump ? "Outbreak" : "Spread";
            if (Game.Reveal) status = "Players   " + Game.Map.Combined / Territory.Unit;
            else if (Game.SmallerNextDraw) status = "Smaller pieces likely";
            else if (Game.LastGrowth == Plague.Growth.Contained) status = "Contained";
            else if (Game.Turn == 0) status = "Dormant";
            else status += "   +" + Game.LastBlack.Count;
            c.Text(status, 1157, 39, 18, Game.Reveal ? Ivory : Silver, Bold, 1);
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
            if (Game.Setup.PlagueEnabled) PlagueStatus();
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

            bool active = Game.CanAct && !territory && !used && interactive && !dragging;
            var target = new Cell((int)Floor((mouse.X - left) / step) + startX, (int)Floor((mouse.Y - top) / step) + startY);
            bool inGrid = Visible(target.x, target.y);
            bool tactical = removing || fortifying;
            targetErrors.Clear();
            bool eligible = false;
            int aimed = active && tactical && inGrid ? Game.PieceId[target.x, target.y] : 0;
            string error = aimed > 0 ? Game.TargetError(target, fortifying) : null;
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
                    if (owner == Plague.Black)
                    {
                        bool recent = Game.LastBlack.Contains(new Cell(x, y));
                        float scale = recent ? 1 + .14f * Sin(PI * bounce) : 1;
                        c.Obsidian(p, half * scale, side * scale, x + 17 * y);
                        if (recent && !territory)
                            c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .11f, Silver,
                                .78f + .2f * Sin(c.Time * 2), Math.Clamp(step * .052f, 1, 3));
                    }
                    else if (territory)
                    {
                        int seat = Game.Map.Owner[x, y];
                        if (seat >= 0)
                        {
                            c.Box(p.X - step * .435f, p.Y - step * .435f, step * .87f, step * .87f, step * .09f, Colors[seat],
                                Game.Map.Occupied[x, y] ? 1 : .57f);
                            if (!Game.Map.Occupied[x, y]) c.Star(p, step * .29f, Ivory);
                        }
                        else if (Game.Map.SharedBy[x, y] != 0) Shared(p, step, Game.Map.SharedBy[x, y]);
                        else if (owner >= 0) Symbol(p, "x", step * .7f, Colors[owner]);
                    }
                    else if (owner >= 0)
                    {
                        float scale = id == last ? 1 + .16f * Sin(PI * bounce) : 1;
                        c.Jewel(p, half * scale, side * scale, Colors[owner], x + 17 * y);
                        if (inspect >= 0 && owner != inspect)
                            c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .09f, Ink, .79f);
                        if ((labels || inspect == owner) && step >= 16 && id != aimed)
                            Number(p, step * .34f, owner);
                        if (Game.Fortified(id) && id != aimed)
                        {
                            var badge = labels || inspect == owner ? p.Across(step * .26f).Down(-step * .26f) : p;
                            float radius = labels || inspect == owner ? step * .2f : step * .32f;
                            c.Dot(badge, radius, Ink, .88f);
                            Symbol(badge, "shield", radius * 1.6f, Gold);
                        }
                        if (tactical && id != aimed)
                        {
                            if (!targetErrors.TryGetValue(id, out var reason))
                            {
                                reason = Game.TargetError(new Cell(x, y), fortifying);
                                targetErrors[id] = reason;
                            }
                            if (reason == null)
                            {
                                eligible = true;
                                c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .09f, Pale, 1, 2.4f);
                            }
                            else c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .09f, Ink, .53f);
                        }
                        if (id == aimed)
                        {
                            c.Dot(p, step * .32f, Ink, .88f);
                            Symbol(p, error == null ? (fortifying ? "shield" : "sword") : "x", step * .46f, error == null ? Gold : Rose);
                        }
                    }
                }
            string hint = zoom > 0 ? "Middle-drag or arrows to pan    /    R to fit" : "Scroll to zoom    /    Q and E rotate    /    F flips";
            if (Game.SingleFallback) hint = "No shape fits. Place a single tile with any shape.";
            if (Game.FinalRound) hint = Game.SingleFallback ? "Final round. Place a single tile." : "Final round. Place your last shape.";
            if (Game.Finished) hint = "Match complete";
            if (removing) hint = "Siege   /   Choose an outlined target or select a larger shape.";
            if (fortifying) hint = "Fortify   /   Shield one of your pieces against a single siege.";
            if (tactical && !eligible && aimed == 0)
                hint = removing ? "No target in view. Try a larger shape or a touching rival." : "No unshielded friendly piece in view.";
            if (aimed > 0) hint = error ?? (fortifying ? "Click to shield this piece." : Game.Fortified(aimed) ? "Click to break this shield. The piece will stay." : "Click to remove this " + Game.SizeOf(aimed) + "-tile piece.");
            if (territory) hint = "Stars mark territory. Stripes show a split. Crosses score zero.";
            if (Game.Setup.PlagueEnabled && Over(409, 15, 222, 46)) hint = "Click for rules. Beat its total together. The Plague wins ties.";
            if (inGrid && Game.Board[target.x, target.y] == Plague.Black)
                hint = "Permanent Plague tile. It scores only for the Plague.";
            if (inspect >= 0) hint = names[inspect] + "   /   " + (Game.Reveal ? Game.Map.Points(inspect) + " points" : Game.TileCount(inspect) + " tiles") + "     ·     N to toggle player numbers";
            if (active && inGrid)
            {
                Pointer = true;
                var shape = Game.Footprint;
                var pivot = shape.Pivot;
                var anchor = new Cell(target.x - pivot.x, target.y - pivot.y);
                bool valid = Game.CanPlace(anchor);
                bool cut = tactical || input.RightClick;
                if (!cut)
                {
                    foreach (var offset in shape.Cells)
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
                    bool shield = fortifying && !input.RightClick;
                    bool blocked = cut && !shield && Game.Fortified(Game.PieceId[target.x, target.y]);
                    bool moved = cut ? (shield ? Game.Fortify(target) : Game.Siege(target)) : Game.Place(anchor);
                    if (moved)
                    {
                        SoundAt(cut ? 2 : 1);
                        Next();
                        interactive = false;
                        if (cut) Note(shield ? "Fortified. One siege will be blocked." : blocked ? "Shield broken. The piece survived." : "Siege successful.");
                    }
                    else Note(cut ? Game.TargetError(target, shield) : "The shape needs empty squares inside the board.");
                }
            }
            c.Text(c.Time < until && notice != "" ? notice : hint, cx, 856, 18, c.Time < until ? Pale : Muted, Sans, .5f);
        }

        void Shared(Point p, float size, int mask)
        {
            int n = 0;
            for (int i = 0; i < Game.Setup.Players; i++) if ((mask & (1 << i)) != 0) n++;
            float width = .86f * size / n;
            float left = p.X - .43f * size;
            for (int i = 0; i < Game.Setup.Players; i++) if ((mask & (1 << i)) != 0)
                {
                    c.Box(left, p.Y - .43f * size, width, .86f * size, 0, Colors[i]);
                    left += width;
                }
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
            string round = Game.Finished ? "FINISHED" : Game.Scouting ? "SCOUTING" : Game.FinalRound ? "FINAL ROUND" : "ROUND  " + Game.Round + "  /  " + Game.Setup.Deal;
            c.Text(round, x, 147, 17, Gold, Bold, 0, 2.4f);
            if (!Game.Finished)
            {
                int next = Game.Scouting ? Game.Turn : Game.Turn + 1;
                string label = next == Game.TotalTurns ? "Last turn" : "Next  " + names[Game.SeatAt(next)];
                float limit = w - c.Measure(round, 17, Bold, 2.4f) - 12;
                c.Text(label, x + w, 147, Min(16, 16 * limit / c.Measure(label, 16)), Muted, Sans, 1);
            }
            c.Line(new Point(x, 179), new Point(x + w, 179), 1.2f, Edge);
            if (Game.Finished) c.Text("Final scores", x, 222, 32, Ivory, Serif);
            else
            {
                int seat = Game.Scouting ? Game.LastActor : Game.Seat;
                Gem(new Point(x + 24, 233), 23, seat);
                PlayerName(seat, x + 66, 226, w - 66, 31, Ivory, Serif);
                string info = Game.Scouting ? "Review the map" : Game.FinalRound ? "Place a shape" : "Your turn  ·  " + Game.SiegeLeft(seat) + (Game.SiegeLeft(seat) == 1 ? " siege left" : " sieges left");
                c.Text(info, x + 66, 258, 17, Muted);
            }
            c.Text("PLAYERS", x, 309, 15, Muted, Bold, 0, 2);
            c.Text(Game.Reveal ? "POINTS" : "TILES", x + w, 309, 15, Muted, Bold, 1, 2);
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
                bool turn = seat == (Game.Scouting ? Game.LastActor : Game.Seat) && !Game.Finished;
                if (turn)
                {
                    c.Box(x - 10, y - pitch * .46f, w + 20, pitch * .92f, 7, Colors[seat], .165f);
                    c.Box(x - 10, y - pitch * .46f, w + 20, pitch * .92f, 7, Colors[seat], .64f, 1.5f);
                }
                Gem(new Point(x + 18, y), Min(14, pitch * .34f), seat);
                if (labels) Number(new Point(x + 18, y), Min(12, pitch * .34f), seat);
                PlayerName(seat, x + 46, y, w - 125, size, turn ? Ivory : 0xc2d1e4);
                string countText = Game.Reveal ? Game.Map.Points(seat) : Game.TileCount(seat).ToString();
                if (!Game.Reveal && Game.Protected(seat)) Symbol(new Point(x + w - 76, y), "shield", MathF.Min(22, pitch * .78f), Gold);
                c.Text(countText, x + w - 6, y, Min(size + 1, 1500 / Max(1, c.Measure(countText, 22, Bold))), Ivory, Bold, 1);
            }
            string mapButton = Game.Scouting ? "End scouting" : Game.Reveal ? (territory ? "Show pieces" : "Territory map") : "Scout territory";
            if (Button(x, 727, w, 56, mapButton, Game.Scouting, "map", Game.Reveal || Game.CanUseTactics)) ToggleMap();
            if (Button(x, 798, w, 56, "Request undo", false, "undo", Game.CanUndo)) Undo();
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
            if (Game.Scouting)
            {
                c.Text("Territory", x, 161, 39, Ivory, Serif);
                c.Text("Stars", x, 239, 22, Gold, Bold);
                c.Text("Enclosed empty squares", x, 274, 20, Ivory);
                c.Text("Stripes", x, 340, 22, Gold, Bold);
                c.Text("Shared between tied leaders", x, 375, 20, Ivory);
                c.Text("Crosses", x, 441, 22, Gold, Bold);
                c.Text("Trapped tiles worth zero", x, 476, 20, Ivory);
                c.Line(new Point(x, 535), new Point(x + w, 535), 1, Edge);
                if (Game.Setup.PlagueEnabled)
                {
                    c.Text("The Plague", x, 586, 22, Silver, Bold);
                    c.Text("Black squares stay neutral", x, 621, 20, Ivory);
                }
                c.Text("End scouting to hide the map", x, 708, 20, Muted);
                c.Text("and hand over the board.", x, 739, 20, Muted);
                return;
            }
            if (Game.Finished)
            {
                c.Text(Game.PlagueWins ? "The Plague wins" : "Match complete", x, 194, 34, Ivory, Serif);
                if (Button(x, 252, w, 60, "See results", true)) Open(Dialog.Results);
                if (Button(x, 334, w, 56, "New match")) { Game = null; Open(Dialog.None); }
                return;
            }
            c.Text(removing ? "Siege" : fortifying ? "Fortify" : "Your tray", x, 150, 37, removing || fortifying ? Gold : Ivory, Serif);
            int cost = Game.Hand.Cells.Length;
            string detail = removing || fortifying ? "Spend " + cost + (cost == 1 ? " tile" : " tiles") : Game.Bag.Count + " left";
            c.Text(detail, x + w, 154, 19, Muted, Bold, 1);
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
            if (Button(x, 617, 158, 55, "Rotate", false, "turn", !removing && !fortifying && !Game.SingleFallback)) { Game.Rotate(true); SelectPage(); }
            if (Button(x + 170, 617, 158, 55, "Flip", false, "flip", !removing && !fortifying && !Game.SingleFallback)) { Game.Flip(); SelectPage(); }
            c.Text("Q  /  E", x + 79, 698, 15, Muted, Bold, .5f, 1);
            c.Text("F", x + 249, 698, 15, Muted, Bold, .5f, 1);
            if (Game.FinalRound)
            {
                c.Line(new Point(x, 734), new Point(x + w, 734), 1, Edge);
                c.Star(new Point(x + w / 2, 769), 14, Gold);
                c.Text("Final round", x + w / 2, 805, 28, Pale, Serif, .5f);
                c.Text("Placement only", x + w / 2, 842, 18, Muted, Sans, .5f);
                return;
            }
            bool built = Game.TileCount(Game.Seat) > 0;
            if (Button(x, 727, 158, 56, removing ? "Cancel" : "Siege", false, removing ? "x" : "sword", built && Game.SiegeLeft(Game.Seat) > 0)) Aim(false);
            if (Button(x + 170, 727, 158, 56, fortifying ? "Cancel" : "Fortify", false, fortifying ? "x" : "shield", built)) Aim(true);
            if (Button(x, 798, w, 56, "Pass turn")) Open(Dialog.Pass);
        }

        void SelectPage()
        {
            page = Game.Selected / PerPage;
            territory = removing = fortifying = false;
        }
    }
}
