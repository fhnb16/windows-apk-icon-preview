using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace ApkIcons
{
    /// <summary>
    /// Рисует drawable-ресурсы Android средствами GDI+: растровые картинки (PNG, WebP, JPEG),
    /// адаптивные значки, векторную графику, shape, inset, layer-list.
    /// </summary>
    sealed class IconRenderer
    {
        const int MaxDepth = 16;
        const int AnyDensity = 0xfffe, NoDensity = 0xffff;

        readonly ApkFile _apk;

        public IconRenderer(ApkFile apk) { _apk = apk; }

        public Bitmap Render(ResValue icon, int size)
        {
            // Рисуем с запасом и уменьшаем: так сглаживаются и края маски, и сам значок.
            int work = Math.Max(128, Math.Min(1024, size * 2));
            try
            {
                using (var big = NewCanvas(work))
                {
                    using (var g = NewGraphics(big))
                        Draw(g, icon, new RectangleF(0, 0, work, work), work / 72f, 0);
                    var result = NewCanvas(size);
                    using (var g = NewGraphics(result))
                        DrawImage(g, big, new RectangleF(0, 0, size, size));
                    return result;
                }
            }
            catch (Exception)
            {
                return null;    // битый или неподдерживаемый значок не должен ронять Проводник
            }
        }

        // ---------- drawable ----------

        /// <param name="dp">Сколько пикселей холста в одном dp.</param>
        void Draw(Graphics g, ResValue v, RectangleF r, float dp, int depth)
        {
            if (depth > MaxDepth) throw new InvalidDataException("Циклическая ссылка в ресурсах");

            if (v.IsColor)
            {
                using (var brush = new SolidBrush(Color.FromArgb((int)v.Data))) g.FillRectangle(brush, r);
            }
            else if (v.IsReference)
            {
                DrawFirstSupported(g, Candidates(v.Data), r, dp, depth);
            }
            else if (v.Type == ResValue.String && !string.IsNullOrEmpty(v.Text))
            {
                var data = _apk.Read(v.Text) ?? throw new FileNotFoundException(v.Text);
                if (IsXml(data)) DrawXml(g, XmlNode.Parse(data), r, dp, depth);
                else using (var image = ImageDecoder.Decode(data)) DrawImage(g, image, Fit(image, r));
            }
            else
            {
                throw new NotSupportedException("Неподдерживаемый тип ресурса " + v.Type);
            }
        }

        /// <summary>Пробует варианты ресурса от лучшего к худшему, пока один из них не нарисуется.</summary>
        void DrawFirstSupported(Graphics g, List<ResValue> candidates, RectangleF r, float dp, int depth)
        {
            if (candidates.Count == 0) throw new KeyNotFoundException("Ресурс не найден");
            for (int i = 0; ; i++)
            {
                // Каждый вариант рисуется на отдельном слое, чтобы неудачная попытка не оставила следов.
                var bounds = g.VisibleClipBounds;
                try
                {
                    using (var layer = new Bitmap((int)Math.Ceiling(bounds.Right), (int)Math.Ceiling(bounds.Bottom), PixelFormat.Format32bppPArgb))
                    {
                        using (var lg = NewGraphics(layer)) Draw(lg, candidates[i], r, dp, depth + 1);
                        g.DrawImage(layer, new Rectangle(0, 0, layer.Width, layer.Height), 0, 0, layer.Width, layer.Height, GraphicsUnit.Pixel);
                    }
                    return;
                }
                catch (Exception) when (i + 1 < candidates.Count) { }
            }
        }

        List<ResValue> Candidates(uint id)
        {
            switch (id)     // цвета из самого Android, на которые ссылаются чаще всего
            {
                case 0x0106000b: return new List<ResValue> { new ResValue { Type = 0x1c, Data = 0xffffffff } };
                case 0x0106000c: return new List<ResValue> { new ResValue { Type = 0x1c, Data = 0xff000000 } };
                case 0x0106000d: return new List<ResValue> { new ResValue { Type = 0x1c, Data = 0 } };
            }
            if (_apk.Resources == null) return new List<ResValue>();
            return _apk.Resources.Find(id)
                .OrderBy(c => c.Night)
                .ThenBy(c => c.Language != "")
                .ThenByDescending(c => c.Density == AnyDensity ? int.MaxValue : c.Density == NoDensity || c.Density == 0 ? 160 : c.Density)
                .ThenByDescending(c => c.Sdk)
                .Select(c => c.Value).ToList();
        }

        void DrawXml(Graphics g, XmlNode node, RectangleF r, float dp, int depth)
        {
            if (depth > MaxDepth) throw new InvalidDataException("Слишком глубокая вложенность");
            switch (node.Name)
            {
                case "adaptive-icon":
                    // Слои 108×108 dp, видна центральная часть 72×72 dp.
                    var state = g.Save();
                    using (var mask = RoundedRect(r, r.Width * 0.22f))
                    {
                        g.SetClip(mask, CombineMode.Intersect);
                        var layer = RectangleF.Inflate(r, r.Width / 4, r.Height / 4);
                        foreach (var part in new[] { "background", "foreground" })
                        {
                            var child = node.Child(part);
                            if (child != null) DrawContent(g, child, layer, layer.Width / 108f, depth + 1);
                        }
                    }
                    g.Restore(state);
                    break;

                case "vector":
                    DrawVector(g, node, r, depth);
                    break;

                case "animated-vector":
                case "bitmap":
                    DrawContent(g, node, r, dp, depth + 1);
                    break;

                case "inset":
                    DrawContent(g, node, Inset(r, node, dp, "inset"), dp, depth + 1);
                    break;

                case "layer-list":
                case "transition":
                    foreach (var item in node.Children.Where(c => c.Name == "item"))
                        DrawContent(g, item, Inset(r, item, dp, ""), dp, depth + 1);
                    break;

                case "selector":
                    var last = node.Children.LastOrDefault() ?? throw new InvalidDataException("Пустой selector");
                    DrawContent(g, last, r, dp, depth + 1);
                    break;

                case "color":
                    Draw(g, node.Attributes["color"], r, dp, depth + 1);
                    break;

                case "shape":
                    DrawShape(g, node, r, dp, depth);
                    break;

                default:
                    throw new NotSupportedException("<" + node.Name + ">");
            }
        }

        /// <summary>Содержимое-обёртка: либо ссылка в атрибуте, либо вложенный элемент.</summary>
        void DrawContent(Graphics g, XmlNode node, RectangleF r, float dp, int depth)
        {
            foreach (var name in new[] { "drawable", "src", "color" })
            {
                if (!node.Attributes.TryGetValue(name, out var v)) continue;
                Draw(g, v, r, dp, depth + 1);
                return;
            }
            if (node.Children.Count > 0) DrawXml(g, node.Children[0], r, dp, depth + 1);
        }

        static RectangleF Inset(RectangleF r, XmlNode n, float dp, string prefix)
        {
            float Side(string side, float total)
            {
                string name = prefix == "" ? side.ToLowerInvariant() : prefix + side;
                if (!n.Attributes.TryGetValue(name, out var v) && (prefix == "" || !n.Attributes.TryGetValue(prefix, out v))) return 0;
                return v.ToFloat() * (v.Type == ResValue.Fraction ? total : dp);
            }
            float left = Side("Left", r.Width), top = Side("Top", r.Height), right = Side("Right", r.Width), bottom = Side("Bottom", r.Height);
            return new RectangleF(r.X + left, r.Y + top, Math.Max(0, r.Width - left - right), Math.Max(0, r.Height - top - bottom));
        }

        void DrawShape(Graphics g, XmlNode node, RectangleF r, float dp, int depth)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var path = new GraphicsPath())
            {
                float radius = (node.Child("corners")?.Number("radius", 0) ?? 0) * dp;
                if (node.Number("shape", 0) == 1) path.AddEllipse(r);
                else if (radius > 0) using (var rounded = RoundedRect(r, radius)) path.AddPath(rounded, false);
                else path.AddRectangle(r);

                var gradient = node.Child("gradient");
                var solid = node.Child("solid");
                if (gradient != null)
                {
                    var stops = Stops(gradient, 1, depth);
                    var center = new PointF(r.X + r.Width * gradient.Number("centerX", .5f), r.Y + r.Height * gradient.Number("centerY", .5f));
                    if (gradient.Number("type", 0) == 1)
                    {
                        gradient.Attributes.TryGetValue("gradientRadius", out var gr);
                        float size = gr.ToFloat() * (gr.Type == ResValue.Fraction ? Math.Min(r.Width, r.Height) : dp);
                        Gradients.FillRadial(g, path, center, size, stops);
                    }
                    else
                    {
                        double a = gradient.Number("angle", 0) * Math.PI / 180;
                        float dx = (float)Math.Round(Math.Cos(a), 3), dy = (float)Math.Round(-Math.Sin(a), 3);
                        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                        Gradients.FillLinear(g, path,
                            new PointF(cx - Math.Sign(dx) * r.Width / 2, cy - Math.Sign(dy) * r.Height / 2),
                            new PointF(cx + Math.Sign(dx) * r.Width / 2, cy + Math.Sign(dy) * r.Height / 2), stops);
                    }
                }
                else if (solid != null)
                {
                    using (var brush = new SolidBrush(ResolveColor(solid.Attributes["color"], depth))) g.FillPath(brush, path);
                }
            }
        }

        // ---------- vector ----------

        void DrawVector(Graphics g, XmlNode node, RectangleF r, int depth)
        {
            float w = node.Number("viewportWidth", 0), h = node.Number("viewportHeight", 0);
            if (w <= 0 || h <= 0) throw new InvalidDataException("У vector не задан viewport");

            Color? tint = null;
            if (node.Attributes.TryGetValue("tint", out var t)) tint = ResolveColor(t, depth);

            var state = g.Save();
            g.IntersectClip(r);
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / w, r.Height / h);
            DrawGroup(g, node, node.Number("alpha", 1), tint, depth);
            g.Restore(state);
        }

        void DrawGroup(Graphics g, XmlNode group, float alpha, Color? tint, int depth)
        {
            if (depth > MaxDepth * 2) throw new InvalidDataException("Слишком глубокая вложенность");
            foreach (var node in group.Children)
            {
                switch (node.Name)
                {
                    case "group":
                        var state = g.Save();
                        float px = node.Number("pivotX", 0), py = node.Number("pivotY", 0);
                        float sx = node.Number("scaleX", 1), sy = node.Number("scaleY", 1);
                        if (sx != 0 && sy != 0)
                        {
                            g.TranslateTransform(px + node.Number("translateX", 0), py + node.Number("translateY", 0));
                            g.RotateTransform(node.Number("rotation", 0));
                            g.ScaleTransform(sx, sy);
                            g.TranslateTransform(-px, -py);
                            DrawGroup(g, node, alpha, tint, depth + 1);
                        }
                        g.Restore(state);
                        break;

                    case "clip-path":
                        using (var clip = PathOf(node)) g.SetClip(clip, CombineMode.Intersect);
                        break;

                    case "path":
                        using (var path = PathOf(node)) DrawPath(g, node, path, alpha, tint, depth);
                        break;
                }
            }
        }

        void DrawPath(Graphics g, XmlNode node, GraphicsPath path, float alpha, Color? tint, int depth)
        {
            if (path.PointCount < 2) return;

            if (node.Attributes.TryGetValue("fillColor", out var fill))
            {
                float a = alpha * node.Number("fillAlpha", 1);
                var gradient = ColorXml(fill, depth);
                if (gradient != null && gradient.Name == "gradient" && tint == null)
                {
                    var stops = Stops(gradient, a, depth);
                    float type = gradient.Number("type", 0);
                    if (type == 0)
                        Gradients.FillLinear(g, path,
                            new PointF(gradient.Number("startX", 0), gradient.Number("startY", 0)),
                            new PointF(gradient.Number("endX", 0), gradient.Number("endY", 0)), stops);
                    else if (type == 1)
                        Gradients.FillRadial(g, path,
                            new PointF(gradient.Number("centerX", 0), gradient.Number("centerY", 0)),
                            gradient.Number("gradientRadius", 0), stops);
                    else        // sweep в GDI+ нет: берём средний цвет
                        using (var brush = new SolidBrush(stops[stops.Count / 2].Color)) g.FillPath(brush, path);
                }
                else
                {
                    using (var brush = new SolidBrush(Tinted(ResolveColor(fill, depth), a, tint))) g.FillPath(brush, path);
                }
            }

            float width = node.Number("strokeWidth", 0);
            if (width > 0 && node.Attributes.TryGetValue("strokeColor", out var stroke))
            {
                using (var pen = new Pen(Tinted(ResolveColor(stroke, depth), alpha * node.Number("strokeAlpha", 1), tint), width))
                {
                    float cap = node.Number("strokeLineCap", 0), join = node.Number("strokeLineJoin", 0);
                    pen.StartCap = pen.EndCap = cap == 1 ? LineCap.Round : cap == 2 ? LineCap.Square : LineCap.Flat;
                    pen.LineJoin = join == 1 ? LineJoin.Round : join == 2 ? LineJoin.Bevel : LineJoin.Miter;
                    g.DrawPath(pen, path);
                }
            }
        }

        GraphicsPath PathOf(XmlNode node)
        {
            string data = null;
            if (node.Attributes.TryGetValue("pathData", out var v))
                data = v.IsReference ? _apk.Resources?.FindString(v, "") : v.Text;
            return PathData.Parse(data ?? "", node.Number("fillType", 0) == 1 ? FillMode.Alternate : FillMode.Winding);
        }

        // ---------- цвета ----------

        /// <summary>Если цвет задан XML-файлом или градиентом, возвращает корневой элемент этого XML.</summary>
        XmlNode ColorXml(ResValue v, int depth)
        {
            for (int i = 0; i < MaxDepth && v.IsReference; i++)
            {
                var c = Candidates(v.Data);
                if (c.Count == 0) return null;
                v = c[0];
            }
            if (v.Type != ResValue.String || string.IsNullOrEmpty(v.Text) || v.Text[0] == '#') return null;
            var data = _apk.Read(v.Text);
            return data != null && IsXml(data) ? XmlNode.Parse(data) : null;
        }

        Color ResolveColor(ResValue v, int depth)
        {
            if (depth > MaxDepth * 2) throw new InvalidDataException("Циклическая ссылка на цвет");
            if (v.IsColor) return Color.FromArgb((int)v.Data);
            if (v.IsReference)
            {
                var c = Candidates(v.Data);
                if (c.Count > 0) return ResolveColor(c[0], depth + 1);
            }
            var xml = ColorXml(v, depth);
            if (xml != null && xml.Name == "selector" && xml.Children.Count > 0)
            {
                var item = xml.Children[xml.Children.Count - 1];
                return Tinted(ResolveColor(item.Attributes["color"], depth + 1), item.Number("alpha", 1), null);
            }
            if (xml != null && xml.Name == "gradient") return Stops(xml, 1, depth + 1)[0].Color;
            throw new NotSupportedException("Не удалось определить цвет");
        }

        List<Stop> Stops(XmlNode gradient, float alpha, int depth)
        {
            var stops = gradient.Children.Where(c => c.Name == "item").Select(c => new Stop
            {
                Offset = Math.Max(0, Math.Min(1, c.Number("offset", 0))),
                Color = Tinted(ResolveColor(c.Attributes["color"], depth + 1), alpha, null)
            }).OrderBy(s => s.Offset).ToList();

            if (stops.Count == 0)
            {
                var names = new[] { "startColor", "centerColor", "endColor" }.Where(gradient.Has).ToList();
                for (int i = 0; i < names.Count; i++)
                    stops.Add(new Stop
                    {
                        Offset = names[i] == "startColor" ? 0 : names[i] == "endColor" ? 1 : .5f,
                        Color = Tinted(ResolveColor(gradient.Attributes[names[i]], depth + 1), alpha, null)
                    });
            }
            if (stops.Count == 0) throw new InvalidDataException("Градиент без цветов");
            return stops;
        }

        static Color Tinted(Color c, float alpha, Color? tint)
        {
            if (tint != null) { alpha *= tint.Value.A / 255f; c = Color.FromArgb(c.A, tint.Value); }
            return Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(c.A * alpha))), c);
        }

        // ---------- вспомогательное ----------

        static bool IsXml(byte[] b) => b.Length > 8 && b[0] == 3 && b[1] == 0;

        static Bitmap NewCanvas(int size) => new Bitmap(size, size, PixelFormat.Format32bppPArgb);

        static Graphics NewGraphics(Image image)
        {
            var g = Graphics.FromImage(image);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            return g;
        }

        static RectangleF Fit(Image image, RectangleF r)
        {
            float scale = Math.Min(r.Width / image.Width, r.Height / image.Height);
            float w = image.Width * scale, h = image.Height * scale;
            return new RectangleF(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
        }

        static void DrawImage(Graphics g, Image image, RectangleF r)
        {
            using (var attributes = new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);    // без полупрозрачной каймы по краям
                g.DrawImage(image,
                    new[] { r.Location, new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom) },
                    new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, attributes);
            }
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
