using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace ClaudeAgents
{
    enum St { Idle = 0, Working = 1, Waiting = 2, Done = 3 }
    enum TileKind { Logo, Dim, Agent, More }

    class Tile
    {
        public TileKind Kind;
        public St State;
        public string Name = "";
        public string Sub = "";
        public string Detail = "";   // live status line for a working subagent
        public bool IsSub;
        public long Since;
        public int More;

        public bool Animated(long now)
        {
            if (Kind != TileKind.Agent) return false;
            return State == St.Working || State == St.Waiting || (State == St.Done && now - Since < Render.DoneFlashMs);
        }

        public string Sig()
        {
            return Kind + "|" + State + "|" + Name + "|" + Sub + "|" + Detail + "|" + IsSub + "|" + More;
        }
    }

    static class Render
    {
        public const int DoneFlashMs = 2400;
        const int S = 144;

        static readonly Color Orange = Color.FromArgb(0xD9, 0x77, 0x57);
        static readonly Color Cream = Color.FromArgb(0xF4, 0xF1, 0xE8);
        static readonly Color Green = Color.FromArgb(0x3D, 0xDC, 0x84);
        static readonly Color Amber = Color.FromArgb(0xF5, 0xB8, 0x3D);
        static readonly Color BgTop = Color.FromArgb(0x26, 0x24, 0x22);
        static readonly Color BgBottom = Color.FromArgb(0x12, 0x11, 0x10);

        static readonly GraphicsPath LogoPath = BuildLogo();
        static PointF[] perim;
        static float[] perimAt;
        static float perimTotal;

        static GraphicsPath BuildLogo()
        {
            var p = new GraphicsPath(FillMode.Winding);
            foreach (var poly in Logo.Polys)
            {
                var pts = new PointF[poly.Length / 2];
                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(poly[2 * i], poly[2 * i + 1]);
                p.AddPolygon(pts);
            }
            return p;
        }

        internal static GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            float d = 2 * r;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void EnsurePerimeter()
        {
            if (perim != null) return;
            using (var p = Rounded(7, 7, S - 14, S - 14, 24))
            {
                p.Flatten(null, 0.1f);
                var pts = new List<PointF>(p.PathPoints);
                pts.Add(pts[0]);
                var at = new float[pts.Count];
                for (int i = 1; i < pts.Count; i++)
                {
                    float dx = pts[i].X - pts[i - 1].X, dy = pts[i].Y - pts[i - 1].Y;
                    at[i] = at[i - 1] + (float)Math.Sqrt(dx * dx + dy * dy);
                }
                perimTotal = at[at.Length - 1];
                perimAt = at;
                perim = pts.ToArray();
            }
        }

        /// <summary>Point on the key border; t wraps around in [0,1).</summary>
        static PointF OnBorder(double t)
        {
            t -= Math.Floor(t);
            float want = (float)(t * perimTotal);
            int lo = 0, hi = perimAt.Length - 1;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (perimAt[mid] <= want) lo = mid; else hi = mid; }
            float seg = perimAt[hi] - perimAt[lo];
            float f = seg <= 0 ? 0 : (want - perimAt[lo]) / seg;
            return new PointF(perim[lo].X + (perim[hi].X - perim[lo].X) * f, perim[lo].Y + (perim[hi].Y - perim[lo].Y) * f);
        }

        static Color A(int alpha, Color c)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c);
        }

        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        static void Background(Graphics g, Color top, Color bottom)
        {
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, S, S), top, bottom, 90f))
                g.FillRectangle(b, 0, 0, S, S);
        }

        static void Glow(Graphics g, float cx, float cy, float r, Color c, int alpha)
        {
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
                using (var b = new PathGradientBrush(p))
                {
                    b.CenterColor = A(alpha, c);
                    b.SurroundColors = new[] { A(0, c) };
                    g.FillPath(b, p);
                }
            }
        }

        static void DrawLogo(Graphics g, float cx, float cy, float r, float angle, Color c)
        {
            var saved = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(angle);
            g.ScaleTransform(r, r);
            using (var b = new SolidBrush(c)) g.FillPath(b, LogoPath);
            g.Restore(saved);
        }

        static void Border(Graphics g, Color c, float width)
        {
            using (var p = Rounded(7, 7, S - 14, S - 14, 24))
            using (var pen = new Pen(c, width))
                g.DrawPath(pen, p);
        }

        static void Comet(Graphics g, double head, Color c)
        {
            const int n = 44;
            const double span = 0.42;
            PointF prev = OnBorder(head);
            for (int i = 1; i <= n; i++)
            {
                double k = 1.0 - (double)i / n;
                PointF pt = OnBorder(head - span * i / n);
                using (var pen = new Pen(A((int)(255 * k * k), Mix(c, Cream, k * k * 0.7)), (float)(2.5 + 4.5 * k)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, prev, pt);
                }
                prev = pt;
            }
            PointF h = OnBorder(head);
            Glow(g, h.X, h.Y, 13, Cream, 200);
        }

        static void Label(Graphics g, string s, float size, Color c, RectangleF r, bool wrap)
        {
            if (string.IsNullOrEmpty(s)) return;
            using (var f = new Font("Segoe UI Semibold", size, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var sf = new StringFormat())
            using (var b = new SolidBrush(c))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = wrap ? StringFormatFlags.LineLimit : (StringFormatFlags.LineLimit | StringFormatFlags.NoWrap);
                g.DrawString(s, f, b, r, sf);
            }
        }

        static void Badge(Graphics g, Color fill, Color ink, bool check)
        {
            const float cx = 116, cy = 28, r = 15;
            using (var b = new SolidBrush(ink)) g.FillEllipse(b, cx - r - 3, cy - r - 3, 2 * r + 6, 2 * r + 6);
            using (var b = new SolidBrush(fill)) g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
            using (var pen = new Pen(ink, 4.5f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                if (check)
                    g.DrawLines(pen, new[] { new PointF(cx - 7, cy + 0.5f), new PointF(cx - 2, cy + 5.5f), new PointF(cx + 7, cy - 5) });
                else
                {
                    g.DrawLine(pen, cx, cy - 8, cx, cy + 1.5f);
                    g.DrawLine(pen, cx, cy + 8, cx, cy + 8.2f);
                }
            }
        }

        static void Names(Graphics g, Tile t, Color main, Color dim)
        {
            if (t.IsSub && !string.IsNullOrEmpty(t.Detail))
            {
                Label(g, t.Name, FitSize(g, t.Name, 19f, 13f, S - 24), main, new RectangleF(6, 88, S - 12, 26), false);
                Label(g, t.Detail, FitSize(g, t.Detail, 15.5f, 12f, S - 30), Mix(Orange, Cream, 0.55), new RectangleF(8, 111, S - 16, 20), false);
            }
            else if (t.IsSub && !string.IsNullOrEmpty(t.Sub))
            {
                Label(g, t.Name, FitSize(g, t.Name, 19f, 13f, S - 24), main, new RectangleF(6, 88, S - 12, 26), false);
                Label(g, string.Join(" ", Keywords(t.Sub).ToArray()), 14.5f, dim, new RectangleF(11, 111, S - 22, 20), false);
            }
            else
                ShortLabel(g, t.Name, main, new RectangleF(11, 84, S - 22, 48));
        }

        // Words that say nothing about the task: every tile is a Claude agent.
        static readonly HashSet<string> Filler = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a", "an", "the", "for", "in", "of", "to", "and", "or", "with", "on", "at", "by", "from", "into", "about",
            "my", "our", "your", "this", "that", "is", "are", "be", "claude", "agent", "agents", "session", "task", "please", "new",
        };

        static List<string> Keywords(string name)
        {
            // "reportGenerator" and "payment-service" are several words too.
            string spaced = System.Text.RegularExpressions.Regex.Replace(name ?? "", "(?<=[a-z0-9])(?=[A-Z])", " ");
            string[] all = spaced.Split(new[] { ' ', '\t', '_', '-', '/', '\\', ':', ',', '.' }, StringSplitOptions.RemoveEmptyEntries);
            var words = new List<string>();
            foreach (string w in all) if (!Filler.Contains(w)) words.Add(w);
            if (words.Count == 0) words.AddRange(all);
            return words;
        }

        static float FitSize(Graphics g, string s, float start, float min, float width)
        {
            float size = start;
            for (; size > min; size -= 1f)
                using (var f = new Font("Segoe UI Semibold", size, FontStyle.Regular, GraphicsUnit.Pixel))
                    if (g.MeasureString(s, f, 1000, StringFormat.GenericTypographic).Width <= width) break;
            return size;
        }

        /// <summary>Reduces a session title to at most two lines of whole keywords.</summary>
        static void ShortLabel(Graphics g, string name, Color c, RectangleF r)
        {
            List<string> words = Keywords(name);
            if (words.Count == 0) return;

            // Shrink until the first keyword fits on a line by itself.
            float size = FitSize(g, words[0], 18f, 13f, r.Width);
            using (var probe = StringFormat.GenericTypographic)
            {

                var lines = new List<string>();
                using (var f = new Font("Segoe UI Semibold", size, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    int i = 0;
                    while (i < words.Count && lines.Count < 2)
                    {
                        string line = words[i++];
                        while (i < words.Count && g.MeasureString(line + " " + words[i], f, 1000, probe).Width <= r.Width - 8) line += " " + words[i++];
                        // A later word that cannot fit even alone ends the label instead of being cut.
                        if (lines.Count > 0 && g.MeasureString(line, f, 1000, probe).Width > r.Width) break;
                        lines.Add(line);
                    }
                    float lh = f.GetHeight(g) * 0.98f;
                    float y = r.Y + (r.Height - lh * lines.Count) / 2;
                    foreach (string line in lines)
                    {
                        Label(g, line, size, c, new RectangleF(r.X - 4, y, r.Width + 8, lh + 2), false);
                        y += lh;
                    }
                }
            }
        }

        public static Bitmap Draw(Tile t, long now)
        {
            EnsurePerimeter();
            var bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;

                if (t.Kind == TileKind.Logo || t.Kind == TileKind.Dim)
                {
                    bool dim = t.Kind == TileKind.Dim;
                    Background(g, dim ? Color.FromArgb(0x17, 0x16, 0x15) : BgTop, dim ? Color.FromArgb(0x0C, 0x0C, 0x0B) : BgBottom);
                    if (!dim) Glow(g, 72, 72, 70, Orange, 55);
                    DrawLogo(g, 72, 72, dim ? 40 : 48, 0, dim ? A(70, Orange) : Orange);
                    return bmp;
                }
                if (t.Kind == TileKind.More)
                {
                    Background(g, BgTop, BgBottom);
                    Border(g, A(90, Orange), 3);
                    Label(g, "+" + t.More, 54, Cream, new RectangleF(0, 22, S, 66), false);
                    Label(g, "more", 19, A(170, Cream), new RectangleF(0, 90, S, 28), false);
                    return bmp;
                }

                float ly = 50, lr = t.IsSub ? 30 : 36;
                switch (t.State)
                {
                    case St.Working:
                    {
                        double breathe = 0.5 + 0.5 * Math.Sin(now / 520.0);
                        Background(g, BgTop, BgBottom);
                        Glow(g, 72, ly, 62, Orange, (int)(45 + 85 * breathe));
                        Border(g, A(48, Orange), 3);
                        Comet(g, (now % 1700) / 1700.0, Orange);
                        DrawLogo(g, 72, ly, (float)(lr * (0.93 + 0.11 * breathe)), (float)((now % 7200) / 20.0), Mix(Orange, Cream, 0.25 * breathe));
                        Names(g, t, Cream, A(165, Cream));
                        break;
                    }
                    case St.Waiting:
                    {
                        double blink = 0.5 + 0.5 * Math.Sin(now / 300.0);
                        Background(g, Color.FromArgb(0x33, 0x27, 0x10), Color.FromArgb(0x17, 0x11, 0x07));
                        Glow(g, 72, ly, 60, Amber, (int)(30 + 60 * blink));
                        Border(g, A((int)(70 + 185 * blink), Amber), 6);
                        DrawLogo(g, 72, ly, lr, 0, Amber);
                        Badge(g, Amber, Color.FromArgb(0x2B, 0x1F, 0x08), false);
                        Names(g, t, Cream, A(165, Cream));
                        break;
                    }
                    case St.Done:
                    {
                        long age = now - t.Since;
                        double flash = age >= 0 && age < DoneFlashMs ? 1.0 - (double)age / DoneFlashMs : 0;
                        double pulse = flash * (0.5 + 0.5 * Math.Cos(age / 130.0));
                        Background(g, Mix(Color.FromArgb(0x16, 0x4D, 0x31), Green, 0.45 * pulse), Mix(Color.FromArgb(0x08, 0x26, 0x17), Green, 0.25 * pulse));
                        Glow(g, 72, ly, 66, Green, (int)(95 + 120 * flash));
                        if (flash > 0)
                        {
                            float rr = (float)(26 + 95 * (1 - flash));
                            using (var pen = new Pen(A((int)(220 * flash), Cream), 5))
                                g.DrawEllipse(pen, 72 - rr, ly - rr, 2 * rr, 2 * rr);
                        }
                        Border(g, Green, 6);
                        DrawLogo(g, 72, ly, (float)(lr * (1 + 0.1 * pulse)), 0, Cream);
                        Badge(g, Green, Color.FromArgb(0x06, 0x24, 0x15), true);
                        Names(g, t, Color.White, A(190, Cream));
                        break;
                    }
                    default:
                        Background(g, BgTop, BgBottom);
                        DrawLogo(g, 72, ly, lr, 0, Orange);
                        Names(g, t, A(210, Cream), A(140, Cream));
                        break;
                }
            }
            return bmp;
        }

        public static string DataUri(Tile t, long now)
        {
            using (var bmp = Draw(t, now))
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
            }
        }

        static void SaveScaled(Tile t, int size, string path)
        {
            using (var src = Draw(t, 0))
            using (var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(dst))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, S, S, GraphicsUnit.Pixel);
                }
                dst.Save(path, ImageFormat.Png);
            }
        }

        static void SaveGlyph(int size, string path)
        {
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    DrawLogo(g, size / 2f, size / 2f, size * 0.47f, 0, Orange);
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }

        /// <summary>Static icons referenced by manifest.json.</summary>
        public static void WriteAssets(string dir)
        {
            Directory.CreateDirectory(dir);
            var logo = new Tile { Kind = TileKind.Logo };
            SaveScaled(logo, 256, Path.Combine(dir, "plugin.png"));
            SaveScaled(logo, 512, Path.Combine(dir, "plugin@2x.png"));
            SaveScaled(logo, 72, Path.Combine(dir, "key.png"));
            SaveScaled(logo, 144, Path.Combine(dir, "key@2x.png"));
            SaveGlyph(28, Path.Combine(dir, "category.png"));
            SaveGlyph(56, Path.Combine(dir, "category@2x.png"));
            SaveGlyph(20, Path.Combine(dir, "action.png"));
            SaveGlyph(40, Path.Combine(dir, "action@2x.png"));
        }

        /// <summary>One row of representative keys with rounded corners on a transparent background (README image).</summary>
        public static void WriteStrip(string path)
        {
            var tiles = new[]
            {
                new Tile { Kind = TileKind.Logo },
                new Tile { Kind = TileKind.Agent, State = St.Working, Name = "Refactor checkout flow" },
                new Tile { Kind = TileKind.Agent, State = St.Working, Name = "Explore", Sub = "checkout", Detail = "Read 0:42", IsSub = true },
                new Tile { Kind = TileKind.Agent, State = St.Waiting, Name = "Docker compose" },
                new Tile { Kind = TileKind.Agent, State = St.Done, Name = "Fix login bug in the auth module", Since = -100000 },
                new Tile { Kind = TileKind.More, More = 3 },
            };
            long[] times = { 0, 420, 1050, 480, 0, 0 };
            const int gap = 14;
            using (var sheet = new Bitmap(tiles.Length * S + (tiles.Length - 1) * gap, S, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(sheet))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    for (int i = 0; i < tiles.Length; i++)
                        using (var b = Draw(tiles[i], times[i]))
                        using (var brush = new TextureBrush(b))
                        using (var key = Rounded(0, 0, S, S, 20))
                        {
                            var saved = g.Save();
                            g.TranslateTransform(i * (S + gap), 0);
                            g.FillPath(brush, key);
                            g.Restore(saved);
                        }
                }
                sheet.Save(path, ImageFormat.Png);
            }
        }

        /// <summary>Contact sheet of every tile state, for checking the look without a device.</summary>
        public static void WritePreview(string path)
        {
            var rows = new List<Tile>
            {
                new Tile { Kind = TileKind.Logo },
                new Tile { Kind = TileKind.Dim },
                new Tile { Kind = TileKind.Agent, State = St.Working, Name = "payment-service" },
                new Tile { Kind = TileKind.Agent, State = St.Working, Name = "Explore", Sub = "payment-service", Detail = "Read 0:42", IsSub = true },
                new Tile { Kind = TileKind.Agent, State = St.Working, Name = "general-purpose", Sub = "docs-site", Detail = "WebSearch 12:05", IsSub = true },
                new Tile { Kind = TileKind.Agent, State = St.Waiting, Name = "Refactor checkout flow" },
                new Tile { Kind = TileKind.Agent, State = St.Done, Name = "reportGenerator", Since = 0 },
                new Tile { Kind = TileKind.Agent, State = St.Done, Name = "Fix login bug in the auth module", Since = -100000 },
                new Tile { Kind = TileKind.Agent, State = St.Done, Name = "Docker compose multi-user management", Since = -100000 },
                new Tile { Kind = TileKind.Agent, State = St.Done, Name = "general-purpose", Sub = "docs-site", IsSub = true, Since = -100000 },
                new Tile { Kind = TileKind.More, More = 3 },
            };
            long[] times = { 0, 250, 500, 900, 1300, 2600 };
            const int pad = 10;
            using (var sheet = new Bitmap(pad + times.Length * (S + pad), pad + rows.Count * (S + pad)))
            {
                using (var g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.Black);
                    for (int r = 0; r < rows.Count; r++)
                        for (int c = 0; c < times.Length; c++)
                            using (var b = Draw(rows[r], times[c]))
                                g.DrawImage(b, pad + c * (S + pad), pad + r * (S + pad), S, S);
                }
                sheet.Save(path, ImageFormat.Png);
            }
        }
    }
}
