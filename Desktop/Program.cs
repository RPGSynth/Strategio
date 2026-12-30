using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Media;
using System.Text;

namespace Strategio
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();
            if (args.Length == 2 && args[0] == "--preview")
            {
                Preview.Export(args[1]);
                using var smoke = new GameWindow(true);
                smoke.CheckFrames();
                return;
            }
            using var window = new GameWindow();
            Application.Run(window);
        }
    }

    sealed class GameWindow : Form
    {
        readonly Renderer renderer;
        readonly Table table;
        readonly InputFrame input = new InputFrame();
        readonly Timer timer = new Timer { Interval = 15 };
        readonly Stopwatch time = Stopwatch.StartNew();
        readonly SoundPlayer[] sounds = { Clack(0), Clack(1), Clack(2) };
        readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Strategio", "table.cfg");
        Rectangle windowed;
        FormWindowState previousState;
        bool full;

        public void CheckFrames()
        {
            // Exercise a real swap chain while the test window remains hidden.
            foreach (var size in new[] { new Size(1280, 720), new Size(1024, 768), new Size(1600, 900) })
            {
                ClientSize = size;
                table.Frame(size.Width, size.Height, 1, input);
                renderer.Render(size.Width, size.Height);
                input.Key = "Enter";
            }
        }

        public GameWindow(bool check = false)
        {
            Text = "Strategio";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            int wide = Math.Min(1600, Math.Min(work.Width - 60, (work.Height - 100) * 16 / 9));
            ClientSize = new Size(wide, wide * 9 / 16);
            MinimumSize = new Size(880, 535);
            renderer = new Renderer(Handle);
            table = new Table(renderer.Canvas) { DoubleClickSeconds = SystemInformation.DoubleClickTime * .001f };
            if (check) return;
            table.SaveSettings = Persist;
            table.ToggleFullscreen = Switch;
            table.Effect = i => { try { sounds[i].Play(); } catch (InvalidOperationException) { } };
            try { if (File.Exists(file)) table.Restore(File.ReadAllText(file)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            MouseMove += (_, e) => { input.X = e.X; input.Y = e.Y; };
            MouseDown += (_, e) =>
            {
                input.X = e.X; input.Y = e.Y;
                if (e.Button == MouseButtons.Left) input.Click = input.Held = true;
                if (e.Button == MouseButtons.Right) input.RightClick = true;
                if (e.Button == MouseButtons.Middle) input.Middle = true;
                DrawFrame();
            };
            MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) input.Held = false;
                if (e.Button == MouseButtons.Middle) input.Middle = false;
            };
            MouseWheel += (_, e) => { input.Wheel += Math.Sign(e.Delta); input.X = e.X; input.Y = e.Y; };
            // Holding Enter after confirming a move must not approve a later preview.
            bool enterHeld = false;
            KeyUp += (_, e) => { if (e.KeyCode == Keys.Enter) enterHeld = false; };
            Deactivate += (_, _) => { enterHeld = input.Held = input.Middle = false; input.Clear(); };
            KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar)) input.Text += e.KeyChar; e.Handled = true; };
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    if (enterHeld) return;
                    enterHeld = true;
                }
                input.Key = e.KeyCode switch
                {
                    Keys.Enter => "Enter",
                    Keys.Escape => "Escape",
                    Keys.Back => "Backspace",
                    Keys.Tab => "Tab",
                    Keys.PageDown => "PageDown",
                    Keys.PageUp => "PageUp",
                    Keys.Z when e.Control => "",
                    Keys.Oemplus or Keys.Add => "Plus",
                    Keys.OemMinus or Keys.Subtract => "Minus",
                    Keys.D1 or Keys.D2 or Keys.D3 or Keys.D4 or Keys.D5 or Keys.D6 or Keys.D7 or Keys.D8 or Keys.D9
                        => ((int)e.KeyCode - (int)Keys.D0).ToString(),
                    _ => e.KeyCode.ToString()
                };
            };
            PreviewKeyDown += (_, e) => { if (e.KeyCode == Keys.Tab) e.IsInputKey = true; };
            timer.Tick += (_, _) => DrawFrame();
            timer.Start();
        }
        void Persist()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, table.Settings());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        static SoundPlayer Clack(int kind)
        {
            float[] samples = Clacks.Samples(kind);
            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, Encoding.ASCII, true))
            {
                w.Write("RIFF"u8); w.Write(samples.Length * 2 + 36); w.Write("WAVEfmt "u8); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(Clacks.Rate); w.Write(Clacks.Rate * 2);
                w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(samples.Length * 2);
                foreach (float sample in samples) w.Write((short)(sample * 32767));
            }
            bytes.Position = 0;
            var sound = new SoundPlayer(bytes);
            sound.Load();
            return sound;
        }
        void Switch()
        {
            if (!full)
            {
                previousState = WindowState;
                windowed = previousState == FormWindowState.Normal ? Bounds : RestoreBounds;
                var screen = Screen.FromControl(this);
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                Bounds = screen.Bounds;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = windowed;
                WindowState = previousState;
            }
            full = !full;
        }
        void DrawFrame()
        {
            if (WindowState == FormWindowState.Minimized || !Visible || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            table.Frame(ClientSize.Width, ClientSize.Height, (float)time.Elapsed.TotalSeconds, input);
            Cursor = table.Pointer ? Cursors.Hand : Cursors.Default;
            renderer.Render(ClientSize.Width, ClientSize.Height);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Persist();
            base.OnFormClosed(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                timer.Stop(); timer.Dispose();
                renderer?.Dispose();
                foreach (var s in sounds) s.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
