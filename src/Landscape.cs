using System;
using System.Windows;
using System.Windows.Media;

namespace QingChuang
{
    // Layered mist, snow ridges, lake reflections and pines. All coordinates in logical pixels.
    static class Landscape
    {
        static void Tree(PenBox b, double x, double y, double h, string c, double lean)
        {
            var g = b.G;
            g.PushTransform(new TranslateTransform(x, y));
            g.PushTransform(new ScaleTransform(h / 30, h / 30));
            g.PushTransform(new RotateTransform(lean));
            b.Shape("M-0.7 0 L-0.3 -14 L0 -30 L0.7 -14 L1 0 Z M0 -30 L-1 -27 -1.6 -25 -1 -25 -3.2 -22 -1.2 -22 -4 -18.3 -2.8 -18.2 -4.5 -16 -2.4 -16 -5.2 -13 -3.1 -13 -5.6 -10.3 -2.6 -11.1 -5 -8.1 -7 -7 -4.8 -7.3 -6.4 -5.2 -0.5 -7.2 0 -7 5 -5.8 4 -7.3 7 -6.6 3.3 -10.5 5.3 -10.1 3.1 -13 5 -12.8 2 -16 4.1 -15.7 2 -18.3 3.3 -18.1 1.3 -21.4 3.3 -21 1 -25 1.8 -24.8Z", c, null, 0);
            g.Pop();
            g.Pop();
            g.Pop();
        }

        static void Shore(PenBox b, double x, double y, int count, double spread, double height, string c, int seed)
        {
            var rnd = new Random(seed);
            for (int i = 0; i < count; i++)
            {
                double p = rnd.NextDouble(), u = x + spread * p;
                Tree(b, u, y + (p - .5) * spread * .12 + Math.Sin(p * 4) * 1.8, height * (.36 + .7 * rnd.NextDouble()), c, 4 * rnd.NextDouble() - 2);
            }
        }

        static void Disc(PenBox b, double x, double y, double r, string color, bool glow)
        {
            var g = b.G;
            if (glow)
            {
                var halo = new RadialGradientBrush(PenBox.ColorOf("65" + color), PenBox.ColorOf("00" + color));
                halo.GradientStops.Add(new GradientStop(PenBox.ColorOf("27" + color), .49));
                g.DrawEllipse(halo, null, new Point(x, y), r * 3.1, r * 3.1);
            }

            g.DrawEllipse(PenBox.Fade("FFF9DF", color, false), null, new Point(x, y), r, r);
        }

        public static void Draw(PenBox b, double x, double y, double width, double height, bool night, int weather, int mode = 0)
        {
            Skin s = b.S;
            var g = b.G;
            g.PushTransform(new TranslateTransform(x, y));
            g.PushTransform(new ScaleTransform(width / 360, height / 136));
            g.PushClip(new RectangleGeometry(new Rect(0, 0, 360, 136)));
            bool stars = !s.Paper && (night || s.Id == 3);
            var sky = PenBox.Fade(s.Sky, s.Slope, false);
            g.DrawRectangle(sky, null, new Rect(0, 0, 360, 136));
            if (s.Id == 4)
            {
                var cloud = PenBox.Fade("A0FFFFFF", "02FFFFFF", false);
                Disc(b, 275, 68, 22, s.Glow, false);
                b.Shape("M157 111 Q179 66 208 87 Q223 50 259 83 Q277 55 308 83 Q345 54 363 86 V140 H157Z", "96FFFFFF", null, 0);
                b.Shape("M127 141 Q168 89 209 106 Q222 91 250 109 Q287 69 319 104 Q352 83 369 107 V140Z", "B3" + s.Far, null, 0);
                b.Shape("M200 141 Q246 94 280 111 Q315 95 330 111 Q345 100 365 103 V141Z", "B8FFFFFF", null, 0);
                g.DrawRectangle(cloud, null, new Rect(0, 0, 360, 136));
            }
            else
            {
                var rand = new Random(305);
                if (stars)
                {
                    for (int i = 0; i < 100; i++)
                    {
                        double xx = 100 + rand.NextDouble() * 260, yy = rand.NextDouble() * 83;
                        double r = i % 11 == 0 ? .93 : .3 + rand.NextDouble() * .35;
                        b.Orb(xx, yy, r, r, i % 6 == 0 ? "CEFFF9D9" : "69F0FEFF");
                    }

                    if (s.Id == 3)
                    {
                        b.Seg(187, 58, 224, 37, "52FFF5EA", .5);
                        b.Seg(187, 58, 199, 51, "DAFFF4E0", .9);
                        b.Seg(328, 50, 341, 42, "95EBE0FF", .6);
                    }
                }

                bool storm = weather >= 51;
                if (storm)
                    g.PushOpacity(.62);
                Disc(b, s.Id == 2 ? 263 : 266, s.Id == 3 ? 61 : 64, s.Id == 2 ? 22 : 17.3, s.Glow, true);
                if (stars && s.Id == 3)
                {
                    b.Orb(273, 55, 16.3, 16.3, "EA494470");
                }

                if (storm)
                    g.Pop();
                // Distant ridges crossed by horizontal cloud banks
                b.Shape("M0 94 L60 72 92 76 129 61 158 71 189 52 204 60 211 57 224 66 238 72 244 71 257 79 277 72 286 73 302 56 309 60 318 51 325 53 348 37 365 50 V138 H0Z", "7B" + s.Far, null, 0);
                b.Shape("M0 100 L90 70 141 88 164 82 182 67 195 74 203 71 219 84 225 83 241 88 266 79 276 82 304 66 308 68 326 58 338 61 358 48 367 55 V137 H0Z", s.Far, null, 0);
                b.Shape("M159 86 L182 67 195 74 203 71 219 84 203 75 207 81 193 75 190 77 182 71 180 75 179 72Z M291 73 L304 66 308 68 326 58 338 61 358 48 352 54 344 58 338 64 327 60 323 64 323 61 309 71 304 68Z", "48" + s.Light, null, 0);
                b.Shape("M153 74 C187 69 225 76 239 70 C256 65 270 70 301 66 C298 71 311 72 335 73 C297 73 267 77 249 75 C219 76 190 72 153 74Z", "35" + s.Light, null, 0);
                var mist = PenBox.Fade("00" + s.Slope, "9E" + s.Slope, false);
                g.DrawRectangle(mist, null, new Rect(0, 70, 360, 23));
                b.Shape("M0 94 L47 79 Q105 106 127 92 Q143 76 168 81 L184 89 194 85 213 93 244 99 259 95 280 90 291 86 301 85 315 76 329 74 345 64 358 65 363 63 V138 H0Z", s.Mid, null, 0);
                if (s.Id != 2)
                {
                    Shore(b, 278, 91, 36, 68, 11, s.Mid, 9);
                    Shore(b, 152, 89, 27, 42, 10, s.Mid, 3);
                }

                // Little pagoda on the far bank
                if (s.Id == 0 || s.Id == 1)
                {
                    b.Shape("M209 94 V88 H206 Q210 87 211.7 84 H209 L211.5 82 H209.5 Q212 81 213 78 Q214 81 216.5 82 H214.5 L217 84 H214.5 Q216 87 220 88 H217 V95Z", s.Mid, null, 0);
                    b.Seg(213, 78, 213, 76, s.Mid, .7);
                    b.Seg(211.8, 90, 214, 90, "AC" + s.Light, .9);
                }

                g.DrawRectangle(PenBox.Fade(s.Lake, s.Front, false), null, new Rect(0, 97, 360, 39));
                b.Shape("M160 100 Q215 100 243 97 Q260 95 277 96 Q251 99 258 100 L229 101Z", "43" + s.Light, null, 0);
                for (int i = 0; i < 85; i++)
                {
                    double yy = 99 + rand.NextDouble() * 36, xx = 189 + rand.NextDouble() * 148;
                    b.Seg(xx, yy, xx + rand.NextDouble() * 26, yy, "26" + s.Light, .25 + rand.NextDouble() * .43);
                }

                for (int i = 0; i < 38; i++)
                {
                    double yy = 98 + rand.NextDouble() * 35, spread = 2 + (yy - 98) * .34, xx = 265 + (rand.NextDouble() - .65) * spread * 2;
                    b.Seg(xx, yy, xx + rand.NextDouble() * spread, yy, i % 3 == 0 ? "7B" + s.Light : "42" + s.Light, .3 + rand.NextDouble() * .8);
                }

                b.Shape("M365 70 L351 77 Q327 79 315 92 Q300 98 273 100 L306 103 330 103 363 109Z", s.Front, null, 0);
                Shore(b, 310, 95, 24, 52, 22, s.Front, 18);
                b.Shape("M0 109 L52 88 Q105 82 154 94 L199 101 232 105 205 109 173 109 169 135 H0Z", s.Front, null, 0);
                Shore(b, 145, 98, 33, 49, 15, s.Front, 22);
                if (s.Id != 3)
                {
                    // Thin gulls, irregular wing lengths
                    b.Shape("M217 54 Q220.6 52.8 223.1 56 Q224.3 52 229.5 51.5 M228 60 Q231 59.5 232 61.5 Q233.8 58.8 236 58.8 M209 62 Q211 61.4 212.5 63 Q214 60.8 217 60.7", null, "CF" + s.Dark, .95);
                }

                if (s.Id == 2 || s.Id == 1 || s.Id == 0)
                {
                    b.Shape("M240 114 Q253 116 262 113 L258 116.8 H245Z M249 114 L251 110 256 110 258 114Z", s.Dark, null, 0);
                    b.Seg(249, 110, 243, 117, s.Dark, .7);
                    b.Orb(248, 110, 1, 1, s.Dark);
                    b.Seg(247.5, 111, 247, 114, s.Dark, 1.3);
                    b.Seg(252, 112, 254.5, 112, s.Light, 1.4);
                    b.Seg(246, 118.6, 258, 118.6, "66" + s.Dark, .7);
                    b.Seg(241, 119.7, 251, 119.7, "66" + s.Dark, .75);
                }

                b.Shape("M362 106 Q345 103 335 109 L320 114 306 115 289 121 300 123 280 128 231 136 H362Z M0 127 Q147 106 191 119 L232 125 206 130 225 136 H0Z", s.Dark, null, 0);
                Shore(b, 310, 116, 22, 57, 28, s.Dark, 10);
                Tree(b, 342, 112, 43, s.Dark, -3);
                Tree(b, 353, 112, 35, s.Dark, 4);
                Tree(b, 326, 117, 25, s.Dark, 1);
                Tree(b, 300, 122, 16, s.Dark, -4);
                if (storm)
                {
                    bool snow = weather >= 71 && weather <= 77 || weather == 85 || weather == 86;
                    for (int i = 0; i < 93; i++)
                    {
                        double xx = 130 + rand.NextDouble() * 234, yy = rand.NextDouble() * 132;
                        if (snow)
                            b.Orb(xx, yy, .8, .8, "95FFFFFF");
                        else
                            b.Seg(xx, yy, xx - 2, yy + 6, "52EDF6FD", .6);
                    }
                }
            }

            var veil = new LinearGradientBrush
            {
                StartPoint = new Point(0, .5),
                EndPoint = new Point(1, .5)
            };
            veil.GradientStops.Add(new GradientStop(PenBox.ColorOf("F5" + s.Sky), 0));
            veil.GradientStops.Add(new GradientStop(PenBox.ColorOf("EA" + s.Sky), .29));
            veil.GradientStops.Add(new GradientStop(PenBox.ColorOf("AF" + s.Sky), .43));
            veil.GradientStops.Add(new GradientStop(PenBox.ColorOf("00" + s.Sky), .68));
            if (mode != 1)
                g.DrawRectangle(veil, null, new Rect(0, 0, 360, 136));
            if (!s.Paper)
                g.DrawRectangle(PenBox.Fade("65" + s.Sky, "00" + s.Sky, false), null, new Rect(0, 0, 360, 46));
            g.Pop();
            g.Pop();
            g.Pop();
        }

        internal static void Logo(DrawingContext dc, double size)
        {
            dc.PushTransform(new ScaleTransform(size / 64, size / 64));
            var p = new PenBox(dc, Skin.All[0]);
            dc.PushClip(new RectangleGeometry(new Rect(2, 2, 60, 60), 15, 15));
            dc.DrawRectangle(PenBox.Fade("164052", "5CC4AC", false), null, new Rect(0, 0, 64, 64));
            Disc(p, 40, 22, 10, "FFCD78", true);
            p.Shape("M0 40 L18 21 41 43 57 26 70 37 V65 H0Z", "C4EDE2", null, 0);
            p.Shape("M0 45 L18 26 25 36 18 32 12 41 27 35 41 49 57 31 68 40 V65 H0Z", "23807D", null, 0);
            p.Shape("M-1 35 L18 42 39 52 65 37 V64 H0Z", "0D4348", null, 0);
            p.Shape("M9 49 Q25 46 41 50 L49 51 30 53 37 55 17 58 25 54 20 52 33 51Z", "FFDE97", null, 0);
            dc.Pop();
            p.Rim(2, 2, 60, 60, 15, "A4E1ECE0", 1);
            dc.Pop();
        }
    }
}
