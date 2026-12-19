using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DreamIsland
{
    /// <summary>
    /// Эффекты: «погода» на весь экран (снег, лепестки, сердечки, летучие мыши, пузырьки, неон) с гирляндой,
    /// «дыхание» рамки острова и искры при уведомлениях. Всё включается на вкладке «Праздники».
    /// Эффекты экрана работают по кнопке или автоматически в праздничные даты (как автотема),
    /// отключены при «Экономии видеопамяти» и прячутся, пока на экране игра или видео в полный экран.
    /// </summary>
    public partial class MainWindow
    {
        [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

        private ScreenFxWindow _sfx;
        private bool _fxReady;
        private DateTime _lastBurst = DateTime.MinValue;
        private readonly DispatcherTimer _sfxTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

        private void InitEffects()
        {
            _fxReady = true;
            _sfxTimer.Tick += (s, e) => ScreenFxTick();
            _sfxTimer.Start();
            ApplyScreenFx();
            ApplyIslandBreath();
        }

        private void DisposeEffects()
        {
            _sfxTimer.Stop();
            if (_sfx != null && !_sfx.IsDead) _sfx.CloseNow();
        }

        // ---------- эффекты на весь экран ----------

        private bool ScreenFxWanted()
        {
            if (_lowGpu) return false;
            string mode = HolidayConfig.Current.FxMode;
            if (mode == "on") return true;
            if (mode == "auto") return AutoThemeKey(DateTime.Now) != "classic";   // праздничные даты, как у автотемы
            return false;
        }

        private static string ThemeDecoOf(string themeKey)
        {
            foreach (var t in Themes) if (t.Key == themeKey) return t.Deco;
            return "none";
        }

        /// <summary>Какой эффект рисовать: выбранный вручную или тот, что подходит теме (или сезону, если тема обычная).</summary>
        private string ScreenFxKind()
        {
            string k = HolidayConfig.Current.FxKind;
            if (k != "theme") return k;

            string deco = _theme.Deco;
            if (deco == "none") deco = ThemeDecoOf(AutoThemeKey(DateTime.Now));

            switch (deco)
            {
                case "halloween": return "halloween";
                case "hearts": return "hearts";
                case "petals": return "petals";
                case "cyber": return "cyber";
                case "bubbles": return "bubbles";
                default: return "snow";
            }
        }

        private static bool IsFullscreenBusy()
        {
            try
            {
                int st;
                // 2 — приложение на весь экран, 3 — Direct3D-игра на весь экран, 4 — режим презентации
                return SHQueryUserNotificationState(out st) == 0 && (st == 2 || st == 3 || st == 4);
            }
            catch { return false; }
        }

        /// <summary>Пересоздаёт окно эффектов по текущим настройкам (или убирает его).</summary>
        private void ApplyScreenFx()
        {
            if (_sfx != null && !_sfx.IsDead) _sfx.CloseNow();
            _sfx = null;
            if (!ScreenFxWanted()) return;

            var cfg = HolidayConfig.Current;
            var m = _mon ?? Displays.Primary();
            double k = Displays.PxToDip;

            var w = new ScreenFxWindow(m.Left * k, m.Top * k, m.Width * k, m.Height * k, ScreenFxKind(), cfg.FxLevel, cfg.Garland);
            _sfx = w;
            w.Show();
            w.SetHidden(IsFullscreenBusy());
        }

        private void ScreenFxTick()
        {
            bool want = ScreenFxWanted();
            bool alive = _sfx != null && !_sfx.IsDead;

            if (want && !alive) ApplyScreenFx();
            else if (!want && alive) { _sfx.CloseNow(); _sfx = null; }
            else if (alive) _sfx.SetHidden(IsFullscreenBusy());
        }

        private bool ScreenFxRunning()
        {
            return _sfx != null && !_sfx.IsDead;
        }

        /// <summary>Кнопка в настройках: включить сейчас или выключить.</summary>
        private void ToggleScreenFx()
        {
            HolidayConfig.Current.FxMode = ScreenFxRunning() ? "off" : "on";
            HolidayConfig.Save();
            ApplyScreenFx();
        }

        /// <summary>Из окна настроек: что-то в эффектах поменялось.</summary>
        private void OnEffectsChanged()
        {
            ApplyScreenFx();
            ApplyIslandBreath();
        }

        // ---------- эффекты самого острова ----------

        /// <summary>«Дыхание»: рамка плавно разгорается и затухает. Вызывается и после смены темы (рамка создаётся заново).</summary>
        private void ApplyIslandBreath()
        {
            var b = Island.BorderBrush;
            if (b == null || b.IsFrozen) return;

            b.BeginAnimation(Brush.OpacityProperty, null);
            if (HolidayConfig.Current.IslandBreath)
            {
                b.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0.35, 1, TimeSpan.FromSeconds(2.2))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                });
            }
        }

        /// <summary>Горсть искр цвета темы из центра острова при уведомлении (не чаще раза в 1,2 секунды).</summary>
        private void IslandBurst()
        {
            if (!HolidayConfig.Current.IslandSparks || _lowGpu) return;

            var now = DateTime.UtcNow;
            if ((now - _lastBurst).TotalSeconds < 1.2) return;
            _lastBurst = now;

            if (!EnsureDecoCanvas()) return;
            double W = _decoCanvas.ActualWidth, H = _decoCanvas.ActualHeight;
            if (W < 20 || H < 10) return;

            var brush = ThBrush(_theme.Accent);
            for (int i = 0; i < 18; i++)
            {
                double ang = _decoRnd.NextDouble() * 6.283;
                double sp = 40 + _decoRnd.NextDouble() * 110;
                var spark = new Ellipse { Width = 2.5, Height = 2.5, Fill = brush };
                var p = AddPart(spark, 4, 1);
                p.X = W / 2;
                p.Y = H / 2;
                p.VX = Math.Cos(ang) * sp * 1.8;   // остров вытянут по горизонтали
                p.VY = Math.Sin(ang) * sp * 0.6;
                p.Life = 0.8 + _decoRnd.NextDouble() * 0.3;
                p.Fresh = false;
            }

            if (!_decoTick.IsEnabled)
            {
                _decoLast = DateTime.UtcNow;
                _decoTick.Start();
            }
        }
    }
}
