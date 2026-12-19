using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DreamIsland
{
    /// <summary>
    /// На каком мониторе живёт остров. Режимы: основной, конкретный монитор, «где активное окно»,
    /// «где курсор» (остров сам перелетает за вами). Колонки и разбор картинки для видео работают на том же мониторе.
    /// </summary>
    public partial class MainWindow
    {
        private DisplayInfo _mon;
        private string _monMode = "primary";      // primary | follow | cursor | имя монитора
        private double _monOx, _monOy;            // левый верхний угол монитора в единицах WPF (для колонок)

        private string _monCandidate = "";
        private int _monVotes;
        private bool _monMoving;

        private readonly DispatcherTimer _monTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        private readonly DispatcherTimer _monDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };

        private void InitMonitors()
        {
            _monMode = AppSettings.GetString("monitor", "primary");
            _monAnim = AppSettings.GetString("monanim", "slide");
            _mon = PickMonitor();
            ApplyMonitorGeometry(_mon);
            MoveIsland(false);

            _monTick.Tick += (s, e) => MonitorTick();
            _monDebounce.Tick += (s, e) => { _monDebounce.Stop(); SwitchMonitor(PickMonitor(), false); };
            SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
            UpdateMonitorTimer();
        }

        private void DisposeMonitors()
        {
            _monTick.Stop();
            _monDebounce.Stop();
            SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        }

        /// <summary>Подключили или отключили монитор, сменили разрешение: Windows сообщает об этом пачкой, ждём паузу.</summary>
        private void OnDisplaysChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() => { _monDebounce.Stop(); _monDebounce.Start(); }));
        }

        private DisplayInfo PickMonitor()
        {
            DisplayInfo m = null;
            switch (_monMode)
            {
                case "follow": m = Displays.Foreground(); break;
                case "cursor": m = Displays.Cursor(); break;
                case "primary": m = Displays.Primary(); break;
                default: m = Displays.ByName(_monMode); break;   // отключённый монитор → основной
            }
            return m ?? _mon ?? Displays.Primary();
        }

        private void UpdateMonitorTimer()
        {
            if (_monMode == "follow" || _monMode == "cursor") _monTick.Start();
            else _monTick.Stop();
        }

        /// <summary>Из окна настроек.</summary>
        private void SetMonitorMode(string mode)
        {
            AppSettings.SetString("monitor", mode);
            _monMode = mode;
            _monCandidate = "";
            _monVotes = 0;
            UpdateMonitorTimer();
            SwitchMonitor(PickMonitor(), true);
        }

        private void MonitorTick()
        {
            if (_monMoving) return;

            var target = PickMonitor();
            if (target.SameAs(_mon)) { _monCandidate = ""; _monVotes = 0; return; }

            // перелетаем, только если новый монитор «держится» два тика подряд: мышь, пролетевшая через край, не считается
            if (target.Name != _monCandidate) { _monCandidate = target.Name; _monVotes = 1; return; }
            if (++_monVotes < 2) return;

            _monCandidate = "";
            _monVotes = 0;
            SwitchMonitor(target, true);
        }

        private void SwitchMonitor(DisplayInfo target, bool animate)
        {
            if (target == null) return;

            bool moved = !target.SameAs(_mon);
            _monPrev = _mon;
            _mon = target;
            ApplyMonitorGeometry(target);

            // колонки стояли на старом мониторе — пусть уйдут, на новом появятся сами
            if (moved)
            {
                if (_spkL != null) _spkL.Retire();
                if (_spkR != null) _spkR.Retire();
            }
            MoveIsland(animate && moved);
            if (moved && _fxReady) ApplyScreenFx();   // эффекты экрана переезжают вместе с островом
        }

        private void ApplyMonitorGeometry(DisplayInfo m)
        {
            Displays.Current = m;
            double k = Displays.PxToDip;
            _monOx = m.Left * k;
            _monOy = m.Top * k;
            _scr.SetRect(m.Left, m.Top, m.Width, m.Height);   // видео-режим смотрит на тот же монитор
        }

        // ---------- анимация перелёта ----------
        // slide: уезжает в сторону нового монитора и выезжает с противоположной; pop: схлопывается и пружинисто раздувается;
        // warp: сжимается в луч и разворачивается; drop: старая (вверх и вниз).
        // Окно «прыгает» на другой монитор, только пока полностью прозрачно: так не бывает рывков масштаба при разном DPI.
        private DisplayInfo _monPrev;
        private string _monAnim = "slide";
        private ScaleTransform _fxScale;
        private TranslateTransform _fxMove;

        /// <summary>Из окна настроек: сохраняет стиль и сразу проигрывает его на месте, чтобы было видно, как выглядит.</summary>
        private void SetMonitorAnim(string style)
        {
            _monAnim = style;
            AppSettings.SetString("monanim", style);
            if (_monMoving || _mon == null) return;
            _monPrev = _mon;
            MoveIsland(true);
        }

        private bool EnsureFx()
        {
            if (_fxScale != null) return true;
            var host = Content as FrameworkElement;
            if (host == null) return false;

            _fxScale = new ScaleTransform(1, 1);
            _fxMove = new TranslateTransform();
            var g = new TransformGroup();
            g.Children.Add(_fxScale);
            g.Children.Add(_fxMove);
            host.RenderTransformOrigin = new Point(0.5, 0);
            host.RenderTransform = g;
            return true;
        }

        private void ResetFx()
        {
            if (_fxScale == null) return;
            _fxScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _fxScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _fxMove.BeginAnimation(TranslateTransform.XProperty, null);
            BeginAnimation(OpacityProperty, null);
            _fxScale.ScaleX = 1;
            _fxScale.ScaleY = 1;
            _fxMove.X = 0;
            Opacity = 1;
        }

        /// <summary>Ставит остров по центру верхней кромки текущего монитора; при перелёте играет выбранную анимацию.</summary>
        private void MoveIsland(bool animate)
        {
            double k = Displays.PxToDip;
            double left = _monOx + (_mon.Width * k - Width) / 2;
            double top = _monOy + 6;

            BeginAnimation(LeftProperty, null);
            BeginAnimation(TopProperty, null);
            ResetFx();

            if (!animate || !IsVisible || !SystemParameters.ClientAreaAnimation)
            {
                Left = left;
                Top = top;
                return;
            }

            if (_monAnim == "drop" || !EnsureFx())
            {
                MoveIslandDrop(left, top);
                return;
            }

            _monMoving = true;
            double dir = (_monPrev != null && _mon.Left < _monPrev.Left) ? -1 : 1;
            const double Shift = 110;

            // стартовое состояние «входа» и длительности для каждого стиля
            double outMs, inMs, outSx, outSy, outX, inSx, inSy, inX;
            IEasingFunction outEase = new CubicEase { EasingMode = EasingMode.EaseIn };
            IEasingFunction inEase;

            switch (_monAnim)
            {
                case "pop":
                    outMs = 170; inMs = 560;
                    outSx = 0.08; outSy = 0.08; outX = 0;
                    inSx = 0.08; inSy = 0.08; inX = 0;
                    inEase = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 5 };
                    break;
                case "warp":
                    outMs = 150; inMs = 420;
                    outSx = 0.02; outSy = 1.45; outX = 0;
                    inSx = 0.02; inSy = 1.45; inX = 0;
                    inEase = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
                    break;
                default:   // slide
                    outMs = 200; inMs = 420;
                    outSx = 1; outSy = 1; outX = dir * Shift;
                    inSx = 1; inSy = 1; inX = -dir * Shift;
                    inEase = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };
                    break;
            }

            var outDur = TimeSpan.FromMilliseconds(outMs);
            var opOut = new DoubleAnimation(0, outDur) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            opOut.Completed += (s, e) =>
            {
                // окно сейчас невидимо: можно безопасно переехать на другой монитор
                ResetFx();
                BeginAnimation(LeftProperty, null);
                BeginAnimation(TopProperty, null);
                Left = left;
                Top = top;

                _fxScale.ScaleX = inSx;
                _fxScale.ScaleY = inSy;
                _fxMove.X = inX;
                Opacity = 0;

                var inDur = TimeSpan.FromMilliseconds(inMs);
                var opIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Math.Min(inMs, 200)));
                opIn.Completed += (s2, e2) =>
                {
                    ResetFx();
                    Left = left;
                    Top = top;
                    _monMoving = false;
                };

                if (inSx != 1) _fxScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                    new DoubleAnimation(inSx, 1, inDur) { EasingFunction = inEase });
                if (inSy != 1) _fxScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                    new DoubleAnimation(inSy, 1, inDur) { EasingFunction = inEase });
                if (inX != 0) _fxMove.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(inX, 0, inDur) { EasingFunction = inEase });
                BeginAnimation(OpacityProperty, opIn);
            };

            if (outSx != 1) _fxScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(outSx, outDur) { EasingFunction = outEase });
            if (outSy != 1) _fxScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(outSy, outDur) { EasingFunction = outEase });
            if (outX != 0) _fxMove.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(outX, outDur) { EasingFunction = outEase });
            BeginAnimation(OpacityProperty, opOut);
        }

        /// <summary>Старая анимация: уезжает вверх и выезжает сверху на новом месте.</summary>
        private void MoveIslandDrop(double left, double top)
        {
            _monMoving = true;
            double hidden = top - 90;

            var up = new DoubleAnimation(hidden, TimeSpan.FromMilliseconds(170))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            up.Completed += (s, e) =>
            {
                BeginAnimation(TopProperty, null);
                Left = left;
                Top = hidden;

                var down = new DoubleAnimation(hidden, top, TimeSpan.FromMilliseconds(320))
                { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } };
                down.Completed += (s2, e2) =>
                {
                    BeginAnimation(TopProperty, null);
                    Top = top;
                    _monMoving = false;
                };
                BeginAnimation(TopProperty, down);
            };
            BeginAnimation(TopProperty, up);
        }
    }
}
