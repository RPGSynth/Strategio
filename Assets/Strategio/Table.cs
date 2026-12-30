using System;
using System.Linq;
using static System.MathF;
using static Strategio.Canvas;

namespace Strategio
{
    public sealed class InputFrame
    {
        public float X, Y, Wheel;
        public bool Click, RightClick, Held, Middle;
        public string Text = "", Key = "";
        public void Clear() { Click = RightClick = false; Text = Key = ""; Wheel = 0; }
    }

    // Shared between the Windows player and the Unity scene. All layout,
    // keyboard shortcuts and hit tests use the same 1600 x 900 space.
    public sealed partial class Table
    {
        enum Dialog { None, People, Length, Help, Pause, Abandon, Results, Pass, Consent, Scout, Tactics }
        readonly Canvas c;
        readonly string[] names = (string[])Titles.Clone();
        public readonly Rules Options = new Rules();
        public Match Game { get; private set; }
        public Action ToggleFullscreen, SaveSettings;
        public Action<int> Effect;
        public bool Sound = true;
        public bool Pointer { get; private set; }
        public int? Seed;
        InputFrame input;
        Point mouse, previous;
        Dialog dialog, returnTo;
        bool interactive, used;
        int editing = -1;
        string draft = "";
        bool selectAll;

        public Table(Canvas canvas) { c = canvas; }
        public void Frame(int width, int height, float seconds, InputFrame keys)
        {
            c.Begin(width, height, seconds);
            input = keys;
            previous = mouse;
            mouse = c.FromPixels(keys.X, keys.Y);
            Pointer = false; used = false;
            c.Backdrop(Game == null ? .69f : .46f);
            interactive = dialog == Dialog.None;
            if (Game == null) Home(); else Play();
            interactive = true;
            if (dialog != Dialog.None) Popup();
            if (keys.Click && !used) FinishEditing();
            if (keys.Key == "F11") ToggleFullscreen?.Invoke();
            keys.Clear();
        }
        bool Over(float x, float y, float w, float h) => interactive &&
            mouse.X >= x && mouse.X < x + w && mouse.Y >= y && mouse.Y < y + h;
        bool Hover(float x, float y, float w, float h)
        {
            if (!Over(x, y, w, h)) return false;
            Pointer = true;
            return true;
        }
        void SoundAt(int id) { if (Sound) Effect?.Invoke(id); }
        bool Hit(bool hot)
        {
            if (!hot || !input.Click || used) return false;
            used = true;
            FinishEditing();
            SoundAt(0);
            return true;
        }
        void Open(Dialog next)
        {
            FinishEditing();
            dialog = next;
            used = true;
            input.Key = "";
        }
        void Help()
        {
            returnTo = dialog;
            Open(Dialog.Help);
        }
        void Start()
        {
            FinishEditing();
            int seed = Seed ?? Guid.NewGuid().GetHashCode();
            int seats = Options.Validated().Players;
            int first = Game != null && Game.Finished ? (Game.OpeningSeat + 1) % seats : Match.DrawOpeningSeat(seed, seats);
            Game = new Match(Options, seed, first);
            SaveSettings?.Invoke();
            Open(Dialog.None);
            ResetView();
            Next();
            SoundAt(1);
        }

        bool Small(float x, float y, string icon, bool enabled = true, bool active = false, float radius = 23)
        {
            bool hot = enabled && Hover(x - radius, y - radius, radius * 2, radius * 2);
            c.Dot(new Point(x, y), radius, hot ? 0x304960 : Field, enabled ? .9f : .35f);
            c.Box(x - radius, y - radius, radius * 2, radius * 2, radius, active || hot ? Gold : Edge, enabled ? .9f : .3f, 1.3f);
            Symbol(new Point(x, y), icon, radius * .98f, active || hot ? Gold : Ivory, enabled ? 1 : .32f);
            return Hit(hot);
        }
        bool Button(float x, float y, float w, float h, string label, bool primary = false, string icon = null, bool enabled = true)
        {
            bool hot = enabled && Hover(x, y, w, h);
            bool pressed = hot && input.Held;
            if (primary)
            {
                if (hot) c.Glow(new Point(x + w / 2, y + h / 2), w * .96f, h * 1.52f, Gold, .23f);
                c.Box(x, y + 4, w, h, 13, 0x56391e);
                if (pressed) y += 3;
                c.Box(x, y, w, h, 13, hot ? 0xffde9d : Gold);
                c.Box(x + 1, y + 1, w - 2, h - 2, 12, Pale, .9f, 1.45f);
            }
            else
            {
                c.Box(x, y, w, h, 11, hot ? 0x263e58 : Field, enabled ? 1 : .45f);
                c.Box(x, y, w, h, 11, hot ? Gold : Edge, .85f, 1.3f);
            }
            float fontSize = h >= 65 ? 25 : h >= 53 ? 21 : 18;
            int color = primary ? Ink : hot ? Gold : Ivory;
            float mid = x + w / 2;
            if (icon != null)
            {
                float half = c.Measure(label, fontSize, Bold) * .5f;
                bool after = icon == "arrow";
                Symbol(new Point(mid + (after ? 1 : -1) * (half + 10), y + h / 2), icon, fontSize * 1.04f, color, enabled ? 1 : .38f);
                mid += after ? -19 : 18;
            }
            c.Text(label, mid, y + h / 2, fontSize, color, Bold, .5f, 0, enabled ? 1 : .38f);
            return Hit(hot);
        }
        void TopControls()
        {
            if (Small(1484, 62, Sound ? "sound" : "silent"))
            {
                Sound = !Sound;
                if (Sound) SoundAt(0);
                SaveSettings?.Invoke();
            }
            if (Small(1544, 62, "fullscreen")) ToggleFullscreen?.Invoke();
        }

        void Home()
        {
            Splash();
            TopControls();
            Ornament(new Point(339, 87), 88);
            c.Text("Strategio", 339, 166, 122, Ivory, Serif, .5f, -2.5f);
            c.Text("A GAME OF TERRITORY", 339, 271, 17, Gold, Bold, .5f, 5.25f);
            if (interactive)
            {
                if (input.Key == "Escape") editing = -1;
                if (editing >= 0) EditInput();
                else if (input.Key == "Enter") Start();
                else if (input.Key == "F1") Help();
            }

            const float x = 118, w = 442, mid = 339;
            Symbol(new Point(x + 12, 360), "board", 23, Gold);
            c.Text("Board size", x + 36, 360, 23, Ivory, Bold);
            c.Text("Columns × Rows", x + w, 360, 18, Muted, Sans, 1);
            Stepper(0, x, 390, 198, Options.Width, Rules.Minimum, Rules.Maximum);
            Symbol(new Point(mid, 422), "x", 20, Muted);
            Stepper(1, x + w - 198, 390, 198, Options.Height, Rules.Minimum, Rules.Maximum);
            Symbol(new Point(x + 12, 506), "players", 24, Gold);
            c.Text("Players", x + 36, 506, 23, Ivory, Bold);
            c.Text(Options.Players == 1 ? "Solo" : "Pass & play", x + w, 506, 18, Muted, Sans, 1);
            Stepper(2, x, 536, 198, Options.Players, 1, Rules.MaxSeats);
            bool roster = Hover(x + w - 198, 536, 198, 64);
            c.Box(x + w - 198, 536, 198, 64, 12, roster ? 0x253d57 : Field);
            c.Box(x + w - 198, 536, 198, 64, 12, roster ? Gold : Edge, 1, 1.3f);
            int seats = Math.Min(4, Options.Players);
            for (int i = 0; i < seats; i++)
            {
                var p = new Point((Options.Players > 4 ? 429 : 442) + (i - (seats - 1) * .5f) * (Options.Players > 4 ? 30 : 36), 568);
                Gem(p, 13, i);
            }
            if (Options.Players > 4) c.Text("+" + (Options.Players - 4), 505, 568, 15, Ivory, Bold, .5f);
            Symbol(new Point(535, 568), "edit", 19, roster ? Gold : Muted);
            if (Hit(roster)) Open(Dialog.People);

            int recommend = (int)Ceiling(Sqrt(25 * Options.Players));
            if (Options.Width * Options.Height < 25 * Options.Players && Options.Players > 1)
            {
                bool expand = Hover(x, 603, w, 44);
                c.Text("Short game. Try " + recommend + " × " + recommend + " for more turns.", mid, 625, 17, expand ? Pale : Gold, Bold, .5f);
                if (Hit(expand)) { Options.Width = Options.Height = recommend; Options.Rounds = 0; }
            }
            if (Button(x, 650, w, 73, "Start match", true, "arrow")) Start();
            bool help = Hover(x, 752, 213, 50);
            Symbol(new Point(x + 33, 777), "book", 22, help ? Gold : Muted);
            c.Text("How to play", x + 56, 777, 20, help ? Gold : Ivory);
            if (Hit(help)) Help();
            c.Line(new Point(mid, 764), new Point(mid, 790), 1.2f, Edge);
            bool length = Hover(mid + 9, 752, 206, 50);
            Symbol(new Point(mid + 46, 777), "settings", 22, length ? Gold : Muted);
            int deal = Options.Validated().Deal;
            c.Text(deal == 1 ? "1 round" : deal + " rounds", mid + 69, 777, 20, length ? Gold : Ivory);
            if (Hit(length)) Open(Dialog.Length);
        }

        void Gem(Point p, float size, int seat)
        {
            c.Jewel(p, new Point(size, 0), new Point(0, size), Colors[seat], seat * 13);
        }
        void Stepper(int id, float x, float y, float w, int value, int low, int high)
        {
            float mid = x + w * .5f;
            bool edit = editing == id;
            bool hot = Hover(x + 52, y, w - 104, 64);
            c.Box(x, y, w, 64, 12, Field);
            c.Box(x, y, w, 64, 12, hot || edit ? Gold : Edge, 1, 1.35f);
            for (int i = -1; i <= 1; i += 2)
            {
                float dx = mid + i * (w * .5f - 28);
                bool enabled = i == 1 ? value < high : value > low;
                bool highlight = enabled && Hover(dx - 25, y, 50, 64);
                if (highlight) c.Box(dx - 20, y + 12, 40, 40, 9, 0x304963);
                Symbol(new Point(dx, y + 32), i == 1 ? "plus" : "minus", 23, highlight ? Gold : Ivory, enabled ? 1 : .26f);
                if (Hit(highlight)) SetNumber(id, value + i);
            }
            if (Hit(hot)) BeginEdit(id, value.ToString());
            string label = edit ? draft : value.ToString();
            if (edit && selectAll) c.Box(mid - 34, y + 10, 68, 44, 5, 0x395875);
            c.Text(label, mid, y + 32, 28, edit ? Pale : Ivory, Bold, .5f);
            if (edit && !selectAll) Caret(mid + c.Measure(label, 28, Bold) * .5f + 3, y + 32);
            if (Over(x, y, w, 64) && input.Wheel != 0)
            {
                FinishEditing();
                SetNumber(id, value + Math.Sign(input.Wheel));
            }
        }
        void Caret(float x, float y)
        {
            if (Sin(c.Time * 6) > -.1f) c.Box(x, y - 13, 2, 26, 1, Gold);
        }
        void BeginEdit(int id, string current)
        {
            editing = id;
            draft = current;
            selectAll = true;
        }
        int MaxRounds => Math.Min(999, Options.Width * Options.Height / Options.Players);
        void SetNumber(int id, int value)
        {
            if (id == 0) Options.Width = Math.Clamp(value, Rules.Minimum, Rules.Maximum);
            if (id == 1) Options.Height = Math.Clamp(value, Rules.Minimum, Rules.Maximum);
            if (id == 2) Options.Players = Math.Clamp(value, 1, Rules.MaxSeats);
            if (id == 3) Options.Rounds = Math.Clamp(value, 1, MaxRounds);
            Options.Rounds = Math.Min(MaxRounds, Options.Rounds);
        }
        void FinishEditing()
        {
            int id = editing;
            editing = -1;
            if (id < 0) return;
            if (id >= 10)
            {
                names[id - 10] = string.IsNullOrWhiteSpace(draft) ? Titles[id - 10] : draft.Trim();
            }
            else if (int.TryParse(draft, out int value)) SetNumber(id, value);
        }
        void EditInput()
        {
            if (editing < 0) return;
            if (input.Key == "Escape") { editing = -1; input.Key = ""; return; }
            if (input.Key == "Backspace")
            {
                draft = selectAll || draft.Length == 0 ? "" : draft.Substring(0, draft.Length - 1);
                selectAll = false;
            }
            foreach (char ch in input.Text)
            {
                if (ch < 32 || ch > 255 || (editing < 10 && !char.IsDigit(ch))) continue;
                if (selectAll) draft = "";
                selectAll = false;
                if (draft.Length < (editing < 10 ? 3 : 12)) draft += ch;
            }
            if (input.Key == "Tab")
            {
                int next = editing + 1;
                FinishEditing();
                if (next >= 10)
                {
                    int seat = (next - 10) % Options.Players;
                    BeginEdit(10 + seat, names[seat]);
                }
                else if (next <= 3 && dialog == Dialog.None)
                {
                    int[] values = { Options.Width, Options.Height, Options.Players };
                    BeginEdit(next % 3, values[next % 3].ToString());
                }
            }
            if (input.Key == "Enter") { FinishEditing(); input.Key = ""; }
        }

        public string Settings()
        {
            return string.Join("|", Options.Width, Options.Height, Options.Players, Options.Rounds, Sound ? 1 : 0) + "|" +
                string.Join("|", names.Select(Uri.EscapeDataString));
        }
        public void Restore(string text)
        {
            string[] bits = text.Split('|');
            if (bits.Length != names.Length + 5) return;
            for (int i = 0; i < 4; i++) if (int.TryParse(bits[i], out int n) && (i != 3 || n != 0)) SetNumber(i, n);
            Sound = bits[4] == "1";
            for (int i = 0; i < names.Length; i++)
            {
                var name = Uri.UnescapeDataString(bits[i + 5]);
                if (name.Length <= 12 && !string.IsNullOrWhiteSpace(name)) names[i] = name;
            }
        }
    }
}
