using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DreamIsland
{
    /// <summary>
    /// Праздничная «погода» на весь монитор: снег, лепестки сакуры, сердечки, летучие мыши с искрами, пузырьки
    /// или неоновые полосы, плюс мигающая гирлянда по верхнему и (или) нижнему краю.
    /// Окно прозрачное, не забирает фокус и пропускает клики; рисует 30 кадров в секунду.
    /// </summary>
    internal sealed class ScreenFxWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        private readonly Surface _s;
        private bool _started;
        private double _last, _acc;

        public bool IsDead { get; private set; }

        /// <param name="kind">snow | petals | hearts | halloween | bubbles | cyber</param>
        /// <param name="level">0 слабо, 1 средне, 2 сильно</param>
        /// <param name="garland">off | top | bottom | both</param>
        public ScreenFxWindow(double left, double top, double width, double height, string kind, int level, string garland)
        {
            Left = left;
            Top = top;
            Width = width;
            Height = height;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            IsHitTestVisible = false;
            Title = "DreamIsland: эффекты";

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            };

            _s = new Surface(width, height, kind, level, garland) { IsHitTestVisible = false };
            Content = _s;

            Loaded += (s, e) => CompositionTarget.Rendering += OnFrame;
            Closed += (s, e) => { IsDead = true; CompositionTarget.Rendering -= OnFrame; };
        }

        public void CloseNow()
        {
            IsDead = true;
            try { Close(); } catch { }
        }

        /// <summary>Прячет окно, пока на экране игра или видео в полный экран.</summary>
        public void SetHidden(bool hidden)
        {
            Visibility target = hidden ? Visibility.Hidden : Visibility.Visible;
            if (Visibility != target) Visibility = target;
        }

        private void OnFrame(object sender, EventArgs e)
        {
            if (Visibility != Visibility.Visible) return;
            var args = e as RenderingEventArgs;
            if (args == null) return;
            double now = args.RenderingTime.TotalSeconds;

            if (!_started) { _started = true; _last = now; return; }
            double dt = now - _last;
            if (dt <= 0) return;
            _last = now;

            // 30 кадров в секунду достаточно, зато в два раза дешевле для видеокарты
            _acc += dt;
            if (_acc < 1.0 / 30) return;
            double step = Math.Min(0.1, _acc);
            _acc = 0;

            _s.Step(step);
            _s.InvalidateVisual();
        }

        // ---------- поверхность ----------

        private sealed class Surface : FrameworkElement
        {
            private struct Q
            {
                public double X, Y, VX, VY, Sz, Ph, Sp;
                public int Lv;     // яркость 0..4
                public byte Kind;  // 0 точка, 1 лепесток, 2 сердечко, 3 летучая мышь, 4 пузырь, 5 полоса
                public byte Move;  // 0 падает, 1 всплывает, 2 летит вбок
            }

            private static readonly Geometry HeartGeo = MakeGeo("M0,4 C-9,-2 -5,-8 0,-3.5 C5,-8 9,-2 0,4 Z");
            private static readonly Geometry BatGeo = MakeGeo("M-6,0 Q-4,-4 -1,-1 L0,-3 L1,-1 Q4,-4 6,0 Q3,-1 2,2 L0,0 L-2,2 Q-3,-1 -6,0 Z");

            private static Geometry MakeGeo(string d)
            {
                var g = Geometry.Parse(d);
                g.Freeze();
                return g;
            }

            private static Brush Solid(uint argb)
            {
                var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
                b.Freeze();
                return b;
            }

            private static Brush[] Ramp(byte r, byte g, byte b)
            {
                var a = new Brush[5];
                for (int i = 0; i < 5; i++)
                {
                    var br = new SolidColorBrush(Color.FromArgb((byte)(90 + i * 40), r, g, b));
                    br.Freeze();
                    a[i] = br;
                }
                return a;
            }

            private readonly double _w, _h;
            private readonly Random _r = new Random();
            private readonly Q[] _a;
            private readonly Brush[] _br;
            private readonly Brush[] _br2;   // вторая кисть (например, летучие мыши или другой цвет сердечек)
            private readonly Pen _pen;
            private double _t;

            // гирлянда
            private readonly Geometry _wireTop, _wireBottom;
            private readonly Point[] _bulbsTop, _bulbsBottom;
            private readonly Brush[][] _glow;   // [цвет][яркость]
            private readonly Brush[] _core;
            private static readonly Pen WirePen = MakeWirePen();

            private static Pen MakeWirePen()
            {
                var p = new Pen(Solid(0xCC1E1E1E), 1.6);
                p.Freeze();
                return p;
            }

            public Surface(double w, double h, string kind, int level, string garland)
            {
                _w = w;
                _h = h;
                int mul = level <= 0 ? 1 : (level == 1 ? 2 : 4);
                Color[] bulbs;

                switch (kind)
                {
                    case "petals":
                        _br = Ramp(0xF9, 0xA8, 0xD4); _br2 = Ramp(0xFD, 0xE2, 0xEE);
                        _a = new Q[18 * mul];
                        for (int i = 0; i < _a.Length; i++) _a[i] = NewFall(1, i);
                        bulbs = new[] { Color.FromRgb(0xF9, 0xA8, 0xD4), Color.FromRgb(0xFD, 0xE2, 0xEE), Color.FromRgb(0xC4, 0xB5, 0xFD) };
                        break;

                    case "hearts":
                        _br = Ramp(0xFF, 0x4D, 0x8D); _br2 = Ramp(0xFF, 0xC2, 0xD9);
                        _a = new Q[10 * mul];
                        for (int i = 0; i < _a.Length; i++) _a[i] = NewRise(2, i, 8, 16);
                        bulbs = new[] { Color.FromRgb(0xFF, 0x4D, 0x8D), Color.FromRgb(0xFF, 0xC2, 0xD9), Color.FromRgb(0xFF, 0x2D, 0x6F) };
                        break;

                    case "halloween":
                        _br = Ramp(0xFF, 0x7A, 0x18); _br2 = Ramp(0xA8, 0x55, 0xF7);
                        _a = new Q[(10 * mul) + (2 + mul)];
                        for (int i = 0; i < 10 * mul; i++) _a[i] = NewRise(0, i, 10, 24);
                        for (int i = 10 * mul; i < _a.Length; i++) _a[i] = NewBat(i);
                        bulbs = new[] { Color.FromRgb(0xFF, 0x7A, 0x18), Color.FromRgb(0xA8, 0x55, 0xF7), Color.FromRgb(0x84, 0xCC, 0x16) };
                        break;

                    case "bubbles":
                        _br = Ramp(0xB6, 0xFF, 0xF3); _br2 = _br;
                        _pen = new Pen(Solid(0xB0B6FFF3), 1);
                        _pen.Freeze();
                        _a = new Q[12 * mul];
                        for (int i = 0; i < _a.Length; i++) _a[i] = NewRise(4, i, 12, 30);
                        bulbs = new[] { Color.FromRgb(0x2D, 0xD4, 0xBF), Color.FromRgb(0x38, 0xBD, 0xF8), Color.FromRgb(0xB6, 0xFF, 0xF3) };
                        break;

                    case "cyber":
                        _br = Ramp(0x00, 0xF0, 0xFF); _br2 = Ramp(0xFF, 0x2B, 0xD6);
                        _a = new Q[6 * mul];
                        for (int i = 0; i < _a.Length; i++) _a[i] = NewStreak(i);
                        bulbs = new[] { Color.FromRgb(0x00, 0xF0, 0xFF), Color.FromRgb(0xFF, 0x2B, 0xD6), Color.FromRgb(0xFF, 0xFF, 0xFF) };
                        break;

                    default:   // snow
                        _br = Ramp(0xFF, 0xFF, 0xFF); _br2 = Ramp(0xDD, 0xEE, 0xFF);
                        _a = new Q[40 * mul];
                        for (int i = 0; i < _a.Length; i++) _a[i] = NewFall(0, i);
                        bulbs = new[] { Color.FromRgb(0xFF, 0x4D, 0x4D), Color.FromRgb(0xFF, 0xD1, 0x66), Color.FromRgb(0x4A, 0xDE, 0x80), Color.FromRgb(0x60, 0xA5, 0xFA) };
                        break;
                }

                // ----- гирлянда -----
                _glow = new Brush[bulbs.Length][];
                _core = new Brush[bulbs.Length];
                for (int c = 0; c < bulbs.Length; c++)
                {
                    _glow[c] = new Brush[5];
                    for (int l = 0; l < 5; l++)
                    {
                        var g = new RadialGradientBrush(
                            Color.FromArgb((byte)(40 + l * 45), bulbs[c].R, bulbs[c].G, bulbs[c].B),
                            Color.FromArgb(0, bulbs[c].R, bulbs[c].G, bulbs[c].B));
                        g.Freeze();
                        _glow[c][l] = g;
                    }
                    var core = new SolidColorBrush(bulbs[c]);
                    core.Freeze();
                    _core[c] = core;
                }

                bool top = garland == "top" || garland == "both";
                bool bottom = garland == "bottom" || garland == "both";
                if (top) BuildGarland(0, 1, out _wireTop, out _bulbsTop);
                if (bottom) BuildGarland(h, -1, out _wireBottom, out _bulbsBottom);
            }

            /// <summary>Провисающий провод дугами по 170 px; в центре верхней гирлянды остаётся просвет под остров.</summary>
            private void BuildGarland(double y0, int dir, out Geometry wire, out Point[] bulbs)
            {
                const double Seg = 170, Sag = 22;
                var geo = new StreamGeometry();
                var list = new System.Collections.Generic.List<Point>();
                double gapL = _w / 2 - 190, gapR = _w / 2 + 190;

                using (var ctx = geo.Open())
                {
                    for (double x = 0; x < _w; x += Seg)
                    {
                        bool inGap = dir > 0 && x + Seg > gapL && x < gapR;
                        if (inGap) continue;

                        var p0 = new Point(x, y0);
                        var p1 = new Point(x + Seg, y0);
                        var c = new Point(x + Seg / 2, y0 + dir * Sag * 2);
                        ctx.BeginFigure(p0, false, false);
                        ctx.QuadraticBezierTo(c, p1, true, false);

                        for (int k = 1; k <= 5; k++)
                        {
                            double t = k / 6.0, u = 1 - t;
                            list.Add(new Point(u * u * p0.X + 2 * u * t * c.X + t * t * p1.X,
                                               u * u * p0.Y + 2 * u * t * c.Y + t * t * p1.Y));
                        }
                    }
                }
                geo.Freeze();
                wire = geo;
                bulbs = list.ToArray();
            }

            // ---------- создание частиц ----------

            private Q NewFall(byte kind, int i)
            {
                return new Q
                {
                    Kind = kind, Move = 0, Lv = _r.Next(5),
                    X = _r.NextDouble() * _w, Y = _r.NextDouble() * _h,
                    VY = 25 + _r.NextDouble() * 55, VX = kind == 1 ? 12 + _r.NextDouble() * 22 : 0,
                    Sz = kind == 1 ? 6 + _r.NextDouble() * 5 : 2 + _r.NextDouble() * 3.5,
                    Ph = _r.NextDouble() * 6.28, Sp = 0.8 + _r.NextDouble() * 1.6
                };
            }

            private Q NewRise(byte kind, int i, double vmin, double vmax)
            {
                return new Q
                {
                    Kind = kind, Move = 1, Lv = _r.Next(5),
                    X = _r.NextDouble() * _w, Y = _r.NextDouble() * _h,
                    VY = -(vmin + _r.NextDouble() * (vmax - vmin)) * 2.2, VX = 0,
                    Sz = kind == 2 ? 10 + _r.NextDouble() * 12 : (kind == 4 ? 6 + _r.NextDouble() * 14 : 2 + _r.NextDouble() * 2.5),
                    Ph = _r.NextDouble() * 6.28, Sp = 0.8 + _r.NextDouble() * 1.6
                };
            }

            private Q NewBat(int i)
            {
                return new Q
                {
                    Kind = 3, Move = 2, Lv = 4,
                    X = _r.NextDouble() * _w, Y = _h * (0.08 + 0.5 * _r.NextDouble()),
                    VX = 60 + _r.NextDouble() * 80, VY = 0,
                    Sz = 2.2 + _r.NextDouble() * 1.6,
                    Ph = _r.NextDouble() * 6.28, Sp = 1.2 + _r.NextDouble()
                };
            }

            private Q NewStreak(int i)
            {
                return new Q
                {
                    Kind = 5, Move = 2, Lv = 2 + _r.Next(3),
                    X = _r.NextDouble() * _w, Y = _r.NextDouble() * _h,
                    VX = 260 + _r.NextDouble() * 520, VY = 0,
                    Sz = 24 + _r.NextDouble() * 90,
                    Ph = _r.Next(2), Sp = 1
                };
            }

            // ---------- движение ----------

            public void Step(double dt)
            {
                _t += dt;
                for (int i = 0; i < _a.Length; i++)
                {
                    var q = _a[i];
                    switch (q.Move)
                    {
                        case 0:
                            q.X += (q.VX + 14 * Math.Sin(_t * q.Sp + q.Ph)) * dt;
                            q.Y += q.VY * dt;
                            if (q.Y > _h + 12) { q.Y = -12; q.X = _r.NextDouble() * _w; }
                            if (q.X > _w + 12) q.X = -12;
                            break;

                        case 1:
                            q.X += 16 * Math.Sin(_t * q.Sp + q.Ph) * dt;
                            q.Y += q.VY * dt;
                            if (q.Y < -24) { q.Y = _h + 24; q.X = _r.NextDouble() * _w; }
                            break;

                        default:
                            q.X += q.VX * dt;
                            if (q.Kind == 3) q.Y += 30 * Math.Sin(_t * 2 + q.Ph) * dt;
                            if (q.X > _w + 80)
                            {
                                q.X = -80 - _r.NextDouble() * 200;
                                q.Y = q.Kind == 3 ? _h * (0.08 + 0.5 * _r.NextDouble()) : _r.NextDouble() * _h;
                            }
                            break;
                    }
                    _a[i] = q;
                }
            }

            // ---------- рисование ----------

            protected override void OnRender(DrawingContext dc)
            {
                for (int i = 0; i < _a.Length; i++)
                {
                    var q = _a[i];
                    switch (q.Kind)
                    {
                        case 0:
                            dc.DrawEllipse(_br[q.Lv], null, new Point(q.X, q.Y), q.Sz / 2, q.Sz / 2);
                            break;

                        case 1:   // лепесток «поворачивается»: ширина меняется
                            dc.DrawEllipse((i & 1) == 0 ? _br[q.Lv] : _br2[q.Lv], null, new Point(q.X, q.Y),
                                           q.Sz * (0.3 + 0.7 * Math.Abs(Math.Sin(_t * q.Sp + q.Ph))) / 2, q.Sz * 0.22);
                            break;

                        case 2:
                        {
                            double sc = q.Sz / 12;
                            dc.PushTransform(new MatrixTransform(sc, 0, 0, sc, q.X, q.Y));
                            dc.DrawGeometry((i & 1) == 0 ? _br[q.Lv] : _br2[q.Lv], null, HeartGeo);
                            dc.Pop();
                            break;
                        }

                        case 3:   // летучая мышь машет крыльями
                        {
                            double flap = 0.35 + 0.65 * Math.Abs(Math.Cos(_t * 11 * q.Sp + q.Ph));
                            dc.PushTransform(new MatrixTransform(q.Sz, 0, 0, q.Sz * flap, q.X, q.Y));
                            dc.DrawGeometry(_br2[4], null, BatGeo);
                            dc.Pop();
                            break;
                        }

                        case 4:
                            dc.DrawEllipse(null, _pen, new Point(q.X, q.Y), q.Sz / 2, q.Sz / 2);
                            break;

                        default:
                            dc.DrawRectangle(q.Ph > 0.5 ? _br2[q.Lv] : _br[q.Lv], null, new Rect(q.X, q.Y, q.Sz, 1));
                            break;
                    }
                }

                if (_wireTop != null) DrawGarland(dc, _wireTop, _bulbsTop, 0);
                if (_wireBottom != null) DrawGarland(dc, _wireBottom, _bulbsBottom, 7);
            }

            private void DrawGarland(DrawingContext dc, Geometry wire, Point[] bulbs, int phase)
            {
                dc.DrawGeometry(null, WirePen, wire);
                for (int i = 0; i < bulbs.Length; i++)
                {
                    int c = i % _core.Length;
                    int lv = (int)(2.5 + 2.5 * Math.Sin(_t * 2.6 + (i + phase) * 1.1));
                    lv = Math.Max(0, Math.Min(4, lv));
                    dc.DrawEllipse(_glow[c][lv], null, bulbs[i], 8, 8);
                    dc.DrawEllipse(_core[c], null, bulbs[i], 2.6, 3.4);
                }
            }
        }
    }
}
