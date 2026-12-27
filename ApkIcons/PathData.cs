using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;

namespace ApkIcons
{
    /// <summary>Разбор android:pathData (синтаксис совпадает с атрибутом d в SVG).</summary>
    sealed class PathData
    {
        readonly string _s;
        int _i;
        readonly GraphicsPath _path;
        float _x, _y;

        PathData(string s, FillMode mode)
        {
            _s = s;
            _path = new GraphicsPath(mode);
        }

        public static GraphicsPath Parse(string data, FillMode mode)
        {
            var p = new PathData(data, mode);
            try { p.Run(); }
            catch { p._path.Dispose(); throw; }
            return p._path;
        }

        void Run()
        {
            float startX = 0, startY = 0, controlX = 0, controlY = 0;
            char previous = ' ';

            while (SkipSeparators())
            {
                char command = _s[_i++];
                if (!char.IsLetter(command)) throw new InvalidDataException("Ошибка в pathData");
                bool relative = char.IsLower(command);
                char c = char.ToUpperInvariant(command);

                if (c == 'Z')
                {
                    _path.CloseFigure();
                    _x = startX;
                    _y = startY;
                    previous = c;
                    continue;
                }

                do
                {
                    float ox = relative ? _x : 0, oy = relative ? _y : 0;
                    switch (c)
                    {
                        case 'M':
                            _x = Number() + ox;
                            _y = Number() + oy;
                            startX = _x;
                            startY = _y;
                            _path.StartFigure();
                            c = 'L';        // следующие пары координат — это линии
                            previous = 'M';
                            continue;
                        case 'L': Line(Number() + ox, Number() + oy); break;
                        case 'H': Line(Number() + ox, _y); break;
                        case 'V': Line(_x, Number() + oy); break;
                        case 'C':
                        case 'S':
                        {
                            float x1, y1;
                            if (c == 'C') { x1 = Number() + ox; y1 = Number() + oy; }
                            else if (previous == 'C' || previous == 'S') { x1 = 2 * _x - controlX; y1 = 2 * _y - controlY; }
                            else { x1 = _x; y1 = _y; }
                            controlX = Number() + ox;
                            controlY = Number() + oy;
                            Cubic(x1, y1, controlX, controlY, Number() + ox, Number() + oy);
                            break;
                        }
                        case 'Q':
                        case 'T':
                        {
                            if (c == 'Q') { controlX = Number() + ox; controlY = Number() + oy; }
                            else if (previous == 'Q' || previous == 'T') { controlX = 2 * _x - controlX; controlY = 2 * _y - controlY; }
                            else { controlX = _x; controlY = _y; }
                            float x = Number() + ox, y = Number() + oy;
                            Cubic(_x + (controlX - _x) * 2 / 3, _y + (controlY - _y) * 2 / 3,
                                  x + (controlX - x) * 2 / 3, y + (controlY - y) * 2 / 3, x, y);
                            break;
                        }
                        case 'A':
                            Arc(Number(), Number(), Number(), Flag(), Flag(), Number() + ox, Number() + oy);
                            break;
                        default:
                            throw new InvalidDataException("Неизвестная команда pathData: " + command);
                    }
                    previous = c;
                }
                while (SkipSeparators() && !char.IsLetter(_s[_i]));
            }
        }

        void Line(float x, float y)
        {
            _path.AddLine(_x, _y, x, y);
            _x = x;
            _y = y;
        }

        void Cubic(float x1, float y1, float x2, float y2, float x, float y)
        {
            _path.AddBezier(_x, _y, x1, y1, x2, y2, x, y);
            _x = x;
            _y = y;
        }

        /// <summary>Дуга эллипса через кривые Безье (алгоритм из приложения к спецификации SVG).</summary>
        void Arc(double rx, double ry, double rotation, bool large, bool sweep, float x, float y)
        {
            rx = Math.Abs(rx);
            ry = Math.Abs(ry);
            if (rx < 1e-6 || ry < 1e-6) { Line(x, y); return; }
            if (x == _x && y == _y) return;

            double phi = rotation * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
            double hx = (_x - x) / 2.0, hy = (_y - y) / 2.0;
            double px = cos * hx + sin * hy, py = -sin * hx + cos * hy;

            double lambda = px * px / (rx * rx) + py * py / (ry * ry);
            if (lambda > 1) { rx *= Math.Sqrt(lambda); ry *= Math.Sqrt(lambda); }

            double d = rx * rx * py * py + ry * ry * px * px;
            double k = Math.Sqrt(Math.Max(0, (rx * rx * ry * ry - d) / d)) * (large == sweep ? -1 : 1);
            double cxr = k * rx * py / ry, cyr = -k * ry * px / rx;
            double cx = cos * cxr - sin * cyr + (_x + x) / 2.0, cy = sin * cxr + cos * cyr + (_y + y) / 2.0;

            double start = Math.Atan2((py - cyr) / ry, (px - cxr) / rx);
            double delta = Math.Atan2((-py - cyr) / ry, (-px - cxr) / rx) - start;
            if (sweep && delta < 0) delta += 2 * Math.PI;
            if (!sweep && delta > 0) delta -= 2 * Math.PI;

            int parts = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2) - 1e-9));
            double step = delta / parts, t = 4.0 / 3 * Math.Tan(step / 4);

            PointF At(double u, double v) => new PointF(
                (float)(cos * rx * u - sin * ry * v + cx), (float)(sin * rx * u + cos * ry * v + cy));

            for (int i = 0; i < parts; i++)
            {
                double a = start + i * step, b = a + step;
                var c1 = At(Math.Cos(a) - t * Math.Sin(a), Math.Sin(a) + t * Math.Cos(a));
                var c2 = At(Math.Cos(b) + t * Math.Sin(b), Math.Sin(b) - t * Math.Cos(b));
                var end = i == parts - 1 ? new PointF(x, y) : At(Math.Cos(b), Math.Sin(b));
                Cubic(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y);
            }
        }

        bool SkipSeparators()
        {
            while (_i < _s.Length && (_s[_i] == ',' || char.IsWhiteSpace(_s[_i]))) _i++;
            return _i < _s.Length;
        }

        /// <summary>Флаг дуги — всегда одна цифра, после неё может не быть разделителя ("a1 1 0 01.5 2").</summary>
        bool Flag()
        {
            if (!SkipSeparators()) throw new InvalidDataException("Ошибка в pathData");
            return _s[_i++] != '0';
        }

        float Number()
        {
            SkipSeparators();
            int start = _i;
            bool dot = false, exponent = false;
            for (; _i < _s.Length; _i++)
            {
                char c = _s[_i];
                if (c >= '0' && c <= '9') continue;
                if ((c == '-' || c == '+') && (_i == start || _s[_i - 1] == 'e' || _s[_i - 1] == 'E')) continue;
                if (c == '.' && !dot && !exponent) { dot = true; continue; }
                if ((c == 'e' || c == 'E') && !exponent && _i > start) { exponent = true; continue; }
                break;
            }
            return float.Parse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
