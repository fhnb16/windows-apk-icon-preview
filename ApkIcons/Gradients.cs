using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace ApkIcons
{
    struct Stop
    {
        public float Offset;
        public Color Color;
    }

    /// <summary>
    /// Градиенты в стиле Android: за пределами отрезка тянется крайний цвет.
    /// GDI+ так не умеет (он повторяет градиент), поэтому отрезок удлиняется до границ фигуры.
    /// </summary>
    static class Gradients
    {
        public static void FillLinear(Graphics g, GraphicsPath path, PointF start, PointF end, List<Stop> stops)
        {
            float dx = end.X - start.X, dy = end.Y - start.Y, length2 = dx * dx + dy * dy;
            if (length2 < 1e-6f) { FillSolid(g, path, stops); return; }

            var t = Corners(path.GetBounds()).Select(p => ((p.X - start.X) * dx + (p.Y - start.Y) * dy) / length2).ToList();
            float from = Math.Min(0, t.Min()) - .01f, to = Math.Max(1, t.Max()) + .01f;

            using (var brush = new LinearGradientBrush(
                new PointF(start.X + dx * from, start.Y + dy * from),
                new PointF(start.X + dx * to, start.Y + dy * to), Color.Black, Color.White))
            {
                brush.InterpolationColors = Blend(stops.Select(s => new Stop { Color = s.Color, Offset = (s.Offset - from) / (to - from) }));
                g.FillPath(brush, path);
            }
        }

        public static void FillRadial(Graphics g, GraphicsPath path, PointF center, float radius, List<Stop> stops)
        {
            if (radius < 1e-3f) { FillSolid(g, path, stops); return; }

            float far = Corners(path.GetBounds()).Max(p => (float)Math.Sqrt(Math.Pow(p.X - center.X, 2) + Math.Pow(p.Y - center.Y, 2)));
            float outer = Math.Max(radius, far) * 1.02f;

            using (var circle = new GraphicsPath())
            {
                circle.AddEllipse(center.X - outer, center.Y - outer, outer * 2, outer * 2);
                using (var brush = new PathGradientBrush(circle))
                {
                    brush.CenterPoint = center;
                    // У PathGradientBrush 0 — это край, 1 — центр.
                    brush.InterpolationColors = Blend(stops.Select(s => new Stop { Color = s.Color, Offset = 1 - s.Offset * radius / outer }).Reverse());
                    g.FillPath(brush, path);
                }
            }
        }

        static void FillSolid(Graphics g, GraphicsPath path, List<Stop> stops)
        {
            using (var brush = new SolidBrush(stops[stops.Count - 1].Color)) g.FillPath(brush, path);
        }

        static ColorBlend Blend(IEnumerable<Stop> source)
        {
            var stops = source.ToList();
            // GDI+ требует, чтобы первая позиция была ровно 0, а последняя ровно 1.
            stops.Insert(0, new Stop { Offset = 0, Color = stops[0].Color });
            stops.Add(new Stop { Offset = 1, Color = stops[stops.Count - 1].Color });
            return new ColorBlend
            {
                Colors = stops.Select(s => s.Color).ToArray(),
                Positions = stops.Select(s => Math.Max(0, Math.Min(1, s.Offset))).ToArray()
            };
        }

        static PointF[] Corners(RectangleF r) => new[]
        {
            new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom), new PointF(r.Right, r.Bottom)
        };
    }
}
