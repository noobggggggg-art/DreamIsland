using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DreamIsland
{
    /// <summary>
    /// Салют и конфетти на весь монитор. Окно прозрачное, не забирает фокус и пропускает клики сквозь себя,
    /// поэтому работать за компьютером можно как обычно. Закрывается само.
    /// Стили взрывов: classic, rings, hearts, stars, rain (золотой дождь) или mix (вперемешку);
    /// конфетти-пушки выстреливают из нижних углов экрана.
    /// </summary>
    internal sealed class FireworksWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        private readonly Surface _s;
        private readonly bool _confettiOnly, _cannons;
        private readonly double _duration;
        private readonly Random _r = new Random();
        private bool _started, _shot1, _shot2;
        private double _lastT, _t, _nextRocket, _nextConfetti;

        public bool IsDead { get; private set; }

        public FireworksWindow(double left, double top, double width, double height, bool confettiOnly, bool light,
                               string style, bool cannons)
        {
            _confettiOnly = confettiOnly;
            _cannons = cannons;
            _duration = confettiOnly ? 6 : 14;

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
            Title = "DreamIsland: салют";

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            };

            _s = new Surface(width, height, light, style ?? "mix") { IsHitTestVisible = false };
            Content = _s;

            Loaded += (s, e) => CompositionTarget.Rendering += OnFrame;
            Closed += (s, e) => { IsDead = true; CompositionTarget.Rendering -= OnFrame; };
        }

        /// <summary>Закрыть сразу (например, когда запускается новый салют).</summary>
        public void CloseNow()
        {
            IsDead = true;
            try { Close(); } catch { }
        }

        private void OnFrame(object sender, EventArgs e)
        {
            var args = e as RenderingEventArgs;
            if (args == null) return;
            double now = args.RenderingTime.TotalSeconds;

            if (!_started) { _started = true; _lastT = now; return; }
            double dt = Math.Min(0.05, now - _lastT);
            if (dt <= 0) return;   // кадр уже обработан
            _lastT = now;
            _t += dt;

            if (!_confettiOnly)
            {
                _nextRocket -= dt;
                if (_t < 10.5 && _nextRocket <= 0)
                {
                    _s.Launch();
                    if (_t > 8.5) _s.Launch();   // финал погуще
                    _nextRocket = 0.25 + _r.NextDouble() * 0.55;
                }
            }

            // конфетти-пушки: залп в начале и второй позже
            if (_cannons)
            {
                if (!_shot1 && _t > 0.4) { _shot1 = true; _s.Cannon(true); _s.Cannon(false); }
                if (!_shot2 && _t > (_confettiOnly ? 2.5 : 7.5)) { _shot2 = true; _s.Cannon(true); _s.Cannon(false); }
            }

            _nextConfetti -= dt;
            if (_t < (_confettiOnly ? 4.0 : 9.0) && _nextConfetti <= 0)
            {
                _s.SpawnConfetti(_confettiOnly ? 10 : 4);
                _nextConfetti = 0.06;
            }

            _s.Step(dt);
            _s.InvalidateVisual();

            if ((_t > _duration && _s.Count == 0) || _t > _duration + 8) CloseNow();
        }

        // ---------- поверхность с частицами ----------

        private sealed class Surface : FrameworkElement
        {
            private struct P
            {
                public double X, Y, VX, VY, Life, Max, Size, Ph;
                public int Col;
                public byte Kind;   // 0 ракета, 1 искра, 2 конфетти, 3 блёстка, 4 конфетти из пушки
            }

            private static readonly Color[] Cols =
            {
                Color.FromRgb(0xFF, 0x4D, 0x4D), Color.FromRgb(0xFF, 0xD1, 0x66), Color.FromRgb(0x4A, 0xDE, 0x80),
                Color.FromRgb(0x60, 0xA5, 0xFA), Color.FromRgb(0xC0, 0x84, 0xFC), Color.FromRgb(0xF4, 0x72, 0xB6),
                Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xFB, 0x92, 0x3C)
            };
            private const int Red = 0, Gold = 1, Pink = 5;

            // кисти заготовлены заранее: [цвет][яркость 0..5]
            private static readonly Brush[][] Br = BuildBrushes();

            private static Brush[][] BuildBrushes()
            {
                var all = new Brush[Cols.Length][];
                for (int c = 0; c < Cols.Length; c++)
                {
                    all[c] = new Brush[6];
                    for (int l = 0; l < 6; l++)
                    {
                        var b = new SolidColorBrush(Color.FromArgb((byte)(255 * (l + 1) / 6), Cols[c].R, Cols[c].G, Cols[c].B));
                        b.Freeze();
                        all[c][l] = b;
                    }
                }
                return all;
            }

            private readonly P[] _a = new P[3200];
            private int _n;
            private readonly Random _r = new Random();
            private readonly double _w, _h;
            private readonly bool _light;
            private readonly string _style;

            public int Count { get { return _n; } }

            public Surface(double w, double h, bool light, string style)
            {
                _w = w;
                _h = h;
                _light = light;
                _style = style;
            }

            private void Add(P p)
            {
                if (_n < _a.Length) _a[_n++] = p;
            }

            public void Launch()
            {
                double target = _h * (0.45 + 0.35 * _r.NextDouble());
                Add(new P
                {
                    Kind = 0,
                    X = _w * (0.12 + 0.76 * _r.NextDouble()),
                    Y = _h + 5,
                    VX = (_r.NextDouble() - 0.5) * 60,
                    VY = -Math.Sqrt(2 * 330 * target),
                    Col = _r.Next(Cols.Length),
                    Size = 3
                });
            }

            public void SpawnConfetti(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    double life = 6 + _r.NextDouble() * 3;
                    Add(new P
                    {
                        Kind = 2,
                        X = _r.NextDouble() * _w,
                        Y = -10,
                        VX = (_r.NextDouble() - 0.5) * 80,
                        VY = 90 + _r.NextDouble() * 130,
                        Life = life,
                        Max = life,
                        Ph = _r.NextDouble() * 6.28,
                        Col = _r.Next(Cols.Length),
                        Size = 4
                    });
                }
            }

            /// <summary>Конфетти-пушка в нижнем углу: залп вверх и к центру экрана.</summary>
            public void Cannon(bool left)
            {
                int n = _light ? 40 : 80;
                for (int i = 0; i < n; i++)
                {
                    double deg = left ? -(50 + _r.NextDouble() * 25) : -(105 + _r.NextDouble() * 25);
                    double ang = deg * Math.PI / 180;
                    double sp = 600 + _r.NextDouble() * 500;
                    double life = 4 + _r.NextDouble() * 1.5;
                    Add(new P
                    {
                        Kind = 4,
                        X = left ? -5 : _w + 5,
                        Y = _h * 0.97,
                        VX = Math.Cos(ang) * sp,
                        VY = Math.Sin(ang) * sp,
                        Life = life,
                        Max = life,
                        Ph = _r.NextDouble() * 6.28,
                        Col = _r.Next(Cols.Length),
                        Size = 4
                    });
                }
            }

            // ---------- взрывы ----------

            private void Spark(double x, double y, double vx, double vy, double life, int col, double gravity)
            {
                Add(new P { Kind = 1, X = x, Y = y, VX = vx, VY = vy, Life = life, Max = life, Col = col, Size = 3, Ph = gravity });
            }

            private void Explode(double x, double y, int col)
            {
                string shape = _style;
                if (shape == "mix")
                {
                    string[] all = { "classic", "rings", "hearts", "stars", "rain" };
                    shape = all[_r.Next(all.Length)];
                }

                int n = _light ? 55 : 110;
                int alt = _r.Next(Cols.Length);

                switch (shape)
                {
                    case "hearts":
                    {
                        int c = _r.NextDouble() < 0.5 ? Red : Pink;
                        for (int i = 0; i < n; i++)
                        {
                            double t = 2 * Math.PI * i / n;
                            double hx = 16 * Math.Pow(Math.Sin(t), 3);
                            double hy = 13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t);
                            Spark(x, y, hx * 12, -hy * 12, 1.5, c, 0.35);
                        }
                        break;
                    }

                    case "stars":
                    {
                        int c = _r.NextDouble() < 0.5 ? Gold : 6;
                        for (int i = 0; i < n; i++)
                        {
                            double t = 2 * Math.PI * i / n;
                            double ray = Math.Pow(Math.Abs(Math.Cos(2.5 * t)), 1.3);   // 5 лучей
                            double sp = 300 * (0.3 + 0.7 * ray);
                            Spark(x, y, Math.Cos(t - Math.PI / 2) * sp, Math.Sin(t - Math.PI / 2) * sp, 1.5, c, 0.35);
                        }
                        break;
                    }

                    case "rain":   // золотой дождь: медленные искры, которые долго падают
                        for (int i = 0; i < n; i++)
                        {
                            double ang = _r.NextDouble() * 2 * Math.PI;
                            double sp = 60 + _r.NextDouble() * 150;
                            Spark(x, y, Math.Cos(ang) * sp, Math.Sin(ang) * sp, 2.6 + _r.NextDouble() * 1.0, Gold, 0.55);
                        }
                        break;

                    case "rings":
                        for (int i = 0; i < n; i++)
                        {
                            double ang = 2 * Math.PI * i / n;
                            Spark(x, y, Math.Cos(ang) * 250, Math.Sin(ang) * 250, 1.0 + _r.NextDouble() * 0.4, _r.NextDouble() < 0.25 ? alt : col, 1);
                        }
                        break;

                    default:   // classic: шар, иногда кольцо
                    {
                        bool ring = _r.NextDouble() < 0.3;
                        for (int i = 0; i < n; i++)
                        {
                            double ang = 2 * Math.PI * i / n + _r.NextDouble() * 0.15;
                            double sp = ring ? 250 : 70 + _r.NextDouble() * 230;
                            Spark(x, y, Math.Cos(ang) * sp, Math.Sin(ang) * sp, 1.0 + _r.NextDouble() * 0.9, _r.NextDouble() < 0.25 ? alt : col, 1);
                        }
                        break;
                    }
                }
            }

            public void Step(double dt)
            {
                double drag = Math.Pow(0.985, dt * 60);
                for (int i = 0; i < _n; i++)
                {
                    bool dead = false;
                    var p = _a[i];

                    switch (p.Kind)
                    {
                        case 0:   // ракета: летит вверх, оставляя блёстки, у вершины взрывается
                            p.VY += 330 * dt;
                            p.X += p.VX * dt;
                            p.Y += p.VY * dt;
                            Add(new P
                            {
                                Kind = 3, X = p.X, Y = p.Y,
                                VX = (_r.NextDouble() - 0.5) * 30, VY = 20 + _r.NextDouble() * 40,
                                Life = 0.5, Max = 0.5, Col = p.Col, Size = 2
                            });
                            if (p.VY >= -25) { Explode(p.X, p.Y, p.Col); dead = true; }
                            break;

                        case 1:   // искра взрыва (Ph — во сколько раз слабее гравитация)
                            p.VX *= drag;
                            p.VY = p.VY * drag + 170 * (p.Ph > 0 ? p.Ph : 1) * dt;
                            p.X += p.VX * dt;
                            p.Y += p.VY * dt;
                            p.Life -= dt;
                            if (p.Life <= 0) dead = true;
                            break;

                        case 2:   // конфетти сверху
                            p.Ph += dt * 4;
                            p.X += (p.VX + 40 * Math.Sin(p.Ph)) * dt;
                            p.Y += p.VY * dt;
                            p.Life -= dt;
                            if (p.Life <= 0 || p.Y > _h + 10) dead = true;
                            break;

                        case 4:   // конфетти из пушки: сначала летит по дуге, потом кружит вниз
                            p.Ph += dt * 5;
                            p.VX = p.VX * Math.Pow(0.97, dt * 60) + 18 * Math.Sin(p.Ph) * dt * 60 * 0.02;
                            p.VY = Math.Min(p.VY + 520 * dt, 150 + 40 * Math.Cos(p.Ph));
                            p.X += p.VX * dt;
                            p.Y += p.VY * dt;
                            p.Life -= dt;
                            if (p.Life <= 0 || p.Y > _h + 10) dead = true;
                            break;

                        default:  // блёстка за ракетой
                            p.X += p.VX * dt;
                            p.Y += p.VY * dt;
                            p.Life -= dt;
                            if (p.Life <= 0) dead = true;
                            break;
                    }

                    if (dead)
                    {
                        _a[i] = _a[_n - 1];
                        _n--;
                        i--;
                    }
                    else
                    {
                        _a[i] = p;
                    }
                }
            }

            protected override void OnRender(DrawingContext dc)
            {
                for (int i = 0; i < _n; i++)
                {
                    var p = _a[i];
                    int level;
                    double rad = p.Size * 0.5;

                    if (p.Kind == 0) level = 5;
                    else if (p.Kind == 2 || p.Kind == 4) level = p.Life > 1 ? 5 : Math.Max(0, (int)(p.Life * 5));
                    else
                    {
                        double f = p.Max > 0 ? p.Life / p.Max : 0;
                        level = Math.Max(0, Math.Min(5, (int)(f * 6)));
                        if (p.Kind == 1) rad *= 0.5 + 0.5 * f;
                    }

                    dc.DrawEllipse(Br[p.Col][level], null, new Point(p.X, p.Y), rad, rad);
                }
            }
        }
    }
}
