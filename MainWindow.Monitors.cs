using System;
using System.Windows;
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
            _mon = target;
            ApplyMonitorGeometry(target);

            // колонки стояли на старом мониторе — пусть уйдут, на новом появятся сами
            if (moved)
            {
                if (_spkL != null) _spkL.Retire();
                if (_spkR != null) _spkR.Retire();
            }
            MoveIsland(animate && moved);
        }

        private void ApplyMonitorGeometry(DisplayInfo m)
        {
            Displays.Current = m;
            double k = Displays.PxToDip;
            _monOx = m.Left * k;
            _monOy = m.Top * k;
            _scr.SetRect(m.Left, m.Top, m.Width, m.Height);   // видео-режим смотрит на тот же монитор
        }

        /// <summary>Ставит остров по центру верхней кромки текущего монитора; при перелёте уезжает вверх и выезжает на новом месте.</summary>
        private void MoveIsland(bool animate)
        {
            double k = Displays.PxToDip;
            double left = _monOx + (_mon.Width * k - Width) / 2;
            double top = _monOy + 6;

            BeginAnimation(LeftProperty, null);
            BeginAnimation(TopProperty, null);

            if (!animate || !IsVisible || !SystemParameters.ClientAreaAnimation)
            {
                Left = left;
                Top = top;
                return;
            }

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
