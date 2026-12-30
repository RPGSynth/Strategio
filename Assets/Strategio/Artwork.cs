using System;
using static System.MathF;

namespace Strategio
{
    public sealed partial class Table
    {
        const int Silver = 0xd3dfeb, Gold = 0xf5c777, Pale = 0xffe6ad, Ivory = 0xfff7e9, Muted = 0xa9bbcF, Ink = 0x102039,
            Edge = 0x49627b, Panel = 0x11233a, Field = 0x172b43, Aqua = 0x47ded0, Rose = 0xff7974;
        static readonly int[] Colors ={
            0x159bf8,0xf44438,0x04c697,0xffac11,0xac6cff,0xe64299,0x9aca20,0xff7432,
            0x20e5f5,0xffebce,0x6773ff,0xd18c66,0xe5ff54,0x81a8b7,0xf190cb,0x2d9a51
        };
        static readonly string[] Titles ={
            "Azure","Crimson","Jade","Amber","Violet","Rose","Lime","Tangerine",
            "Cyan","Pearl","Indigo","Copper","Citron","Slate","Orchid","Forest"
        };

        // A composed mid-game position for the opening screen. Letters label
        // player colours, 'p' marks the Plague and dots are recessed squares.
        static readonly string[] Motif ={
            "..bb..gg.",
            "...b.p.g.",
            "rr.bbppgg",
            ".r.pppy..",
            ".rrppyy.b",
            "...gyy.bb",
            ".g.gg..b.",
            ".gg..rrr.",
            "......r.."
        };

        void Ornament(Point center, float length)
        {
            for (int i = -1; i <= 1; i += 2)
            {
                c.Line(center.Across(i * 23), center.Across(i * length), 1, Gold, .64f);
                c.Star(center.Across(i * length), 6, Gold);
                c.Dot(center.Across(i * 15), 1.6f, Gold);
            }
            c.Star(center, 12, Pale);
        }

        void Atmosphere(Point center)
        {
            // Fine brass inlay on the baize.
            for (int ring = 0; ring < 3; ring++)
            {
                float radius = ring == 0 ? 418 : ring == 1 ? 436 : 563;
                Point At(float angle) => center + new Point(Cos(angle), Sin(angle) * .875f) * radius;
                for (int i = 0; i < 320; i++)
                {
                    float a = 2 * PI * i / 320;
                    var p = At(a);
                    float fade = Min(1, Max(0, (p.X - 574) / 170));
                    c.Line(p, At(2 * PI * (i + 1) / 320), 1, Gold, fade * (ring == 0 ? .23f : .115f));
                    if (ring == 1 && i % 4 == 0) c.Line(p, p + (p - center) * (i % 20 == 0 ? .038f : .012f), 1, Gold, fade * .33f);
                }
            }
            var rng = new Random(14);
            for (int i = 0; i < 210; i++)
            {
                var p = new Point(602 + rng.Next(1030), rng.Next(900));
                float a = .33f + .23f * Sin(c.Time * .75f + i);
                if (i % 11 == 0) c.Star(p, rng.Next(5, 15), Pale, a + .24f);
                else c.Dot(p, (float)rng.NextDouble() * 1.5f + .45f, Gold, a);
            }
        }

        void Splash()
        {
            var center = new Point(1070, 431 + 3 * Sin(.75f * c.Time));
            Atmosphere(center);
            var u = new Point(23.6f, 15.8f);
            var v = new Point(-23.6f, 15.8f);
            c.Glow(center.Down(68), 621, 400, 0x01050b, .84f);
            c.Shade(center.Down(66), u * 9.67f, v * 9.67f, .18f, .64f);
            c.Shade(center.Down(55), u * 9.75f, v * 9.75f, .07f, .8f);
            void Layer(float offset, float size, int color, float grain = 0)
                => c.Plate(center.Down(offset), u * size, v * size, .047f, color, 1, grain);
            Layer(41, 10, 0x030713);
            Layer(36, 10.06f, 0x664029, .82f);
            Layer(33, 10.06f, 0xe2a451, .85f);
            Layer(30, 10.06f, 0x7b4b22, .8f);
            for (int i = 27; i >= 4; i -= 3) Layer(i, 10.06f, 0x1b2b42, .66f);
            Layer(6, 10.08f, 0x55391d);
            Layer(3, 10.08f, 0xc2833f, .62f);
            Layer(0, 10.08f, 0xfed48a, .63f);
            Layer(-1, 9.97f, 0x3f5060, .52f);
            Layer(-1, 9.9f, 0x1f3146, .3f);
            Layer(-1, 9.37f, 0xd7a360, .78f);
            Layer(0, 9.32f, 0x080f20);
            for (int a = -1; a <= 1; a += 2)
                for (int b = -1; b <= 1; b += 2)
                {
                    Point corner = center + (u * a + v * b) * 9.56f;
                    c.Plate(corner, u * .23f, v * .23f, .22f, Gold);
                    c.Plate(corner, u * .13f, v * .13f, .26f, Ink);
                    c.Star(corner, 7, Pale);
                    for (int i = -3; i <= 3; i++)
                    {
                        Point mark = center + u * (i * 2) + v * (b * 9.62f);
                        if (a < 0) mark = center + v * (i * 2) + u * (b * 9.62f);
                        c.Plate(mark, u * .048f, v * .048f, 0, Gold, .9f);
                    }
                }
            char Tile(int x, int y) => Motif[y][x] == 'p' && !Options.PlagueEnabled ? '.' : Motif[y][x];
            Point At(int x, int y) => center + u * (2 * x - 8) + v * (2 * y - 8);
            for (int x = 0; x < 9; x++)
                for (int y = 0; y < 9; y++)
                    c.Well(At(x, y), u * .966f, v * .966f, 0x354f6a, x * 9 + y);
            for (int x = 0; x < 9; x++)
                for (int y = 0; y < 9; y++)
                    if (Tile(x, y) != '.') c.Shade(At(x, y).Down(5), u, v, .28f, .91f);

            for (int s = 0; s <= 16; s++)
                for (int x = Math.Max(0, s - 8); x <= Min(s, 8); x++)
                {
                    int y = s - x, k = "brgy".IndexOf(Tile(x, y));
                    Point p = At(x, y).Down(-13);
                    if (Tile(x, y) == 'p') c.Obsidian(p, u * .97f, v * .97f, x * 9 + y, .44f);
                    if (k < 0) continue;
                    c.Jewel(p, u * .97f, v * .97f, Colors[k], x * 9 + y, .44f);
                    if ((x == 3 && y == 2) || (x == 1 && y == 4) || (x == 6 && y == 7) || (x == 7 && y == 5) || (x == 5 && y == 4))
                    {
                        var shine = p.Across(-10).Down(-7);
                        float a = .47f + .44f * Sin(c.Time * 1.65f + x + y * 7);
                        c.Glow(shine, 46, 46, 0xfffddd, .48f * a);
                        c.Star(shine, 12 + 9 * a, 0xfffcee, a, .1f);
                    }
                }
            c.Star(center.Across(220).Down(-158), 17, Pale, .9f);
            c.Star(center.Across(-359).Down(66), 13, Pale, .85f);
        }

        void Symbol(Point p, string name, float size, int tint, float alpha = 1)
        {
            float s = size / 24;
            Point V(float x, float y) => p + new Point((x - 12) * s, (y - 12) * s);
            void L(float x, float y, float a, float b) => c.Line(V(x, y), V(a, b), 1.95f * s, tint, alpha);
            void Path(params float[] a)
            {
                for (int i = 0; i + 3 < a.Length; i += 2) L(a[i], a[i + 1], a[i + 2], a[i + 3]);
            }
            void Arc(float x, float y, float radius, float start = 0, float end = 2 * PI)
            {
                for (int i = 0; i < 24; i++)
                {
                    float a = start + (end - start) * i / 24, b = start + (end - start) * (i + 1) / 24;
                    L(x + radius * Cos(a), y + radius * Sin(a), x + radius * Cos(b), y + radius * Sin(b));
                }
            }
            switch (name)
            {
                case "board":
                    for (int i = 0; i < 4; i++) c.Box(p.X + (i % 2 * 11 - 10) * s, p.Y + (i / 2 * 11 - 10) * s, 8.5f * s, 8.5f * s, 1.3f * s, tint, alpha, 1.8f * s);
                    break;
                case "players":
                    Arc(9, 7, 4); Arc(9, 21, 7, PI, 2 * PI); Arc(16, 7, 3.8f, -1.23f, 1.23f); Arc(16, 20, 6, -1.29f, 0); break;
                case "book":
                    Path(12, 6, 9, 4, 2, 4, 2, 19, 9, 19, 12, 21, 15, 19, 22, 19, 22, 4, 15, 4, 12, 6, 12, 21); break;
                case "right": Path(9, 5, 16, 12, 9, 19); break;
                case "left": Path(15, 5, 8, 12, 15, 19); break;
                case "arrow": L(2, 12, 21, 12); Path(14, 5, 21, 12, 14, 19); break;
                case "minus": L(5, 12, 19, 12); break;
                case "plus": L(5, 12, 19, 12); L(12, 5, 12, 19); break;
                case "x": L(5, 5, 19, 19); L(19, 5, 5, 19); break;
                case "fullscreen":
                    Path(3, 9, 3, 3, 9, 3); Path(15, 3, 21, 3, 21, 9); Path(21, 15, 21, 21, 15, 21); Path(9, 21, 3, 21, 3, 15); break;
                case "undo": Path(8, 3, 2, 9, 8, 15); L(2, 9, 15, 9); Arc(15, 15, 6, -PI / 2, PI / 2); L(15, 21, 11, 21); break;
                case "turn": Arc(12, 12, 9, -PI / 2, PI); Path(6, 18, 3, 12, 0, 18); break;
                case "flip": Path(8, 5, 1, 19, 8, 19, 8, 5); Path(16, 5, 23, 19, 16, 19, 16, 5); L(12, 2, 12, 22); break;
                case "shield": Path(12, 2, 21, 6, 20, 14, 17, 19, 12, 22, 7, 19, 4, 14, 3, 6, 12, 2); L(12, 7, 12, 16); break;
                case "sword": Path(6, 15, 16, 4, 22, 2, 20, 8, 9, 18); L(4, 12, 12, 20); L(8, 16, 3, 21); break;
                case "map": Path(2, 6, 9, 3, 15, 6, 22, 3, 22, 18, 15, 21, 9, 18, 2, 21, 2, 6); L(9, 3, 9, 18); L(15, 6, 15, 21); break;
                case "settings": L(3, 7, 7, 7); L(13, 7, 21, 7); Arc(10, 7, 3); L(3, 17, 12, 17); L(18, 17, 21, 17); Arc(15, 17, 3); break;
                case "pause": L(8, 5, 8, 19); L(16, 5, 16, 19); break;
                case "edit": Path(3, 21, 4, 16, 17, 3, 21, 7, 8, 20, 3, 21); L(14, 6, 18, 10); break;
                case "fit": Path(3, 9, 3, 3, 9, 3); Path(15, 3, 21, 3, 21, 9); Path(21, 15, 21, 21, 15, 21); Path(9, 21, 3, 21, 3, 15); c.Dot(p, 2 * s, tint); break;
                case "check": Path(3, 12, 9, 18, 21, 5); break;
                case "sound":
                case "silent":
                    Path(3, 9, 7, 9, 12, 4, 12, 20, 7, 15, 3, 15, 3, 9);
                    if (name == "sound") { Arc(11, 12, 6, -.82f, .82f); Arc(11, 12, 10, -.82f, .82f); }
                    else { L(16, 9, 22, 15); L(22, 9, 16, 15); }
                    break;
            }
        }
    }
}
