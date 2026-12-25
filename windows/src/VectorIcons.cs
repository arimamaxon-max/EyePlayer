using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace FrostEyePlayer
{
    public enum VectorIconType
    {
        None = 0,
        Play = 1,
        Pause = 2,
        Prev = 3,
        Next = 4,
        Loop = 5,
        Shuffle = 6,
        Snowflake = 7,
        StarOutline = 8,
        StarFilled = 9,
        Eye = 10,
        Settings = 11,
        Search = 12,
        User = 13,
        VolumeHigh = 14,
        VolumeLow = 15,
        VolumeMute = 16,
        Minimize = 17,
        Tray = 18,
        Close = 19,
        Refresh = 20,
        Trash = 21,
        FlameCrimson = 22,
        ClearX = 23,
        MiniPlayer = 24,
        Expand = 25,
        Sliders = 26,
        Moon = 27,
        Plus = 28,
        BackArrow = 29,
        Clock = 30,
        Lyrics = 31,
        Download = 32,
        Headphones = 33,
        Heart = 34,
        ChevronRight = 35,
        MusicNote = 36,
        Maximize = 37,
        Restore = 38
    }

    public static class VectorIcons
    {
        public static void Draw(Graphics g, VectorIconType icon, RectangleF bounds, Color color, float strokeWidth)
        {
            if (icon == VectorIconType.None) return;

            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float cx = bounds.X + bounds.Width * 0.5f;
            float cy = bounds.Y + bounds.Height * 0.5f;
            float r = Math.Min(bounds.Width, bounds.Height) * 0.40f;
            if (r < 2f) r = 2f;

            using (Pen pen = new Pen(color, strokeWidth))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (icon)
                {
                    case VectorIconType.Play:
                        {
                            float ox = r * 0.14f;
                            PointF[] tri = new PointF[]
                            {
                                new PointF(cx - r * 0.65f + ox, cy - r * 0.85f),
                                new PointF(cx + r * 0.90f + ox, cy),
                                new PointF(cx - r * 0.65f + ox, cy + r * 0.85f)
                            };
                            g.FillPolygon(brush, tri);
                            break;
                        }
                    case VectorIconType.Pause:
                        {
                            float bw = Math.Max(2f, r * 0.36f);
                            float bh = r * 1.45f;
                            float gap = r * 0.28f;
                            g.FillRectangle(brush, cx - gap - bw, cy - bh * 0.5f, bw, bh);
                            g.FillRectangle(brush, cx + gap, cy - bh * 0.5f, bw, bh);
                            break;
                        }
                    case VectorIconType.Prev:
                        {
                            float barW = Math.Max(1.8f, r * 0.22f);
                            g.FillRectangle(brush, cx - r * 0.85f, cy - r * 0.72f, barW, r * 1.44f);
                            PointF[] tri = new PointF[]
                            {
                                new PointF(cx + r * 0.80f, cy - r * 0.72f),
                                new PointF(cx - r * 0.42f, cy),
                                new PointF(cx + r * 0.80f, cy + r * 0.72f)
                            };
                            g.FillPolygon(brush, tri);
                            break;
                        }
                    case VectorIconType.Next:
                        {
                            float barW = Math.Max(1.8f, r * 0.22f);
                            g.FillRectangle(brush, cx + r * 0.85f - barW, cy - r * 0.72f, barW, r * 1.44f);
                            PointF[] tri = new PointF[]
                            {
                                new PointF(cx - r * 0.80f, cy - r * 0.72f),
                                new PointF(cx + r * 0.42f, cy),
                                new PointF(cx - r * 0.80f, cy + r * 0.72f)
                            };
                            g.FillPolygon(brush, tri);
                            break;
                        }
                    case VectorIconType.Loop:
                        {
                            RectangleF arcRect = new RectangleF(cx - r * 0.88f, cy - r * 0.62f, r * 1.76f, r * 1.24f);
                            g.DrawArc(pen, arcRect, 195, 145);
                            g.DrawArc(pen, arcRect, 15, 145);
                            float ax1 = cx + r * 0.78f;
                            float ay1 = cy - r * 0.34f;
                            g.DrawLine(pen, ax1 - r * 0.32f, ay1 - r * 0.04f, ax1, ay1);
                            g.DrawLine(pen, ax1 - r * 0.04f, ay1 - r * 0.32f, ax1, ay1);
                            float ax2 = cx - r * 0.78f;
                            float ay2 = cy + r * 0.34f;
                            g.DrawLine(pen, ax2 + r * 0.32f, ay2 + r * 0.04f, ax2, ay2);
                            g.DrawLine(pen, ax2 + r * 0.04f, ay2 + r * 0.32f, ax2, ay2);
                            break;
                        }
                    case VectorIconType.Shuffle:
                        {
                            g.DrawBezier(pen,
                                new PointF(cx - r * 0.9f, cy + r * 0.50f),
                                new PointF(cx - r * 0.1f, cy + r * 0.50f),
                                new PointF(cx + r * 0.1f, cy - r * 0.50f),
                                new PointF(cx + r * 0.85f, cy - r * 0.50f));
                            g.DrawBezier(pen,
                                new PointF(cx - r * 0.9f, cy - r * 0.50f),
                                new PointF(cx - r * 0.1f, cy - r * 0.50f),
                                new PointF(cx + r * 0.1f, cy + r * 0.50f),
                                new PointF(cx + r * 0.85f, cy + r * 0.50f));
                            g.DrawLine(pen, cx + r * 0.55f, cy - r * 0.78f, cx + r * 0.90f, cy - r * 0.50f);
                            g.DrawLine(pen, cx + r * 0.55f, cy - r * 0.22f, cx + r * 0.90f, cy - r * 0.50f);
                            g.DrawLine(pen, cx + r * 0.55f, cy + r * 0.22f, cx + r * 0.90f, cy + r * 0.50f);
                            g.DrawLine(pen, cx + r * 0.55f, cy + r * 0.78f, cx + r * 0.90f, cy + r * 0.50f);
                            break;
                        }
                    case VectorIconType.Snowflake:
                        {
                            for (int i = 0; i < 3; i++)
                            {
                                double ang = i * Math.PI / 3.0;
                                float dx = (float)Math.Cos(ang) * r * 0.92f;
                                float dy = (float)Math.Sin(ang) * r * 0.92f;
                                g.DrawLine(pen, cx - dx, cy - dy, cx + dx, cy + dy);

                                double b1 = ang + 0.55;
                                double b2 = ang - 0.55;
                                float tip = r * 0.34f;
                                float px1 = cx + dx * 0.62f;
                                float py1 = cy + dy * 0.62f;
                                g.DrawLine(pen, px1, py1, px1 + (float)Math.Cos(b1) * tip, py1 + (float)Math.Sin(b1) * tip);
                                g.DrawLine(pen, px1, py1, px1 + (float)Math.Cos(b2) * tip, py1 + (float)Math.Sin(b2) * tip);

                                float px2 = cx - dx * 0.62f;
                                float py2 = cy - dy * 0.62f;
                                g.DrawLine(pen, px2, py2, px2 - (float)Math.Cos(b1) * tip, py2 - (float)Math.Sin(b1) * tip);
                                g.DrawLine(pen, px2, py2, px2 - (float)Math.Cos(b2) * tip, py2 - (float)Math.Sin(b2) * tip);
                            }
                            break;
                        }
                    case VectorIconType.StarOutline:
                    case VectorIconType.StarFilled:
                        {
                            PointF[] pts = new PointF[10];
                            double rot = -Math.PI / 2.0;
                            double step = Math.PI / 5.0;
                            float outer = r * 0.98f;
                            float inner = r * 0.42f;
                            for (int i = 0; i < 10; i++)
                            {
                                float rad = (i % 2 == 0) ? outer : inner;
                                pts[i] = new PointF(
                                    cx + (float)Math.Cos(rot + i * step) * rad,
                                    cy + (float)Math.Sin(rot + i * step) * rad);
                            }
                            if (icon == VectorIconType.StarFilled) g.FillPolygon(brush, pts);
                            else g.DrawPolygon(pen, pts);
                            break;
                        }
                    case VectorIconType.Eye:
                        {
                            using (GraphicsPath eyePath = new GraphicsPath())
                            {
                                eyePath.AddBezier(
                                    new PointF(cx - r * 1.05f, cy),
                                    new PointF(cx - r * 0.45f, cy - r * 0.85f),
                                    new PointF(cx + r * 0.45f, cy - r * 0.85f),
                                    new PointF(cx + r * 1.05f, cy));
                                eyePath.AddBezier(
                                    new PointF(cx + r * 1.05f, cy),
                                    new PointF(cx + r * 0.45f, cy + r * 0.85f),
                                    new PointF(cx - r * 0.45f, cy + r * 0.85f),
                                    new PointF(cx - r * 1.05f, cy));
                                g.DrawPath(pen, eyePath);
                            }
                            g.FillEllipse(brush, cx - r * 0.34f, cy - r * 0.34f, r * 0.68f, r * 0.68f);
                            break;
                        }
                    case VectorIconType.Settings:
                        {
                            float innerR = r * 0.42f;
                            g.DrawEllipse(pen, cx - innerR, cy - innerR, innerR * 2f, innerR * 2f);
                            float outerR = r * 0.72f;
                            g.DrawEllipse(pen, cx - outerR, cy - outerR, outerR * 2f, outerR * 2f);
                            for (int i = 0; i < 8; i++)
                            {
                                double a = i * Math.PI / 4.0;
                                float x1 = cx + (float)Math.Cos(a) * (r * 0.72f);
                                float y1 = cy + (float)Math.Sin(a) * (r * 0.72f);
                                float x2 = cx + (float)Math.Cos(a) * (r * 0.98f);
                                float y2 = cy + (float)Math.Sin(a) * (r * 0.98f);
                                g.DrawLine(pen, x1, y1, x2, y2);
                            }
                            break;
                        }
                    case VectorIconType.Search:
                        {
                            float cr = r * 0.58f;
                            float ox = cx - r * 0.16f;
                            float oy = cy - r * 0.16f;
                            g.DrawEllipse(pen, ox - cr, oy - cr, cr * 2f, cr * 2f);
                            g.DrawLine(pen, ox + cr * 0.72f, oy + cr * 0.72f, cx + r * 0.88f, cy + r * 0.88f);
                            break;
                        }
                    case VectorIconType.User:
                        {
                            float hr = r * 0.36f;
                            g.DrawEllipse(pen, cx - hr, cy - r * 0.80f, hr * 2f, hr * 2f);
                            RectangleF bodyArc = new RectangleF(cx - r * 0.76f, cy + r * 0.04f, r * 1.52f, r * 1.25f);
                            g.DrawArc(pen, bodyArc, 195, 150);
                            break;
                        }
                    case VectorIconType.VolumeHigh:
                    case VectorIconType.VolumeLow:
                    case VectorIconType.VolumeMute:
                        {
                            PointF[] cone = new PointF[]
                            {
                                new PointF(cx - r * 0.88f, cy - r * 0.30f),
                                new PointF(cx - r * 0.45f, cy - r * 0.30f),
                                new PointF(cx + r * 0.04f, cy - r * 0.72f),
                                new PointF(cx + r * 0.04f, cy + r * 0.72f),
                                new PointF(cx - r * 0.45f, cy + r * 0.30f),
                                new PointF(cx - r * 0.88f, cy + r * 0.30f)
                            };
                            g.FillPolygon(brush, cone);
                            if (icon == VectorIconType.VolumeLow || icon == VectorIconType.VolumeHigh)
                            {
                                g.DrawArc(pen, cx - r * 0.15f, cy - r * 0.44f, r * 0.70f, r * 0.88f, -55, 110);
                            }
                            if (icon == VectorIconType.VolumeHigh)
                            {
                                g.DrawArc(pen, cx - r * 0.06f, cy - r * 0.78f, r * 1.05f, r * 1.56f, -55, 110);
                            }
                            if (icon == VectorIconType.VolumeMute)
                            {
                                g.DrawLine(pen, cx + r * 0.32f, cy - r * 0.34f, cx + r * 0.86f, cy + r * 0.34f);
                                g.DrawLine(pen, cx + r * 0.86f, cy - r * 0.34f, cx + r * 0.32f, cy + r * 0.34f);
                            }
                            break;
                        }
                    case VectorIconType.Minimize:
                        {
                            g.DrawLine(pen, cx - r * 0.72f, cy + r * 0.25f, cx + r * 0.72f, cy + r * 0.25f);
                            break;
                        }
                    case VectorIconType.Maximize:
                        {
                            float s = r * 0.64f;
                            g.DrawRectangle(pen, cx - s, cy - s, s * 2f, s * 2f);
                            break;
                        }
                    case VectorIconType.Restore:
                        {
                            float s = r * 0.50f;
                            g.DrawRectangle(pen, cx - s - r * 0.14f, cy - s + r * 0.14f, s * 2f, s * 2f);
                            g.DrawLine(pen, cx - s + r * 0.14f, cy - s - r * 0.14f, cx + s + r * 0.14f, cy - s - r * 0.14f);
                            g.DrawLine(pen, cx + s + r * 0.14f, cy - s - r * 0.14f, cx + s + r * 0.14f, cy + s - r * 0.14f);
                            break;
                        }
                    case VectorIconType.Tray:
                        {
                            g.DrawLine(pen, cx - r * 0.62f, cy - r * 0.22f, cx, cy + r * 0.42f);
                            g.DrawLine(pen, cx + r * 0.62f, cy - r * 0.22f, cx, cy + r * 0.42f);
                            g.DrawLine(pen, cx - r * 0.68f, cy + r * 0.65f, cx + r * 0.68f, cy + r * 0.65f);
                            break;
                        }
                    case VectorIconType.Close:
                    case VectorIconType.ClearX:
                        {
                            float s = icon == VectorIconType.ClearX ? r * 0.55f : r * 0.66f;
                            g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                            g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
                            break;
                        }
                    case VectorIconType.Refresh:
                        {
                            RectangleF arc = new RectangleF(cx - r * 0.76f, cy - r * 0.76f, r * 1.52f, r * 1.52f);
                            g.DrawArc(pen, arc, -45, 285);
                            float ax = cx + r * 0.54f;
                            float ay = cy - r * 0.54f;
                            g.DrawLine(pen, ax - r * 0.40f, ay, ax, ay);
                            g.DrawLine(pen, ax, ay - r * 0.40f, ax, ay);
                            break;
                        }
                    case VectorIconType.Trash:
                        {
                            g.DrawLine(pen, cx - r * 0.72f, cy - r * 0.55f, cx + r * 0.72f, cy - r * 0.55f);
                            g.DrawLine(pen, cx - r * 0.28f, cy - r * 0.80f, cx + r * 0.28f, cy - r * 0.80f);
                            g.DrawRectangle(pen, cx - r * 0.52f, cy - r * 0.48f, r * 1.04f, r * 1.25f);
                            break;
                        }
                    case VectorIconType.FlameCrimson:
                        {
                            using (GraphicsPath fp = new GraphicsPath())
                            {
                                fp.AddBezier(
                                    new PointF(cx, cy - r * 0.95f),
                                    new PointF(cx + r * 0.85f, cy - r * 0.15f),
                                    new PointF(cx + r * 0.75f, cy + r * 0.90f),
                                    new PointF(cx, cy + r * 0.90f));
                                fp.AddBezier(
                                    new PointF(cx, cy + r * 0.90f),
                                    new PointF(cx - r * 0.75f, cy + r * 0.90f),
                                    new PointF(cx - r * 0.80f, cy - r * 0.15f),
                                    new PointF(cx, cy - r * 0.95f));
                                g.FillPath(brush, fp);
                            }
                            break;
                        }
                    case VectorIconType.MiniPlayer:
                        {
                            Rectangle outer = new Rectangle((int)Math.Round(cx - r * 0.95f), (int)Math.Round(cy - r * 0.76f),
                                Math.Max(4, (int)Math.Round(r * 1.90f)), Math.Max(4, (int)Math.Round(r * 1.52f)));
                            using (GraphicsPath gp = FrostPaintHelper.CreateRoundedPath(outer, 2))
                            {
                                g.DrawPath(pen, gp);
                            }
                            g.FillRectangle(brush, cx + r * 0.05f, cy + r * 0.02f, r * 0.68f, r * 0.50f);
                            break;
                        }
                    case VectorIconType.Expand:
                        {
                            // Top-right outward arrow
                            g.DrawLine(pen, cx + r * 0.16f, cy - r * 0.16f, cx + r * 0.82f, cy - r * 0.82f);
                            g.DrawLine(pen, cx + r * 0.34f, cy - r * 0.82f, cx + r * 0.82f, cy - r * 0.82f);
                            g.DrawLine(pen, cx + r * 0.82f, cy - r * 0.82f, cx + r * 0.82f, cy - r * 0.34f);
                            // Bottom-left outward arrow
                            g.DrawLine(pen, cx - r * 0.16f, cy + r * 0.16f, cx - r * 0.82f, cy + r * 0.82f);
                            g.DrawLine(pen, cx - r * 0.34f, cy + r * 0.82f, cx - r * 0.82f, cy + r * 0.82f);
                            g.DrawLine(pen, cx - r * 0.82f, cy + r * 0.82f, cx - r * 0.82f, cy + r * 0.34f);
                            break;
                        }
                    case VectorIconType.Sliders:
                        {
                            float[] xs = new float[] { cx - r * 0.62f, cx, cx + r * 0.62f };
                            float[] knobs = new float[] { cy - r * 0.25f, cy + r * 0.28f, cy - r * 0.18f };
                            for (int i = 0; i < 3; i++)
                            {
                                g.DrawLine(pen, xs[i], cy - r * 0.80f, xs[i], cy + r * 0.80f);
                                float kr = Math.Max(1.8f, r * 0.20f);
                                g.FillEllipse(brush, xs[i] - kr, knobs[i] - kr, kr * 2f, kr * 2f);
                            }
                            break;
                        }
                    case VectorIconType.Moon:
                        {
                            using (GraphicsPath moonPath = new GraphicsPath())
                            {
                                moonPath.AddArc(cx - r * 0.85f, cy - r * 0.85f, r * 1.70f, r * 1.70f, 35, 250);
                                moonPath.AddArc(cx - r * 0.38f, cy - r * 0.92f, r * 1.48f, r * 1.48f, 258, -192);
                                moonPath.CloseFigure();
                                g.DrawPath(pen, moonPath);
                            }
                            break;
                        }
                    case VectorIconType.Plus:
                        {
                            g.DrawLine(pen, cx - r * 0.72f, cy, cx + r * 0.72f, cy);
                            g.DrawLine(pen, cx, cy - r * 0.72f, cx, cy + r * 0.72f);
                            break;
                        }
                    case VectorIconType.BackArrow:
                        {
                            g.DrawLine(pen, cx + r * 0.76f, cy, cx - r * 0.76f, cy);
                            g.DrawLine(pen, cx - r * 0.20f, cy - r * 0.56f, cx - r * 0.76f, cy);
                            g.DrawLine(pen, cx - r * 0.20f, cy + r * 0.56f, cx - r * 0.76f, cy);
                            break;
                        }
                    case VectorIconType.Clock:
                        {
                            g.DrawEllipse(pen, cx - r * 0.84f, cy - r * 0.84f, r * 1.68f, r * 1.68f);
                            g.DrawLine(pen, cx, cy - r * 0.48f, cx, cy);
                            g.DrawLine(pen, cx, cy, cx + r * 0.36f, cy + r * 0.22f);
                            break;
                        }
                    case VectorIconType.Lyrics:
                        {
                            g.DrawLine(pen, cx - r * 0.78f, cy - r * 0.56f, cx + r * 0.78f, cy - r * 0.56f);
                            g.DrawLine(pen, cx - r * 0.78f, cy - r * 0.08f, cx + r * 0.52f, cy - r * 0.08f);
                            g.DrawLine(pen, cx - r * 0.78f, cy + r * 0.40f, cx + r * 0.78f, cy + r * 0.40f);
                            g.DrawLine(pen, cx - r * 0.78f, cy + r * 0.84f, cx + r * 0.28f, cy + r * 0.84f);
                            break;
                        }
                    case VectorIconType.Download:
                        {
                            g.DrawLine(pen, cx, cy - r * 0.78f, cx, cy + r * 0.44f);
                            g.DrawLine(pen, cx - r * 0.46f, cy - r * 0.02f, cx, cy + r * 0.46f);
                            g.DrawLine(pen, cx + r * 0.46f, cy - r * 0.02f, cx, cy + r * 0.46f);
                            g.DrawLine(pen, cx - r * 0.76f, cy + r * 0.78f, cx + r * 0.76f, cy + r * 0.78f);
                            break;
                        }
                    case VectorIconType.Headphones:
                        {
                            g.DrawArc(pen, cx - r * 0.78f, cy - r * 0.82f, r * 1.56f, r * 1.48f, 180, 180);
                            g.DrawRectangle(pen, cx - r * 0.86f, cy - r * 0.08f, r * 0.36f, r * 0.82f);
                            g.DrawRectangle(pen, cx + r * 0.50f, cy - r * 0.08f, r * 0.36f, r * 0.82f);
                            break;
                        }
                    case VectorIconType.Heart:
                        {
                            using (GraphicsPath hp = new GraphicsPath())
                            {
                                float w = r * 1.02f;
                                float top = cy - r * 0.28f;
                                hp.AddBezier(cx, cy + r * 0.82f, cx - w * 1.18f, cy + r * 0.16f, cx - w * 1.04f, top - r * 0.66f, cx, top - r * 0.08f);
                                hp.AddBezier(cx, top - r * 0.08f, cx + w * 1.04f, top - r * 0.66f, cx + w * 1.18f, cy + r * 0.16f, cx, cy + r * 0.82f);
                                hp.CloseFigure();
                                g.DrawPath(pen, hp);
                            }
                            break;
                        }
                    case VectorIconType.ChevronRight:
                        {
                            g.DrawLine(pen, cx - r * 0.28f, cy - r * 0.64f, cx + r * 0.38f, cy);
                            g.DrawLine(pen, cx + r * 0.38f, cy, cx - r * 0.28f, cy + r * 0.64f);
                            break;
                        }
                    case VectorIconType.MusicNote:
                        {
                            g.FillEllipse(brush, cx - r * 0.82f, cy + r * 0.22f, r * 0.62f, r * 0.50f);
                            g.FillEllipse(brush, cx + r * 0.14f, cy + r * 0.06f, r * 0.62f, r * 0.50f);
                            g.DrawLine(pen, cx - r * 0.24f, cy + r * 0.44f, cx - r * 0.24f, cy - r * 0.68f);
                            g.DrawLine(pen, cx + r * 0.72f, cy + r * 0.28f, cx + r * 0.72f, cy - r * 0.84f);
                            g.DrawLine(pen, cx - r * 0.24f, cy - r * 0.68f, cx + r * 0.72f, cy - r * 0.84f);
                            break;
                        }
                }
            }

            g.SmoothingMode = oldMode;
        }
    }
}
