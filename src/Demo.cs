using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace ClaudeAgents
{
    /// <summary>
    /// Renders PNG frames of a simulated Stream Deck playing a scripted scenario.
    /// tools/make_gif.py turns them into the animations shown in the README.
    /// </summary>
    static class Demo
    {
        class Actor
        {
            public string Name;
            public int Parent = -1;             // index of the parent session, -1 for a session
            public long Start, Done, Gone;      // starts working, finishes (green), key is freed
            public long WaitFrom = -1, WaitTo = -1;
        }

        const int Key = 96, Gap = 24, Pad = 44, Margin = 22, CaptionHeight = 62, FrameMs = 100;
        const long Total = 16400;
        static readonly string[] Tools = { "Read", "Grep", "Bash", "Edit", "Glob" };

        static List<Actor> Script()
        {
            return new List<Actor>
            {
                new Actor { Name = "Refactor checkout flow", Start = 1200, Done = 11800, Gone = 14400 },
                new Actor { Name = "Explore", Parent = 0, Start = 2200, Done = 6200, Gone = 8200 },
                new Actor { Name = "general-purpose", Parent = 0, Start = 2800, Done = 7400, Gone = 9400 },
                new Actor { Name = "Plan", Parent = 0, Start = 3400, Done = 8600, Gone = 10600 },
                new Actor { Name = "Fix login bug in the auth module", Start = 4200, WaitFrom = 8000, WaitTo = 9800, Done = 12800, Gone = 15400 },
                new Actor { Name = "Explore", Parent = 4, Start = 5000, Done = 10400, Gone = 12400 },
                new Actor { Name = "general-purpose", Parent = 4, Start = 5600, Done = 11200, Gone = 13200 },
            };
        }

        static string Caption(long t)
        {
            if (t < 1200) return "Idle: one Claude key, spare keys stay dim";
            if (t < 2200) return "A session starts working";
            if (t < 6200) return "Each subagent gets its own key";
            if (t < 8000) return "Finished subagents flash green, then free their key";
            if (t < 9800) return "Amber: an agent is waiting for your permission";
            if (t < 11800) return "It carries on once you answer";
            if (t < 14000) return "Green: the session is done";
            return "Press a key to jump to Claude and clear it";
        }

        public static void Write(string dir, int cols, int rows, int agentKeys)
        {
            Directory.CreateDirectory(dir);
            var actors = Script();
            int deckW = Pad * 2 + cols * Key + (cols - 1) * Gap, deckH = Pad * 2 + rows * Key + (rows - 1) * Gap;
            int width = deckW + 2 * Margin, height = deckH + 2 * Margin + CaptionHeight;
            int n = 0;
            for (long t = 0; t < Total; t += FrameMs, n++)
            {
                using (var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.TextRenderingHint = TextRenderingHint.AntiAlias;
                        g.Clear(Color.FromArgb(0x0D, 0x11, 0x17));
                        DrawDeck(g, Margin, Margin, deckW, deckH);

                        // Same assignment rules as the real plugin: sessions in start order, each followed by its subagents.
                        var visible = new List<int>();
                        for (int i = 0; i < actors.Count; i++)
                        {
                            if (actors[i].Parent >= 0) continue;
                            if (Shown(actors[i], t)) visible.Add(i);
                            for (int j = 0; j < actors.Count; j++)
                                if (actors[j].Parent == i && Shown(actors[j], t)) visible.Add(j);
                        }
                        bool overflow = visible.Count > agentKeys;

                        for (int k = 0; k < cols * rows; k++)
                        {
                            float x = Margin + Pad + (k % cols) * (Key + Gap), y = Margin + Pad + (k / cols) * (Key + Gap);
                            Tile tile = null;
                            bool pressed = false;
                            if (k < agentKeys)
                            {
                                if (visible.Count == 0) tile = new Tile { Kind = k == 0 ? TileKind.Logo : TileKind.Dim };
                                else if (overflow && k == agentKeys - 1 && agentKeys > 1) tile = new Tile { Kind = TileKind.More, More = visible.Count - (agentKeys - 1) };
                                else if (k < visible.Count)
                                {
                                    Actor a = actors[visible[k]];
                                    tile = TileFor(a, actors, visible[k], t);
                                    pressed = a.Parent < 0 && t >= a.Gone - 400;
                                }
                                else tile = new Tile { Kind = TileKind.Dim };
                            }
                            DrawKey(g, x, y, tile, t, pressed);
                        }

                        using (var f = new Font("Segoe UI Semibold", 23, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var b = new SolidBrush(Color.FromArgb(0xC9, 0xD1, 0xD9)))
                            g.DrawString(Caption(t), f, b, new RectangleF(0, Margin + deckH + 6, width, CaptionHeight), sf);
                    }
                    bmp.Save(Path.Combine(dir, "frame_" + n.ToString("0000") + ".png"), ImageFormat.Png);
                }
            }
        }

        static bool Shown(Actor a, long t)
        {
            return t >= a.Start && t < a.Gone;
        }

        static Tile TileFor(Actor a, List<Actor> all, int index, long t)
        {
            var tile = new Tile { Kind = TileKind.Agent, Name = a.Name, IsSub = a.Parent >= 0, State = St.Working, Since = a.Start };
            if (t >= a.Done) { tile.State = St.Done; tile.Since = a.Done; }
            else if (a.WaitFrom >= 0 && t >= a.WaitFrom && t < a.WaitTo) tile.State = St.Waiting;
            if (tile.IsSub)
            {
                tile.Sub = all[a.Parent].Name;
                if (tile.State != St.Done)
                {
                    long secs = (t - a.Start) / 1000;
                    tile.Detail = Tools[(int)(((t - a.Start) / 1300 + index) % Tools.Length)] + " " + (secs / 60) + ":" + (secs % 60).ToString("00");
                }
            }
            return tile;
        }

        static void DrawDeck(Graphics g, float x, float y, float w, float h)
        {
            using (var body = Render.Rounded(x, y, w, h, 38))
            {
                // Flat colours on purpose: a GIF palette turns large dark gradients into visible bands.
                using (var b = new SolidBrush(Color.FromArgb(0x24, 0x24, 0x27)))
                    g.FillPath(b, body);
                using (var pen = new Pen(Color.FromArgb(0x45, 0x45, 0x4A), 2)) g.DrawPath(pen, body);
            }
        }

        static void DrawKey(Graphics g, float x, float y, Tile tile, long t, bool pressed)
        {
            // The well the key sits in.
            using (var well = Render.Rounded(x - 5, y - 5, Key + 10, Key + 10, 18))
            using (var b = new SolidBrush(Color.FromArgb(0x0B, 0x0B, 0x0C)))
                g.FillPath(b, well);

            using (var shape = Render.Rounded(0, 0, Key, Key, 14))
            {
                var saved = g.Save();
                g.TranslateTransform(x, y);
                if (tile == null)
                {
                    using (var b = new SolidBrush(Color.FromArgb(0x16, 0x16, 0x18)))
                        g.FillPath(b, shape);
                }
                else
                {
                    using (var full = Render.Draw(tile, t))
                    using (var small = new Bitmap(Key, Key, PixelFormat.Format32bppArgb))
                    {
                        using (var sg = Graphics.FromImage(small))
                        {
                            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            sg.DrawImage(full, new Rectangle(0, 0, Key, Key), 0, 0, full.Width, full.Height, GraphicsUnit.Pixel);
                        }
                        using (var brush = new TextureBrush(small)) g.FillPath(brush, shape);
                    }
                    if (pressed)
                    {
                        using (var b = new SolidBrush(Color.FromArgb(70, Color.White))) g.FillPath(b, shape);
                        using (var pen = new Pen(Color.FromArgb(230, Color.White), 4)) g.DrawPath(pen, shape);
                    }
                }
                g.Restore(saved);
            }
        }
    }
}
