using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DreamIsland
{
    /// <summary>Оформление острова: цвета, кромка, тонировка стекла и «погода» внутри (снег, летучие мыши, сердечки...).</summary>
    internal sealed class IslandTheme
    {
        public string Key, Name, Deco;
        public Color Base, Accent, Text, EdgeA, EdgeB, EdgeC, GlassTop, GlassBottom;
    }

    /// <summary>
    /// Темы острова: обычная, новогодняя, хэллоуин, 14 февраля, сакура, киберпанк, океан и «авто» (по дате).
    /// Выбор хранится в settings.txt (ключ theme). Частицы рисуются обычными фигурами WPF на лёгком слое под текстом.
    /// </summary>
    public partial class MainWindow
    {
        private static Color ThC(uint argb)
        {
            return Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        }

        private static Brush ThBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        internal static readonly IslandTheme[] Themes =
        {
            new IslandTheme { Key = "classic",   Name = "Обычная",          Deco = "none",
                Base = ThC(0xFF000000), Accent = ThC(0xFF30D158), Text = ThC(0xFFFFFFFF),
                EdgeA = ThC(0x5AFFFFFF), EdgeB = ThC(0x10FFFFFF), EdgeC = ThC(0x2AA78BFA),
                GlassTop = ThC(0xC4140E26), GlassBottom = ThC(0xDC040408) },

            new IslandTheme { Key = "newyear",   Name = "\U0001F384 Новогодняя", Deco = "newyear",
                Base = ThC(0xFF030B14), Accent = ThC(0xFF7DD3FC), Text = ThC(0xFFE8F6FF),
                EdgeA = ThC(0x80FFFFFF), EdgeB = ThC(0x287DD3FC), EdgeC = ThC(0x70FF4D4D),
                GlassTop = ThC(0xC40A1A2E), GlassBottom = ThC(0xDC020810) },

            new IslandTheme { Key = "halloween", Name = "\U0001F383 Хэллоуин",   Deco = "halloween",
                Base = ThC(0xFF0D0500), Accent = ThC(0xFFFF7A18), Text = ThC(0xFFFFB36B),
                EdgeA = ThC(0x80FF7A18), EdgeB = ThC(0x1CFF7A18), EdgeC = ThC(0x70A855F7),
                GlassTop = ThC(0xC42A1204), GlassBottom = ThC(0xDC0A0400) },

            new IslandTheme { Key = "valentine", Name = "\u2764 14 февраля",     Deco = "hearts",
                Base = ThC(0xFF14040A), Accent = ThC(0xFFFF4D8D), Text = ThC(0xFFFFC2D9),
                EdgeA = ThC(0x80FF80B0), EdgeB = ThC(0x20FF4D8D), EdgeC = ThC(0x60FF2D6F),
                GlassTop = ThC(0xC4300A1C), GlassBottom = ThC(0xDC0C0208) },

            new IslandTheme { Key = "sakura",    Name = "\U0001F338 Сакура",      Deco = "petals",
                Base = ThC(0xFF0F060B), Accent = ThC(0xFFF9A8D4), Text = ThC(0xFFFDE2EE),
                EdgeA = ThC(0x70FDE2EE), EdgeB = ThC(0x18F9A8D4), EdgeC = ThC(0x50C4B5FD),
                GlassTop = ThC(0xC4261022), GlassBottom = ThC(0xDC0A0408) },

            new IslandTheme { Key = "cyber",     Name = "\u26A1 Киберпанк",       Deco = "cyber",
                Base = ThC(0xFF02050C), Accent = ThC(0xFF00F0FF), Text = ThC(0xFF8CF8FF),
                EdgeA = ThC(0xA000F0FF), EdgeB = ThC(0x1800F0FF), EdgeC = ThC(0xA0FF2BD6),
                GlassTop = ThC(0xC4061A2E), GlassBottom = ThC(0xDC04020C) },

            new IslandTheme { Key = "ocean",     Name = "\U0001F30A Океан",       Deco = "bubbles",
                Base = ThC(0xFF010A10), Accent = ThC(0xFF2DD4BF), Text = ThC(0xFFB6FFF3),
                EdgeA = ThC(0x702DD4BF), EdgeB = ThC(0x182DD4BF), EdgeC = ThC(0x5038BDF8),
                GlassTop = ThC(0xC4062A34), GlassBottom = ThC(0xDC01080C) },
        };

        private IslandTheme _theme = Themes[0];
        private string _themeSetting = "classic";      // ключ темы или "auto"
        private Color _themeBase = Colors.Black;       // цвет фона острова в покое (эмоции возвращают его после видео)

        // ---------- слой с частицами ----------
        private sealed class Particle
        {
            public Shape S;
            public int Kind;                  // 0 падает, 1 всплывает, 2 летит вбок, 3 строка развёртки, 4 искра-вспышка
            public double X, Y, VX, VY, Ph, Sp, Op, Vr, Wob, Life;
            public bool Fresh = true;
            public ScaleTransform Flap;       // взмах крыльев
            public RotateTransform Rt;        // вращение лепестка
        }

        private Canvas _decoCanvas;
        private readonly List<Particle> _parts = new List<Particle>();
        private readonly List<Ellipse> _bulbs = new List<Ellipse>();
        private readonly DispatcherTimer _decoTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        private readonly DispatcherTimer _themeAuto = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        private readonly Random _decoRnd = new Random();
        private DateTime _decoLast = DateTime.UtcNow;
        private double _decoT;

        private static readonly Geometry HeartGeo = MakeGeo("M5,9 C-4,3 0,-2 5,2.5 C10,-2 14,3 5,9 Z");
        private static readonly Geometry BatGeo = MakeGeo("M0,3 Q2,-1 5,2 L6,0 L7,2 Q10,-1 12,3 Q9,2 8,5 L6,3 L4,5 Q3,2 0,3 Z");

        private static Geometry MakeGeo(string data)
        {
            var g = Geometry.Parse(data);
            g.Freeze();
            return g;
        }

        // ---------- выбор темы ----------

        public static string[] ThemeTitleList()
        {
            var l = new List<string>();
            foreach (var t in Themes) l.Add(t.Name);
            l.Add("\U0001F4C5 Авто (по дате)");
            return l.ToArray();
        }

        public static string[] ThemeKeyList()
        {
            var l = new List<string>();
            foreach (var t in Themes) l.Add(t.Key);
            l.Add("auto");
            return l.ToArray();
        }

        /// <summary>Авто-режим: праздники подставляются сами, в остальное время обычная тема.</summary>
        private static string AutoThemeKey(DateTime d)
        {
            int md = d.Month * 100 + d.Day;
            if (md >= 1210 || md <= 112) return "newyear";
            if (md >= 1020 && md <= 1102) return "halloween";
            if (md >= 208 && md <= 214) return "valentine";
            if (md >= 325 && md <= 420) return "sakura";
            return "classic";
        }

        private IslandTheme ResolveTheme()
        {
            string key = _themeSetting == "auto" ? AutoThemeKey(DateTime.Now) : _themeSetting;
            foreach (var t in Themes) if (t.Key == key) return t;
            return Themes[0];
        }

        private void InitTheme()
        {
            _themeSetting = AppSettings.GetString("theme", "classic");
            _decoTick.Tick += (s, e) => DecoTick();
            _themeAuto.Tick += (s, e) => { if (_themeSetting == "auto") ApplyTheme(ResolveTheme()); };
            _themeAuto.Start();
            ApplyTheme(ResolveTheme());
        }

        private void DisposeTheme()
        {
            _decoTick.Stop();
            _themeAuto.Stop();
        }

        /// <summary>Из окна настроек.</summary>
        private void SetTheme(string key)
        {
            _themeSetting = key;
            AppSettings.SetString("theme", key);
            ApplyTheme(ResolveTheme());
        }

        private Brush ThemeGlassBrush()
        {
            return new LinearGradientBrush(_theme.GlassTop, _theme.GlassBottom, 90);
        }

        private void ApplyTheme(IslandTheme t)
        {
            _theme = t;
            _themeBase = t.Base;

            // фон: если сейчас не играет видео-режим, красим сразу (эмоции сами перекрасят при следующем кадре)
            _islandBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            if (_state != IslandState.Emo) _islandBrush.Color = t.Base;

            Island.BorderBrush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(t.EdgeA, 0),
                    new GradientStop(t.EdgeB, 0.5),
                    new GradientStop(t.EdgeC, 1)
                }, new Point(0, 0), new Point(1, 1));

            if (_glassTint != null) _glassTint.Background = ThemeGlassBrush();

            DateText.Foreground = ThBrush(t.Text);

            // без музыки акцент (кольцо, свечение) берётся из темы; с музыкой остаётся цвет обложки
            if (!_hasMedia) SetAccent(t.Accent);

            BuildDeco(t.Deco);

            // рамка создана заново: возвращаем «дыхание» и перерисовываем эффекты экрана под тему
            ApplyIslandBreath();
            if (_fxReady) ApplyScreenFx();
        }

        // ---------- частицы ----------

        private bool EnsureDecoCanvas()
        {
            if (_decoCanvas != null) return true;
            var host = Island.Child as Grid;
            if (host == null) return false;

            _decoCanvas = new Canvas { IsHitTestVisible = false };
            Grid.SetRowSpan(_decoCanvas, 99);
            Grid.SetColumnSpan(_decoCanvas, 99);
            _decoCanvas.SizeChanged += (s, e) =>
            {
                double r = Island.CornerRadius.TopLeft;
                _decoCanvas.Clip = new RectangleGeometry(new Rect(0, 0, _decoCanvas.ActualWidth, _decoCanvas.ActualHeight), r, r);
            };

            // над стеклом, но под текстом и обложкой
            int idx = _glassLayer != null ? host.Children.IndexOf(_glassLayer) + 1 : 0;
            host.Children.Insert(idx < 0 ? 0 : idx, _decoCanvas);
            return true;
        }

        private Particle AddPart(Shape s, int kind, double opacity)
        {
            var p = new Particle { S = s, Kind = kind, Op = opacity };
            p.Ph = _decoRnd.NextDouble() * 6.28;
            p.Sp = 0.8 + _decoRnd.NextDouble() * 1.6;
            s.Opacity = opacity;
            _decoCanvas.Children.Add(s);
            _parts.Add(p);
            return p;
        }

        private double Rnd(double a, double b)
        {
            return a + _decoRnd.NextDouble() * (b - a);
        }

        private void BuildDeco(string deco)
        {
            _decoTick.Stop();
            _parts.Clear();
            _bulbs.Clear();
            if (_decoCanvas != null) _decoCanvas.Children.Clear();
            if (deco == "none" || _lowGpu || !EnsureDecoCanvas()) return;

            switch (deco)
            {
                case "newyear":
                    for (int i = 0; i < 14; i++) AddSnow();
                    var colors = new[] { ThC(0xFFFF4D4D), ThC(0xFFFFD166), ThC(0xFF4ADE80), ThC(0xFF60A5FA) };
                    for (int i = 0; i < 12; i++)
                    {
                        var b = new Ellipse { Width = 4, Height = 5, Fill = ThBrush(colors[i % colors.Length]) };
                        _decoCanvas.Children.Add(b);
                        _bulbs.Add(b);
                    }
                    break;

                case "halloween":
                    for (int i = 0; i < 9; i++)
                    {
                        var e = new Ellipse { Width = Rnd(1.5, 3), Height = Rnd(1.5, 3), Fill = ThBrush(ThC(0xFFFF7A18)) };
                        var p = AddPart(e, 1, Rnd(0.5, 0.95));
                        p.VY = -Rnd(8, 22);
                        p.VX = Rnd(-3, 3);
                    }
                    for (int i = 0; i < 2; i++)
                    {
                        double k = Rnd(1.0, 1.5);
                        var flap = new ScaleTransform(1, 1);
                        var bat = new System.Windows.Shapes.Path
                        {
                            Data = BatGeo, Stretch = Stretch.Fill, Width = 12 * k, Height = 6 * k,
                            Fill = ThBrush(ThC(0xFFA855F7)),
                            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = flap
                        };
                        var p = AddPart(bat, 2, 0.6);
                        p.Flap = flap;
                        p.VX = Rnd(22, 40);
                        p.Wob = Rnd(2, 5);
                    }
                    break;

                case "hearts":
                    for (int i = 0; i < 9; i++)
                    {
                        double sz = Rnd(5, 9);
                        var h = new System.Windows.Shapes.Path
                        {
                            Data = HeartGeo, Stretch = Stretch.Fill, Width = sz, Height = sz * 0.9,
                            Fill = ThBrush(i % 3 == 0 ? ThC(0xFFFFC2D9) : ThC(0xFFFF4D8D))
                        };
                        var p = AddPart(h, 1, Rnd(0.45, 0.9));
                        p.VY = -Rnd(7, 16);
                        p.VX = 0;
                    }
                    break;

                case "petals":
                    for (int i = 0; i < 12; i++)
                    {
                        var rt = new RotateTransform(Rnd(0, 360));
                        var petal = new Ellipse
                        {
                            Width = Rnd(4, 6), Height = Rnd(2.5, 3.5),
                            Fill = ThBrush(i % 2 == 0 ? ThC(0xFFF9A8D4) : ThC(0xFFFDE2EE)),
                            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = rt
                        };
                        var p = AddPart(petal, 0, Rnd(0.55, 0.95));
                        p.Rt = rt;
                        p.VY = Rnd(9, 18);
                        p.VX = Rnd(5, 12);
                        p.Vr = Rnd(-90, 90);
                    }
                    break;

                case "cyber":
                    for (int i = 0; i < 7; i++)
                    {
                        var r = new Rectangle
                        {
                            Width = Rnd(8, 26), Height = 1,
                            Fill = ThBrush(i % 2 == 0 ? ThC(0xFF00F0FF) : ThC(0xFFFF2BD6))
                        };
                        var p = AddPart(r, 2, Rnd(0.35, 0.8));
                        p.VX = Rnd(70, 160);
                        p.Wob = 0;
                    }
                    var scan = new Rectangle { Height = 1, Fill = ThBrush(ThC(0xFF00F0FF)) };
                    AddPart(scan, 3, 0.18);
                    break;

                case "bubbles":
                    for (int i = 0; i < 10; i++)
                    {
                        double sz = Rnd(2.5, 6);
                        var b = new Ellipse
                        {
                            Width = sz, Height = sz,
                            Stroke = ThBrush(ThC(0xFFB6FFF3)), StrokeThickness = 0.8
                        };
                        var p = AddPart(b, 1, Rnd(0.35, 0.8));
                        p.VY = -Rnd(10, 26);
                        p.VX = 0;
                    }
                    break;
            }

            _decoLast = DateTime.UtcNow;
            _decoTick.Start();
        }

        private void AddSnow()
        {
            double sz = Rnd(1.5, 3.5);
            var e = new Ellipse { Width = sz, Height = sz, Fill = Brushes.White };
            var p = AddPart(e, 0, Rnd(0.4, 0.95));
            p.VY = Rnd(8, 22);
            p.VX = 0;
        }

        private void DecoTick()
        {
            if (_decoCanvas == null || !IsVisible) return;

            var now = DateTime.UtcNow;
            double dt = (now - _decoLast).TotalSeconds;
            _decoLast = now;
            if (dt <= 0 || dt > 0.2) dt = 0.04;
            _decoT += dt;

            double W = _decoCanvas.ActualWidth, H = _decoCanvas.ActualHeight;
            if (W < 20 || H < 10) return;

            // искры-вспышки (при уведомлениях): летят из центра и гаснут
            for (int j = _parts.Count - 1; j >= 0; j--)
            {
                var b = _parts[j];
                if (b.Kind != 4) continue;
                b.Life -= dt;
                if (b.Life <= 0)
                {
                    _decoCanvas.Children.Remove(b.S);
                    _parts.RemoveAt(j);
                    continue;
                }
                b.X += b.VX * dt;
                b.Y += b.VY * dt;
                b.S.Opacity = Math.Min(1, b.Life / 0.35);
                Canvas.SetLeft(b.S, b.X);
                Canvas.SetTop(b.S, b.Y);
            }

            foreach (var p in _parts)
            {
                if (p.Kind == 4) continue;
                if (p.Fresh)
                {
                    p.X = _decoRnd.NextDouble() * W;
                    p.Y = _decoRnd.NextDouble() * H;
                    p.Fresh = false;
                }

                switch (p.Kind)
                {
                    case 0:   // падает (снег, лепестки)
                        p.X += (p.VX + 6 * Math.Sin(_decoT * p.Sp + p.Ph)) * dt;
                        p.Y += p.VY * dt;
                        if (p.Y > H + 4) { p.Y = -5; p.X = _decoRnd.NextDouble() * W; }
                        if (p.X > W + 4) p.X = -4;
                        if (p.X < -6) p.X = W;
                        if (p.Rt != null) p.Rt.Angle += p.Vr * dt;
                        break;

                    case 1:   // всплывает (искры, сердечки, пузыри)
                        p.X += (p.VX + 5 * Math.Sin(_decoT * p.Sp + p.Ph)) * dt;
                        p.Y += p.VY * dt;
                        if (p.Y < -8) { p.Y = H + 4; p.X = _decoRnd.NextDouble() * W; }
                        if (p.X > W + 4) p.X = -4;
                        if (p.X < -6) p.X = W;
                        p.S.Opacity = p.Op * Math.Min(1, Math.Max(0, p.Y / (H * 0.6)));
                        break;

                    case 2:   // летит слева направо (летучие мыши, полосы)
                        p.X += p.VX * dt;
                        if (p.X > W + 30)
                        {
                            p.X = -30 - _decoRnd.NextDouble() * 80;
                            p.Y = _decoRnd.NextDouble() * H;
                        }
                        if (p.Flap != null) p.Flap.ScaleY = 0.35 + 0.65 * Math.Abs(Math.Cos(_decoT * 11 + p.Ph));
                        break;

                    case 3:   // строка развёртки
                        p.Y += H * 0.42 * dt;
                        if (p.Y > H) p.Y = 0;
                        p.S.Width = W;
                        break;
                }

                double y = p.Y;
                if (p.Kind == 2 && p.Wob > 0) y += p.Wob * Math.Sin(_decoT * 3 + p.Ph);
                Canvas.SetLeft(p.S, p.X);
                Canvas.SetTop(p.S, y);
            }

            // гирлянда по нижней кромке: лампочки мигают по очереди
            int n = _bulbs.Count;
            for (int i = 0; i < n; i++)
            {
                double frac = (i + 0.5) / n;
                Canvas.SetLeft(_bulbs[i], frac * W - 2);
                Canvas.SetTop(_bulbs[i], H - 6 - 2.5 * Math.Sin(Math.PI * frac));
                _bulbs[i].Opacity = H < 24 ? 0 : 0.3 + 0.7 * (0.5 + 0.5 * Math.Sin(_decoT * 3.2 + i * 1.3));
            }

            // нечего анимировать — таймер не гоняем
            if (_parts.Count == 0 && _bulbs.Count == 0) _decoTick.Stop();
        }
    }
}
