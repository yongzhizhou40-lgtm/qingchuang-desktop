using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace QingChuang
{
    class Skin
    {
        // Surface, main ink, secondary ink, outline, separator, accent, warm, violet, warning,
        // accent base, hero ink, secondary, top, horizon, glow, far, mid, front, dark, water, sky highlight
        public string Name;
        public int Id;
        public string Body, Ink, Muted, Rim, Line, Accent, Gold, Blue, Warn, Wash, Title, Sub, Sky, Slope, Glow, Far, Mid, Front, Dark, Lake, Light;
        public double Radius;
        public bool Paper;
        Skin(int n, string name, double radius, bool paper, string hex)
        {
            var v = hex.Split(' ');
            Id = n;
            Name = name;
            Radius = radius;
            Paper = paper;
            Body = v[0];
            Ink = v[1];
            Muted = v[2];
            Rim = v[3];
            Line = v[4];
            Accent = v[5];
            Gold = v[6];
            Blue = v[7];
            Warn = v[8];
            Wash = v[9];
            Title = v[10];
            Sub = v[11];
            Sky = v[12];
            Slope = v[13];
            Glow = v[14];
            Far = v[15];
            Mid = v[16];
            Front = v[17];
            Dark = v[18];
            Lake = v[19];
            Light = v[20];
        }

        public static readonly Skin[] All = new[]
        {
            new Skin(0, "松间月", 21, false, "10272B F2F7F1 ADC6C4 598481 294044 86E4CA F2CA88 99C4F1 F8A993 1B373A FBF9EA C7DFD7 102D37 6CB4A3 FDE1A2 487D7F 245F64 11454C 0C343B 55958C FFE9B0"),
            new Skin(1, "青瓷", 16, true, "F6F7F1 193A36 56726F 98B3A7 D8E3DB 087868 97601D 336DA1 B84C32 E5F0E9 173E38 335F57 DCEFE8 F4EAD3 E19C69 A6C9BC 7EACA0 548E81 286459 AFCEC0 F0A760"),
            new Skin(2, "落霞", 24, true, "FFFAF1 4A322F 80635C D7AD94 F0DED0 A34835 935917 67598B B82926 F7E7D7 502733 734B49 F3BFAD FFE5AC FFF8CA E4AA83 C78370 985E60 693F4A EBB08B FFF0B4"),
            new Skin(3, "星河", 19, false, "141A32 F1F3FF B2BAD9 656E9C 2B3352 B3ACFF F5CB87 85D7F9 F993A8 222944 FAF6FF DADCF8 131935 796EB6 EFE6FF 625B97 453E78 2B305E 1B2245 635E99 F5E7FF"),
            new Skin(4, "素白", 11, true, "FCFDFE 1C2E41 536A7F BDC9D4 E1E7EC 2068BA 8D5A16 006E85 BE4234 ECF2F9 163752 3F6480 E7F2FE F7F9FC F3AE50 B6D3E5 8DB3CB 769AAF 5F889F CBE0EE F8BF5D")
        };
    }

    class PenBox
    {
        internal readonly DrawingContext G;
        public readonly Skin S;
        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        static readonly Dictionary<string, Geometry> shapes = new Dictionary<string, Geometry>();
        // Frozen text already contains shaped glyph runs. Reuse short static labels
        // and numbers; keep the cache bounded and separate face, color and monitor DPI.
        sealed class GlyphLine
        {
            public DrawingGroup Drawing;
            public double Width, HalfHeight;
        }

        static readonly Dictionary<Tuple<string, string, int, double, double, double>, GlyphLine> labels = new Dictionary<Tuple<string, string, int, double, double, double>, GlyphLine>();
        static readonly Typeface regular = Face("Segoe UI, Microsoft YaHei UI, Microsoft YaHei", FontWeights.Normal);
        static readonly Typeface strong = Face("Segoe UI Semibold, Microsoft YaHei UI, Microsoft YaHei", FontWeights.SemiBold);
        static readonly Typeface light = Face("Segoe UI Light, Microsoft YaHei UI Light, Microsoft YaHei UI", FontWeights.Light);
        static readonly Typeface serif = Face("SimSun, Microsoft YaHei UI", FontWeights.Normal);
        public static double Density = 1;
        static Typeface Face(string name, FontWeight w)
        {
            return new Typeface(new FontFamily(name), FontStyles.Normal, w, FontStretches.Normal);
        }

        public PenBox(DrawingContext dc, Skin skin)
        {
            G = dc;
            S = skin;
        }

        public static Color ColorOf(string hex)
        {
            uint n = UInt32.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb((byte)(hex.Length == 8 ? n >> 24 : 255), (byte)(n >> 16), (byte)(n >> 8), (byte)n);
        }

        public static SolidColorBrush B(string hex)
        {
            SolidColorBrush b;
            if (!brushes.TryGetValue(hex, out b))
            {
                b = new SolidColorBrush(ColorOf(hex));
                b.Freeze();
                brushes[hex] = b;
            }

            return b;
        }

        public static LinearGradientBrush Fade(string a, string b, bool horizontal)
        {
            var color = new LinearGradientBrush(ColorOf(a), ColorOf(b), horizontal ? 0 : 90);
            color.Freeze();
            return color;
        }

        public static Pen P(string hex, double width)
        {
            var p = new Pen(B(hex), width)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            p.Freeze();
            return p;
        }

        public void Seg(double x, double y, double x2, double y2, string color, double w)
        {
            G.DrawLine(P(color, w), new Point(x, y), new Point(x2, y2));
        }

        public void Box(double x, double y, double w, double h, double r, string color)
        {
            if (w > 0 && h > 0)
                G.DrawRoundedRectangle(B(color), null, new Rect(x, y, w, h), r, r);
        }

        public void Rim(double x, double y, double w, double h, double radius, string color, double stroke)
        {
            G.DrawRoundedRectangle(null, P(color, stroke), new Rect(x, y, w, h), radius, radius);
        }

        public void Orb(double x, double y, double rx, double ry, string color)
        {
            G.DrawEllipse(B(color), null, new Point(x, y), rx, ry);
        }

        public void Ring(double x, double y, double r, string color, double w)
        {
            G.DrawEllipse(null, P(color, w), new Point(x, y), r, r);
        }

        public static Geometry Geo(string path)
        {
            Geometry g;
            if (!shapes.TryGetValue(path, out g))
            {
                g = Geometry.Parse(path);
                g.Freeze();
                if (shapes.Count < 200)
                    shapes.Add(path, g);
            }

            return g;
        }

        public void Shape(string d, string fill, string line, double width)
        {
            G.DrawGeometry(fill == null ? null : B(fill), line == null ? null : P(line, width), Geo(d));
        }

        public void T(string text, double x, double mid, double size, string color, int weight = 0, double max = 700, int align = 0)
        {
            if (string.IsNullOrEmpty(text) || max < 2)
                return;
            var key = Tuple.Create(text, color, weight, size, max, Density);
            GlyphLine row;
            if (!labels.TryGetValue(key, out row))
            {
                var t = new FormattedText(text, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, weight == 1 ? strong : weight == 2 ? light : weight == 3 ? serif : regular, size, B(color), Density);
                if (t.Width > max)
                {
                    t.MaxTextWidth = max;
                    t.MaxLineCount = 1;
                    t.Trimming = TextTrimming.CharacterEllipsis;
                }

                row = new GlyphLine
                {
                    Drawing = new DrawingGroup(),
                    Width = Math.Min(max, t.WidthIncludingTrailingWhitespace),
                    HalfHeight = t.Height / 2
                };
                using (var ctx = row.Drawing.Open())
                    ctx.DrawText(t, new Point(0, 0));
                row.Drawing.Freeze();
                if (labels.Count >= 512)
                    labels.Clear();
                if (text.Length <= 80)
                    labels[key] = row;
            }

            G.PushTransform(new TranslateTransform(x - (align == 1 ? row.Width : align == 2 ? row.Width / 2 : 0), mid - row.HalfHeight));
            G.DrawDrawing(row.Drawing);
            G.Pop();
        }

        public void R(string text, double x, double mid, double size, string color, int weight = 0, double max = 700)
        {
            T(text, x, mid, size, color, weight, max, 1);
        }

        public void C(string text, double x, double mid, double size, string color, int weight = 0, double max = 700)
        {
            T(text, x, mid, size, color, weight, max, 2);
        }

        public void Rule(double y)
        {
            Seg(19, y, 341, y, S.Line, .8);
        }

        public void Bar(double x, double y, double w, double h, double fraction, string color, string bg)
        {
            Box(x, y, w, h, h / 2, bg);
            if (fraction > 0)
                Box(x, y, Math.Max(h, Math.Min(1, fraction) * w), h, h / 2, color);
        }

        public void Glyph(string name, double x, double y, double size, string color, double weight = 1.75)
        {
            G.PushTransform(new TranslateTransform(x - size / 2, y - size / 2));
            G.PushTransform(new ScaleTransform(size / 24, size / 24));
            string d = null;
            switch (name)
            {
                case "location":
                    d = "M12,22 C10,20 4.5,14.4 4.5,9.5 A7.5,7.5 0 1 1 19.5,9.5 C19.5,14.4 14,20 12,22Z";
                    Ring(12, 9.5, 2.7, color, weight);
                    break;
                case "fold":
                    d = "M6 9 L12 15 18 9";
                    break;
                case "prev":
                    d = "M20 12 H4 M11 5 L4 12 11 19";
                    break;
                case "next":
                    d = "M9 5 L16 12 9 19";
                    break;
                case "minus":
                    d = "M4 12 H20";
                    break;
                case "close":
                    d = "M5 5 L19 19 M19 5 L5 19";
                    break;
                case "plus":
                    d = "M4 12 H20 M12 4 V20";
                    break;
                case "pin":
                case "pinned":
                    G.PushTransform(new RotateTransform(32, 12, 12));
                    Shape("M7 3 H17 L16 9 19.5 13 V14 H4.5 V13 L8 9Z", name == "pinned" ? color : null, color, weight);
                    Seg(12, 14, 12, 21, color, weight + .25);
                    G.Pop();
                    break;
                case "theme":
                    d = "M12,2.5 A9.5,9.5 0 1 0 12,21.5 C14.5,21.5 15,19.5 14,18.3 C12.5,16 14,14.5 16.4,14.5 H18 A3.5,3.5 0 0 0 21.5,11 C21.5,6.8 17.6,2.5 12,2.5Z";
                    Orb(7, 12, 1.35, 1.35, color);
                    Orb(9.1, 7.8, 1.35, 1.35, color);
                    Orb(14, 7, 1.35, 1.35, color);
                    Orb(17.6, 10, 1.25, 1.25, color);
                    break;
                case "more":
                    foreach (int i in new[]
                    {
                        5,
                        12,
                        19
                    }

                    )
                        Orb(i, 12, 1.65, 1.65, color);
                    break;
                case "mini":
                    Rim(2, 4.5, 20, 15, 3, color, weight);
                    d = "M6 15.5 H18";
                    break;
                case "expand":
                    d = "M4 10 V4 H10 M14 20 H20 V14 M20 4 L14 10 M15 4 H20 V9 M9 20 H4 V15 L4 20 10 14";
                    break;
                case "quota":
                    d = "M6.5 8.5 L10 12 6.5 15.5 M13 16 H17";
                    Rim(1.7, 3.7, 20.6, 16.6, 4.5, color, weight);
                    break;
                case "vpn":
                    d = "M12,2 L20.3,5 V11 Q20,18 12,22 Q4,18 3.7,11 V5 Z M8.7,11.9 L11,14.4 15.9,9.5";
                    break;
                case "pc":
                    d = "M2 13 H6.5 L10 4 14 20 17.5 11 22 11";
                    break;
                case "chip":
                    Rim(5, 5, 14, 14, 3, color, weight);
                    Rim(9, 9, 6, 6, 1, color, weight);
                    foreach (int i in new[]
                    {
                        9,
                        15
                    }

                    )
                    {
                        Seg(i, 2, i, 5, color, weight);
                        Seg(i, 19, i, 22, color, weight);
                        Seg(2, i, 5, i, color, weight);
                        Seg(19, i, 22, i, color, weight);
                    }

                    break;
                case "arrowup":
                    d = "M6 10 L12 4 18 10 M12 5 V20";
                    break;
                case "arrowdown":
                    d = "M6 14 L12 20 18 14 M12 19 V4";
                    break;
                case "temp":
                    d = "M9 14 V5 A3 3 0 1 1 15 5 V14 A5 5 0 1 1 9 14Z M12 17 V9";
                    Orb(12, 17, 1.75, 1.75, color);
                    break;
                case "settings":
                    d = "M3 7 H6 M12 7 H21 M3 17 H12 M18 17 H21";
                    Ring(9, 7, 3, color, weight);
                    Ring(15, 17, 3, color, weight);
                    break;
                case "clock":
                    Ring(12, 12, 9, color, weight);
                    d = "M12 6 V12 L16 14";
                    break;
                case "refresh":
                    d = "M20 9 A8.5 8.5 0 1 0 20 15 M20 3 V9 H14";
                    break;
                case "check":
                    d = "M4 12 L9 17 20 6";
                    break;
                case "find":
                    Ring(10, 10, 7, color, weight);
                    d = "M15.5 15.5 L21 21";
                    break;
                case "home":
                    d = "M2 11 L12 2 22 11 M5 10 V21 H10 V15 H14 V21 H19 V10";
                    break;
                case "save":
                    d = "M12 2 L15 8.5 22 9.5 17 14.5 18 21 12 18 6 21 7 14.5 2 9.5 9 8.5Z";
                    break;
                case "wind":
                    d = "M2 9 H14 A3.2 3.2 0 1 0 11 5 M4 13 H18 A2.7 2.7 0 1 0 16 9 M2 17 H12 A2.5 2.5 0 1 1 9.5 20";
                    break;
                case "sun":
                    Ring(12, 12, 5.2, color, weight);
                    for (int i = 0; i < 8; i++)
                    {
                        G.PushTransform(new RotateTransform(i * 45, 12, 12));
                        Seg(12, 1.5, 12, 3.5, color, weight);
                        G.Pop();
                    }

                    break;
                case "power":
                    d = "M12 2 V12 M6.5 5 A9 9 0 1 0 17.5 5";
                    break;
                case "drop":
                    d = "M12 2 C10 6 5 11 5 15 A7 7 0 0 0 19 15 C19 11 14 6 12 2Z";
                    break;
            }

            if (d != null)
                Shape(d, null, color, weight);
            G.Pop();
            G.Pop();
        }

        public void SkyIcon(int code, bool day, double x, double y, double size, string main, string alt)
        {
            G.PushTransform(new TranslateTransform(x - size / 2, y - size / 2));
            G.PushTransform(new ScaleTransform(size / 24, size / 24));
            if (code <= 1)
            {
                if (day)
                    Glyph("sun", 12, 12, 23, main, 1.85);
                else
                    Shape("M18 17 A9 9 0 0 1 9 4 A9.3 9.3 0 1 0 20 16.5Z", main, null, 0);
                if (!day)
                {
                    Shape("M16 3 L16.8 5.4 19.5 6.5 16.8 7.4 16 10 15 7.4 12.5 6.5 15 5.4Z", main, null, 0);
                    Orb(20.3, 11, 1, 1, main);
                }
            }
            else if (code == 45 || code == 48)
            {
                Seg(4, 8, 20, 8, main, 2);
                Seg(2, 12, 18, 12, main, 2);
                Seg(6, 16, 22, 16, main, 2);
            }
            else
            {
                if (code == 2)
                    Orb(16, 7, 5, 5, main);
                if (code <= 3)
                    G.PushTransform(new TranslateTransform(0, 2.3));
                Shape("M5 15 A3.9 3.9 0 0 1 5.7 7.3 A6.3 6.3 0 0 1 18 8.5 A3.3 3.3 0 0 1 18.1 15Z", alt, null, 0);
                if (code <= 3)
                    G.Pop();
                if (code >= 95)
                    Shape("M12 14 L8 19 11 19 10 23 16 17 13 17 15 14Z", main, null, 0);
                else if (code >= 71 && code <= 77 || code == 85 || code == 86)
                {
                    foreach (int cx in new[]
                    {
                        6,
                        12,
                        18
                    }

                    )
                        Orb(cx, cx == 12 ? 21 : 18, 1.5, 1.5, alt);
                }
                else if (code >= 50)
                    foreach (int cx in new[]
                    {
                        7,
                        13,
                        19
                    }

                    )
                        Seg(cx, 18, cx - 1.6, 21, main, 2);
            }

            G.Pop();
            G.Pop();
        }

        public void Trend(List<double> series, double x, double y, double w, double h, string line, double top)
        {
            if (series.Count == 0)
                return;
            if (series.Count == 1)
            {
                Orb(x + w, y + h - series[0] / top * h, 2, 2, line);
                return;
            }

            var path = new StreamGeometry();
            var fill = new StreamGeometry();
            double first = series[0] / top * h;
            using (var g = path.Open())
            using (var f = fill.Open())
            {
                g.BeginFigure(new Point(x, y + h - first), false, false);
                f.BeginFigure(new Point(x, y + h), true, true);
                f.LineTo(new Point(x, y + h - first), true, false);
                double step = w / (series.Count - 1);
                for (int i = 1; i < series.Count; i++)
                {
                    var a = new Point(x + (i - .5) * step, y + h * (1 - series[i - 1] / top));
                    var b = new Point(a.X, y + h * (1 - series[i] / top));
                    var c = new Point(x + i * step, b.Y);
                    g.BezierTo(a, b, c, true, true);
                    f.BezierTo(a, b, c, true, true);
                }

                f.LineTo(new Point(x + w, y + h), true, false);
            }

            G.DrawGeometry(Fade("48" + line, "00" + line, false), null, fill);
            G.DrawGeometry(null, P(line, 1.5), path);
            Orb(x + w, y + h * (1 - series.Last() / top), 2, 2, line);
        }
    }
}
