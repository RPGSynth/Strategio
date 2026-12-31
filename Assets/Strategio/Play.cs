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
        const string FinalHint = "Final round. Place a shape to end your turn.";
        string OpeningHint => Game.Setup.PlagueEnabled ? "Round 1. You can attack only the Plague." :
            "Round 1. Rivals are safe from attack.";
        bool territory, removing, fortifying, dragging, labels;
        Cell? marked;
        // A preview is purely visual. Keep the match and its next draw untouched
        // until the player explicitly commits the selected action.
        Cell? pendingAnchor;
        bool? pendingPierce;
        bool Reviewing => pendingAnchor.HasValue;
        bool ShieldAttack => Game.CanUseTactics && removing && marked.HasValue && Game.Fortified(Game.PieceId[marked.Value.x, marked.Value.y]);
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

        void ClearTactic()
        {
            pendingAnchor = null;
            pendingPierce = null;
            removing = fortifying = false;
            marked = null;
        }

        void Next()
        {
            GuardTransition();
            territory = false;
            ClearTactic();
            placedAt = c.Time;
            notice = "";
            page = Math.Max(0, Game.Selected / PerPage);
            if (Game.Finished) Open(Dialog.Results);
            else if (Game.Turn != Game.LastActionTurn)
            {
                var skipped = Game.LastSkipped;
                Note((skipped.Count == 1 ? names[skipped[0]] + " skipped a turn." :
                    skipped.Count + " turns skipped.") + "   " + names[Game.Seat] + " plays.");
            }
            else if (Game.SingleFallback) Note("No whole shape fits. Your move covers one square.");
            else if (Game.LastActor == Game.Seat) Note(names[Game.Seat] + " starts the next round and plays again.");
            else if (Game.FinalRound) Note(FinalHint);
        }
        void CancelPreview()
        {
            GuardTransition();
            pendingAnchor = null;
            pendingPierce = null;
            notice = "";
            used = true;
        }

        void CommitPlacement()
        {
            if (!Reviewing || (ShieldAttack && !pendingPierce.HasValue)) return;
            var anchor = pendingAnchor.Value;
            bool pierce = pendingPierce == true;
            bool shield = fortifying, attack = removing;
            bool breaking = ShieldAttack && !pierce;
            bool moved = shield ? Game.Fortify(marked.Value, anchor) :
                attack ? Game.Siege(marked.Value, anchor, pierce) : Game.Place(anchor);
            if (!moved)
            {
                CancelPreview();
                Note("Choose another placement.");
                return;
            }
            SoundAt(attack || shield ? 2 : 1);
            Next();
            interactive = false;
            if ((shield || attack) && Game.Turn == Game.LastActionTurn)
                Note(Game.LastShieldBreaks.Count > 0 ? "The Plague broke a shield. The tile stays in place." :
                    shield ? "Shield added. Your supporting shape was spent." :
                    breaking ? "Shield broken. The piece stays on the board." : "Siege successful.");
        }

        void ToggleMap()
        {
            if (Game.Scouting) { Game.EndScout(); Next(); used = true; return; }
            if (!Game.Reveal)
            {
                if (Game.CanScout) Open(Dialog.Scout);
                else Note("Final round. Scores appear after the last placement.");
                return;
            }
            territory = !territory;
            ClearTactic();
            notice = "";
        }
        bool CanAim(bool shield) => Game.CanUseTactics && (Game.Map.Plagued > 0 ||
            (shield ? Game.TileCount(Game.Seat) > 0 : Game.CanAttackPlayers && Game.Filled > Game.TileCount(Game.Seat)));
        void Aim(bool shield)
        {
            if (!Game.CanUseTactics) { Note(FinalHint); return; }
            if (!CanAim(shield))
            {
                Note(!shield && !Game.CanAttackPlayers ? OpeningHint : "No target available.");
                return;
            }
            marked = null;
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
            if (marked.HasValue && Game.TargetError(marked.Value, fortifying) != null)
            {
                marked = null;
                Note("Select a target for this shape.");
            }
        }
        void Play()
        {
            if (interactive)
            {
                string key = input.Key;
                if (key == "Escape")
                {
                    if (Reviewing) CancelPreview();
                    else if (Game.Scouting) ToggleMap();
                    else if (marked.HasValue) { marked = null; notice = ""; }
                    else if (territory || removing || fortifying) { territory = false; ClearTactic(); }
                    else Open(Dialog.Pause);
                }
                else if (key == "F1") Help();
                else if (!Reviewing && (key == "T" || key == "F8")) ToggleMap();
                else if (key == "R") ResetView();
                else if (key == "N") labels = !labels;
                else if (Game.CanAct && !Reviewing)
                {
                    if (!Game.SingleFallback && (key == "Q" || key == "E")) { Game.Rotate(key == "E"); SelectPage(); }
                    if (!Game.SingleFallback && key == "F") { Game.Flip(); SelectPage(); }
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

        void PlagueStatus(int growth, int conversions, int breaks)
        {
            bool hot = Hover(409, 15, 222, 46);
            c.Box(409, 15, 222, 46, 12, 0x0b111c);
            c.Box(409, 15, 222, 46, 12, hot ? Ivory : 0x64748a, 1, 1.4f);
            c.Obsidian(new Point(434, 38), new Point(15, 0), new Point(0, 15), 3);
            c.Text("The Plague", 458, 38, 18, Silver, Bold);
            string points = Game.Map.PlaguePoints;
            c.Text(points, 618, 38, Min(21, 21 * 62 / c.Measure(points, 21, Bold)), Ivory, Bold, 1);
            if (Hit(hot)) { returnTo = Dialog.None; Open(Dialog.Outbreak); }
            string status;
            if (Game.Reveal) status = "Top player   " + Game.Map.TopPoints;
            else if (breaks > 0) status = growth == 0 ? "Shield broken" :
                "+" + growth + " / " + breaks + (breaks == 1 ? " shield lost" : " shields lost");
            else if (conversions > 0) status = conversions == growth ? "Converted   +" + conversions :
                "+" + growth + " / " + conversions + " converted";
            else if (Game.Turn != Game.LastActionTurn && growth > 0) status = "Total growth   +" + growth;
            else if (Game.LastGrowth == Plague.Growth.Seed)
                status = (Game.Turn == 0 ? "Opening   +" : "Return   +") + growth;
            else if (Game.LastGrowth == Plague.Growth.None) status = "";
            else status = "Spread   +" + growth;
            c.Text(status, 1157, 39, 18, Game.Reveal ? Ivory : conversions + breaks > 0 ? Gold : Silver, Bold, 1);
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
            var lastBlack = Game.LastBlack;
            var conversions = Game.LastConversions;
            var shieldBreaks = Game.LastShieldBreaks;
            if (Game.Setup.PlagueEnabled) PlagueStatus(lastBlack.Count, conversions.Count, shieldBreaks.Count);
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
            int hovered = active && inGrid ? Game.PieceId[target.x, target.y] : 0;
            int aimed = marked.HasValue ? Game.PieceId[marked.Value.x, marked.Value.y] : tactical ? hovered : 0;
            string error = aimed != 0 ? Game.TargetError(marked ?? target, fortifying) : null;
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
                        var cell = new Cell(x, y);
                        bool recent = lastBlack.Contains(cell);
                        float scale = recent ? 1 + .14f * Sin(PI * bounce) : 1;
                        c.Obsidian(p, half * scale, side * scale, x + 17 * y);
                        if (recent && !territory)
                            c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .11f,
                                conversions.Contains(cell) ? Gold : Silver,
                                .78f + .2f * Sin(c.Time * 2), Math.Clamp(step * .052f, 1, 3));
                    }
                    else if (territory)
                    {
                        int seat = Game.Map.Owner[x, y];
                        if (seat >= 0 || seat == Plague.Black)
                        {
                            bool black = seat == Plague.Black;
                            c.Box(p.X - step * .435f, p.Y - step * .435f, step * .87f, step * .87f, step * .09f,
                                black ? 0x020406 : Colors[seat], black || Game.Map.Occupied[x, y] ? 1 : .57f);
                            if (!Game.Map.Occupied[x, y]) c.Star(p, step * .29f, Ivory);
                        }
                        else if (Game.Map.SharedBy[x, y] != 0) Shared(p, step, Game.Map.SharedBy[x, y]);
                        else if (owner >= 0) Symbol(p, "x", step * .7f, Colors[owner]);
                    }
                    else if (owner >= 0)
                    {
                        float scale = id == last ? 1 + .16f * Sin(PI * bounce) : 1;
                        c.Jewel(p, half * scale, side * scale, Colors[owner], x + 17 * y);
                        if (shieldBreaks.Contains(new Cell(x, y)) || Game.PendingBreach?.Equals(new Cell(x, y)) == true)
                            c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .11f,
                                Gold, .92f, Math.Clamp(step * .052f, 1, 3));
                        if (inspect >= 0 && owner != inspect)
                            c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .09f, Ink, .79f);
                        if ((labels || inspect == owner) && step >= 16 && id != aimed)
                            Number(p, step * .34f, owner);
                    }
                    if (id != 0 && !territory)
                    {
                        if (Game.Fortified(id))
                        {
                            bool corner = id == aimed || (owner >= 0 && (labels || inspect == owner));
                            var badge = corner ? p.Across(step * .27f).Down(-step * .27f) : p;
                            float radius = corner ? step * .2f : step * .32f;
                            c.Dot(badge, radius, Ink, .88f);
                            Symbol(badge, "shield", radius * 1.6f, Gold);
                        }
                        if (tactical && !marked.HasValue && id != aimed)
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
                            c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .09f, error == null ? Gold : Rose, 1, 2.4f);
                            c.Dot(p, step * .32f, Ink, .88f);
                            Symbol(p, error == null ? (fortifying ? "shield" : "sword") : "x", step * .46f, error == null ? Gold : Rose);
                        }
                    }
                }
            string hint = zoom > 0 ? "Middle-drag or arrows to pan    /    R to fit" : "Scroll to zoom    /    Q and E rotate    /    F flips";
            if (Game.CanUseTactics && !Game.CanAttackPlayers && zoom == 0) hint = OpeningHint;
            if (Game.FinalRound) hint = FinalHint;
            if (Game.SingleFallback) hint = "No shape fits. Place a single tile with any shape.";
            if (Game.Finished) hint = "Match complete";
            if (removing) hint = Game.CanAttackPlayers ? "Siege   /   Pick an outlined target, then place your shape beside it." :
                "Siege   /   Choose a black piece. Rivals are safe in round 1.";
            if (fortifying) hint = Game.Setup.PlagueEnabled ? "Fortify   /   Choose your own piece or a black piece." :
                "Fortify   /   Choose one of your pieces.";
            if (tactical && !eligible && aimed == 0)
                hint = removing ? "No target in view. Try a larger shape." : "No piece in view can take a shield.";
            if (aimed != 0)
                hint = error ?? (marked.HasValue ? "Place your shape next to the target. Esc to choose again." :
                    fortifying ? "Click to select this piece for a shield." : Game.Fortified(aimed) ?
                    "Shielded target. Place beside it to choose how to attack." :
                    "Click to target this " + Game.SizeOf(aimed) + "-tile piece.");
            if (territory) hint = "Stars mark territory. Stripes show a split. Crosses score zero.";
            if (Game.Setup.PlagueEnabled && Over(409, 15, 222, 46)) hint = "The Plague wins if it ties or beats the top player. Click for rules.";
            if (Game.CanUseTactics && !tactical && !territory && active && hovered != 0)
            {
                if (Game.Fortified(hovered)) hint = Game.Board[target.x, target.y] == Game.Seat ?
                    "A shield stops one ordinary attack or Plague conversion." : "Shielded piece. Right-click to prepare an attack.";
                else if (Game.Board[target.x, target.y] == Plague.Black)
                    hint = "Plague piece. Right-click to attack or press G to shield it.";
            }
            if (inspect >= 0) hint = names[inspect] + "   /   " + (Game.Reveal ? Game.Map.Points(inspect) + " points" : Game.TileCount(inspect) + " tiles") + "     ·     N to toggle player numbers";
            void DrawPreview(Cell origin, bool valid, bool pinned)
            {
                foreach (var offset in Game.Footprint.Cells)
                {
                    var q = origin + offset;
                    if (!Visible(q.x, q.y)) continue;
                    var p = Center(q.x, q.y);
                    c.Jewel(p, half, side, valid ? Colors[Game.Seat] : 0xf94651, 17, 0,
                        fortifying && valid ? .26f : pinned ? .88f : .68f);
                    c.Box(p.X - half.X, p.Y - half.X, 2 * half.X, 2 * half.X, step * .09f,
                        valid ? fortifying ? Gold : Ivory : Rose, 1, pinned ? Math.Clamp(step * .08f, 1.5f, 3) : 2);
                    if (!valid) Symbol(p, "x", step * .54f, Ivory);
                }
            }
            bool inspectingGrowth = false;
            if (active && inGrid && (!Reviewing || input.Click))
            {
                Pointer = true;
                var shape = Game.Footprint;
                var pivot = shape.Pivot;
                var anchor = new Cell(target.x - pivot.x, target.y - pivot.y);
                bool picking = !Reviewing && (input.RightClick || (tactical && (!marked.HasValue || hovered != 0)));
                if (input.RightClick && !Game.CanUseTactics)
                {
                    used = true;
                    Note(FinalHint);
                }
                else if (picking)
                {
                    if (input.Click || input.RightClick)
                    {
                        used = true;
                        bool shield = fortifying && !input.RightClick;
                        string reason = Game.TargetError(target, shield);
                        if (reason != null) Note(reason);
                        else
                        {
                            marked = target;
                            removing = !shield;
                            fortifying = shield;
                            notice = "";
                            SoundAt(0);
                        }
                    }
                }
                else if (!tactical && !input.Click && (conversions.Contains(target) || shieldBreaks.Contains(target) ||
                    Game.PendingBreach?.Equals(target) == true))
                {
                    inspectingGrowth = true;
                    hint = conversions.Contains(target) ? "The Plague took this tile because all its edges were blocked." :
                        "The Plague broke this shield. Open a black edge to save the tile.";
                }
                else
                {
                    string placementError = marked.HasValue ? Game.TacticError(anchor, marked.Value, fortifying) :
                        Game.CanPlace(anchor) ? null : "The shape needs empty squares inside the board.";
                    bool valid = placementError == null;
                    hint = placementError ?? (fortifying ? "Click to preview your sacrifice and shield." :
                        removing ? "Click to preview this attack." : "Click to preview this placement.");
                    if (input.Click)
                    {
                        used = true;
                        if (!valid)
                        {
                            if (Reviewing) CancelPreview();
                            Note(placementError);
                        }
                        else
                        {
                            pendingAnchor = anchor;
                            pendingPierce = null;
                            notice = "";
                            SoundAt(0);
                        }
                    }
                    if (!Reviewing) DrawPreview(anchor, valid, false);
                }
            }
            if (!Reviewing && !tactical && !inspectingGrowth && Game.CanUseTactics && !Game.CanAttackPlayers &&
                hovered > 0 && Game.Board[target.x, target.y] != Game.Seat)
                hint = OpeningHint;
            if (Reviewing)
            {
                DrawPreview(pendingAnchor.Value, true, true);
                if (active && inGrid) Pointer = true;
                hint = "Click another square to move the preview. Esc returns to your tray.";
                if (removing && aimed < 0 && Game.SizeOf(aimed) == Game.Map.Plagued &&
                    (!ShieldAttack || pendingPierce == true))
                    hint = "Last black piece. Removing it lets the Plague return anywhere.";
            }
            bool showingNotice = !inspectingGrowth && c.Time < until && notice != "";
            c.Text(showingNotice ? notice : hint, cx, 856, 18, showingNotice ? Pale : Muted, Sans, .5f);
        }

        void Shared(Point p, float size, int mask)
        {
            int n = 0;
            for (int i = 0; i <= Game.Setup.Players; i++) if ((mask & (1 << i)) != 0) n++;
            float width = .86f * size / n;
            float left = p.X - .43f * size;
            for (int i = 0; i <= Game.Setup.Players; i++) if ((mask & (1 << i)) != 0)
                {
                    c.Box(left, p.Y - .43f * size, width, .86f * size, 0, i == Game.Setup.Players ? 0x020406 : Colors[i]);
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
            if (!Game.Finished && !(Reviewing && ShieldAttack && !pendingPierce.HasValue))
            {
                int next = Game.Scouting ? Game.Turn : Game.Turn + 1;
                // A seat may appear twice across a change of round. Consume
                // the correct number of pending skips when previewing play.
                Span<int> skipped = stackalloc int[Rules.MaxSeats];
                skipped.Clear();
                while (next < Game.TotalTurns)
                {
                    int upcoming = Game.SeatAt(next);
                    int owed = Game.SkipCount(upcoming);
                    if (Reviewing && marked.HasValue && upcoming == Game.Seat)
                        owed += Game.TacticSkipCost(marked.Value, pendingPierce == true);
                    if (skipped[upcoming] >= owed) break;
                    skipped[upcoming]++;
                    next++;
                }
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
                string info = Game.Scouting ? "Review the map" : Reviewing ? "Review your move" : marked.HasValue ? "Place beside the target" :
                    removing || fortifying ? "Choose a target" : "Your turn";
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
                int skips = Game.Finished ? 0 : Game.SkipCount(seat);
                PlayerName(seat, x + 46, y, w - (skips > 0 ? 205 : 139), size, turn ? Ivory : 0xc2d1e4);
                if (skips > 0) c.Text(skips == 1 ? "SKIP" : "SKIP ×" + skips, x + w - 96, y, 14, Gold, Bold, 1);
                string countText = Game.Reveal ? Game.Map.Points(seat) : Game.TileCount(seat).ToString();
                c.Text(countText, x + w - 6, y, Min(size + 1, 1500 / Max(1, c.Measure(countText, 22, Bold))), Ivory, Bold, 1);
            }
            string mapButton = Game.Scouting ? "End scouting" : Game.Reveal ? (territory ? "Show pieces" : "Territory map") : "Scout territory";
            if (Button(x, 727, w, 56, mapButton, Game.Scouting, "map", !Reviewing && (Game.Reveal || Game.CanScout))) ToggleMap();
            if (!Game.Reveal)
            {
                c.Text(Reviewing ? "Enter to confirm   /   Esc to cancel" : "Click a square to preview.", x, 817, 17, Reviewing ? Pale : Muted);
                c.Text("Confirmed moves are final.", x, 844, 17, Muted);
            }
        }

        void DrawShape(Shape shape, Point p, int seat, float maximum, float limit = 25)
        {
            float step = Min(limit, maximum / Math.Max(shape.Width, shape.Height));
            foreach (var off in shape.Cells)
            {
                var center = p + new Point((off.x - (shape.Width - 1) * .5f) * step, (off.y - (shape.Height - 1) * .5f) * step);
                c.Jewel(center, new Point(step * .48f, 0), new Point(0, step * .48f), Colors[seat], off.x * 7 + off.y);
            }
        }
        void ReviewPlacement(float x, float w)
        {
            float mid = x + w / 2;
            var shape = Game.Footprint;
            var pivot = pendingAnchor.Value + shape.Pivot;
            int tiles = shape.Cells.Length;
            bool choice = ShieldAttack;
            string title = fortifying ? "Fortify" : removing ? "Siege" : "Build";
            string tileCount = tiles == 1 ? "1 tile" : tiles + " tiles";
            c.Text("MOVE PREVIEW", x, 139, 16, Gold, Bold, 0, 2.2f);
            c.Text(title, x, 183, 41, Ivory, Serif);
            c.Text(Game.SingleFallback ? "Spend " + Game.Hand.Cells.Length + " tiles" : tileCount, x + w, 185, 19, Silver, Bold, 1);
            c.Box(x, 227, w, 188, 16, Field);
            c.Box(x, 227, w, 188, 16, Edge, 1, 1.4f);
            DrawShape(Game.Hand, new Point(mid, 301), Game.Seat, 122, 49);
            c.Text("Column " + (pivot.x + 1) + "     /     Row " + (pivot.y + 1), mid, 385, 18, Silver, Sans, .5f);

            if (marked.HasValue)
            {
                var cell = marked.Value;
                int owner = Game.Board[cell.x, cell.y];
                int size = Game.SizeOf(Game.PieceId[cell.x, cell.y]);
                var badge = new Point(x + 13, 455);
                if (owner == Plague.Black) c.Obsidian(badge, new Point(11, 0), new Point(0, 11), 0);
                else Gem(badge, 11, owner);
                string target = owner == Plague.Black ? "Plague" : names[owner];
                string description = target + "   /   " + size + "-tile target";
                c.Text(description, x + 38, 455, Min(20, 20 * (w - 38) / c.Measure(description, 20, Bold)), Ivory, Bold);
            }
            if (choice)
            {
                void Option(float y, bool pierce)
                {
                    bool allowed = !pierce || Game.CanPierceTarget(marked.Value);
                    bool hot = allowed && Hover(x, y - 40, w, 80);
                    if (Hit(hot) || (allowed && interactive && !used && input.Key == (pierce ? "2" : "1")))
                    {
                        pendingPierce = pierce;
                        used = true;
                    }
                    bool selected = pendingPierce == pierce;
                    c.Box(x, y - 40, w, 80, 12, selected ? 0x27405a : hot ? 0x213a54 : Field, allowed ? 1 : .45f);
                    c.Box(x, y - 40, w, 80, 12, selected ? Gold : hot ? Pale : Edge, 1, selected ? 2 : 1);
                    var center = new Point(x + 29, y);
                    c.Dot(center, 10, selected ? Gold : Muted, allowed ? 1 : .45f);
                    c.Dot(center, 8, Ink);
                    if (selected) c.Dot(center, 5, Gold);
                    c.Text(pierce ? "Pierce shield" : "Break shield", x + 54, y - 13, 20, selected ? Pale : allowed ? Ivory : Muted, Bold);
                    int skips = Game.TacticSkipCost(marked.Value, pierce);
                    string effect = !allowed ? "Needs two future turns" :
                        (pierce ? "Remove piece" : "Piece stays") + "  /  " +
                        (skips == 0 ? "No skips" : skips == 1 ? "Skip 1 turn" : "Skip 2 turns");
                    c.Text(effect, x + 54, y + 15, 17, allowed ? Silver : Muted);
                }
                Option(525, false);
                Option(620, true);
                c.Text(!pendingPierce.HasValue ? "Choose an attack above." : Game.SingleFallback ?
                    "One attacking tile stays." : "Your attacking shape stays.", mid, 693, 17, Pale, Sans, .5f);
            }
            else
            {
                c.Line(new Point(x, 496), new Point(x + w, 496), 1, Edge);
                c.Text(fortifying ? "Shield the target" : removing ? "Remove the target" : "Place " + tileCount,
                    x, 540, 24, Ivory, Bold);
                c.Text(fortifying ? "Your selected shape is spent." : Game.SingleFallback ? "Use this shape for one tile." :
                    removing ? "Your attacking shape stays." : "Your shape stays on the board.", x, 580, 18, Silver);
                c.Text(marked.HasValue && Game.TacticSkipCost(marked.Value) > 0 ? "Skip your next turn" :
                    Game.FinalRound ? "Your final build" : "No turns skipped",
                    x, 633, 20, Gold, Bold);
            }

            bool ready = !choice || pendingPierce.HasValue;
            if (Button(x, 725, w, 60, "Confirm " + (fortifying ? "shield" : removing ? "attack" : "build"),
                ready, "check", ready) || (ready && interactive && !used && !input.Click && input.Key == "Enter"))
                CommitPlacement();
            else if (Button(x, 798, w, 56, "Cancel", false, "x")) CancelPreview();
        }

        void Tray()
        {
            const float x = 1220, w = 328;
            TopControls();
            if (Small(1364, 62, "pause")) Open(Dialog.Pause);
            if (Small(1424, 62, "book")) Help();
            if (Reviewing) { ReviewPlacement(x, w); return; }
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
                    c.Text("Stars on black mark its territory", x, 621, 20, Ivory);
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
            string detail = !removing && !fortifying ? Game.Bag.Count + " left" : !marked.HasValue ?
                "1 / 2   Target" : fortifying ? "2 / 2   Sacrifice" : "2 / 2   Place";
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
            if (Button(x, 617, 158, 55, "Rotate", false, "turn", !Game.SingleFallback)) { Game.Rotate(true); SelectPage(); }
            if (Button(x + 170, 617, 158, 55, "Flip", false, "flip", !Game.SingleFallback)) { Game.Flip(); SelectPage(); }
            c.Text("Q  /  E", x + 79, 698, 15, Muted, Bold, .5f, 1);
            c.Text("F", x + 249, 698, 15, Muted, Bold, .5f, 1);
            if (Button(x, 727, 158, 56, removing ? "Cancel" : "Siege", false, removing ? "x" : "sword", CanAim(false))) Aim(false);
            if (Button(x + 170, 727, 158, 56, fortifying ? "Cancel" : "Fortify", false, fortifying ? "x" : "shield", CanAim(true))) Aim(true);
            if (removing || fortifying)
            {
                string cost = fortifying ? "Spend this shape. No skips." :
                    !marked.HasValue && Game.Map.Plagued > 0 ? "No skips for black targets." :
                    marked.HasValue && Game.TacticSkipCost(marked.Value) == 0 ? "No turns skipped." :
                    ShieldAttack && Game.CanPierceTarget(marked.Value) ? "Choose one or two skips." :
                    "You skip your next turn.";
                c.Text(cost, x + w / 2, 816, 19, Gold, Bold, .5f);
                c.Text(marked.HasValue ? "Esc to change the target" : "Esc to cancel", x + w / 2, 845, 17, Muted, Sans, .5f);
            }
            else if (Game.FinalRound) c.Text("Build only", x + w / 2, 826, 25, Pale, Serif, .5f);
            else if (Button(x, 798, w, 56, "Pass turn")) Open(Dialog.Pass);
        }

        void SelectPage()
        {
            page = Game.Selected / PerPage;
            notice = "";
        }
    }
}
