using System;
using System.IO;
using System.Runtime.InteropServices;
using static System.MathF;

namespace Strategio
{
    public readonly struct Point
    {
        public readonly float X, Y;
        public Point(float x, float y) { X = x; Y = y; }
        public static Point operator +(Point a, Point b) => new Point(a.X + b.X, a.Y + b.Y);
        public static Point operator -(Point a, Point b) => new Point(a.X - b.X, a.Y - b.Y);
        public static Point operator *(Point a, float k) => new Point(a.X * k, a.Y * k);
        public float Length => Sqrt(X * X + Y * Y);
        public Point Down(float dy) => new Point(X, Y + dy);
        public Point Across(float dx) => new Point(X + dx, Y);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vertex
    {
        public float X, Y;
#if UNITY_5_3_OR_NEWER
        public float Z;
#endif
        public float U, V, Red, Green, Blue, Alpha, Mode, A, B, C;
    }

    public sealed class Canvas
    {
        public const int AtlasSize = 2048;
        public const int Sans = 0, Bold = 1, Serif = 2;
        public Vertex[] Vertices = new Vertex[16384];
        public int Count { get; private set; }
        public readonly byte[] Atlas;
        public float Time, Scale, Left, Top, Right, Bottom;
        float dx, dy;

        struct Glyph { public float X, Y, W, H, L, T, Advance; }
        readonly Glyph[,] font = new Glyph[3, 256];
        readonly float[] em = new float[3];

        public Canvas(byte[] data)
        {
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                for (int face = 0; face < 3; face++)
                {
                    em[face] = reader.ReadInt32();
                    for (int c = 32; c < 256; c++)
                        font[face, c] = new Glyph
                        {
                            X = reader.ReadInt16(),
                            Y = reader.ReadInt16(),
                            W = reader.ReadInt16(),
                            H = reader.ReadInt16(),
                            L = reader.ReadInt16(),
                            T = reader.ReadInt16(),
                            Advance = reader.ReadSingle()
                        };
                }
                Atlas = reader.ReadBytes(AtlasSize * AtlasSize);
            }
        }

        public void Begin(int width, int height, float seconds)
        {
            Count = 0;
            Time = seconds;
            Scale = Min(width / 1600f, height / 900f);
            dx = 2 * Scale / width;
            dy = 2 * Scale / height;
            Left = 800 - 1 / dx; Right = 800 + 1 / dx; Top = 450 - 1 / dy; Bottom = 450 + 1 / dy;
        }
        public Point FromPixels(float x, float y) => new Point(Left + x / Scale, Top + y / Scale);

        void Quad(Point center, Point ax, Point ay, int color, float alpha, float mode,
            float a, float b, float c, float u0 = -1, float v0 = -1, float u1 = 1, float v1 = 1)
        {
            if (alpha <= 0) return;
            if (Count + 6 > Vertices.Length) Array.Resize(ref Vertices, Vertices.Length * 2);
            var v = new Vertex
            {
                Red = ((color >> 16) & 255) / 255f,
                Green = ((color >> 8) & 255) / 255f,
                Blue = (color & 255) / 255f,
                Alpha = alpha,
                Mode = mode,
                A = a,
                B = b,
                C = c
            };
            float x = (center.X - 800) * dx, y = (450 - center.Y) * dy;
            float xx = ax.X * dx, xy = -ax.Y * dy, yx = ay.X * dx, yy = -ay.Y * dy;
            v.X = x - xx - yx; v.Y = y - xy - yy; v.U = u0; v.V = v0; Vertices[Count] = v;
            v.X = x + xx - yx; v.Y = y + xy - yy; v.U = u1; Vertices[Count + 1] = v;
            v.X = x + xx + yx; v.Y = y + xy + yy; v.V = v1; Vertices[Count + 2] = v;
            Vertices[Count + 3] = Vertices[Count]; Vertices[Count + 4] = v;
            v.X = x - xx + yx; v.Y = y - xy + yy; v.U = u0; Vertices[Count + 5] = v;
            Count += 6;
        }

        public void Backdrop(float focus) => Quad(new Point(800, 450), new Point(Right - 800, 0), new Point(0, Bottom - 450),
            0xffffff, 1, 3, focus, Time, 0, Left / 1600, Top / 900, Right / 1600, Bottom / 900);

        public void Box(float x, float y, float w, float h, float r, int color, float alpha = 1, float stroke = 0)
        {
            if (w <= 0 || h <= 0) return;
            float mx = w * .5f, my = h * .5f;
            Quad(new Point(x + mx, y + my), new Point(mx + 2, 0), new Point(0, my + 2), color, alpha,
                stroke == 0 ? 1 : 2, mx, my, r, -mx - 2, -my - 2, mx + 2, my + 2);
            if (stroke != 0)
            {
                for (int i = Count - 6; i < Count; i++) Vertices[i].Mode = 2 + stroke * .01f;
            }
        }
        public void Line(Point p, Point q, float width, int color, float alpha = 1)
        {
            Point dir = q - p;
            float length = dir.Length;
            if (length < .0001f) return;
            Point unit = dir * (1 / length);
            float mx = length / 2, my = width / 2;
            Quad((p + q) * .5f, unit * (mx + 2), new Point(-unit.Y, unit.X) * (my + 2), color, alpha, 1, mx, my, my,
                -mx - 2, -my - 2, mx + 2, my + 2);
        }
        public void Dot(Point p, float radius, int color, float alpha = 1) =>
            Box(p.X - radius, p.Y - radius, 2 * radius, 2 * radius, radius, color, alpha);

        public void Glow(Point p, float w, float h, int color, float alpha) =>
            Quad(p, new Point(w, 0), new Point(0, h), color, alpha, 8, 0, 0, 0);

        public void Star(Point p, float size, int color, float alpha = 1, float tilt = 0)
        {
            Point u = new Point(Cos(tilt), Sin(tilt)) * size;
            Quad(p, u, new Point(-u.Y, u.X), color, alpha, 9, 0, 0, 0);
        }

        // Two orthogonal axes in board space. Their projection is affine, so
        // lighting and bevel widths can be evaluated directly in local units.
        public void Plate(Point p, Point x, Point y, float radius, int color, float alpha = 1, float grain = 0)
            => Quad(p, x * 1.012f, y * 1.012f, color, alpha, 4, radius, grain, 0, -1.012f, -1.012f, 1.012f, 1.012f);
        public void Well(Point p, Point x, Point y, int color, float seed)
            => Quad(p, x, y, color, 1, 5, seed, 0, 0);
        public void Jewel(Point p, Point x, Point y, int color, float seed, float depth = 0, float alpha = 1)
        {
            float m = 1.09f + depth;
            Quad(p, x * m, y * m, color, alpha, 6, seed, depth, Time, -m, -m, m, m);
        }
        public void Obsidian(Point p, Point x, Point y, float seed, float depth = 0)
        {
            float m = 1.09f + depth;
            Quad(p, x * m, y * m, 0x040506, 1, 10, seed, depth, Time, -m, -m, m, m);
        }
        public void Shade(Point p, Point x, Point y, float falloff, float opacity)
        {
            float m = 1 + falloff;
            Quad(p, x * m, y * m, 0x01040c, opacity, 7, falloff, 0, 0, -m, -m, m, m);
        }

        Glyph Get(int face, char c) => font[face, c >= 32 && c < 256 ? (int)c : 63];
        public float Measure(string text, float size, int face = Sans, float spacing = 0)
        {
            float sum = 0;
            foreach (char c in text) sum += Get(face, c).Advance * size / em[face] + spacing;
            return sum - spacing;
        }
        // y is the cap-height centre. align is 0 for left, .5 for centre, 1 for right.
        public void Text(string text, float x, float y, float size, int color, int face = Sans, float align = 0, float spacing = 0, float alpha = 1)
        {
            if (align > 0) x -= Measure(text, size, face, spacing) * align;
            float scale = size / em[face];
            float baseline = y + size * (face == Serif ? .326f : .35f);
            foreach (char ch in text)
            {
                var g = Get(face, ch);
                if (ch != ' ')
                {
                    var p = new Point(x + (g.L + g.W * .5f) * scale, baseline + (g.T + g.H * .5f) * scale);
                    Quad(p, new Point(g.W * scale / 2, 0), new Point(0, g.H * scale / 2), color, alpha, 0, 0, 0, 0,
                        g.X / AtlasSize, g.Y / AtlasSize, (g.X + g.W) / AtlasSize, (g.Y + g.H) / AtlasSize);
                }
                x += scale * g.Advance + spacing;
            }
        }
    }
}
