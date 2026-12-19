using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace DreamIsland
{
    /// <summary>
    /// Карточка поздравления под островом: маленькая строка сверху, крупный текст и, если нужно, подпись.
    /// Цвета берутся из выбранной темы острова. Закрывается кликом или сама.
    /// </summary>
    internal sealed class GreetingWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        private readonly TranslateTransform _slide = new TranslateTransform();
        private readonly DispatcherTimer _life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        private bool _closing;

        public bool IsDead { get; private set; }

        public GreetingWindow(IslandTheme t, string head, string title, string sub)
        {
            Title = "DreamIsland: поздравление";
            Width = 460;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            };
            Closed += (s, e) => { IsDead = true; _life.Stop(); };

            var accent = new SolidColorBrush(t.Accent);
            var text = new SolidColorBrush(t.Text);
            var dim = new SolidColorBrush(Color.FromArgb(0xB0, t.Text.R, t.Text.G, t.Text.B));

            var stack = new StackPanel { Margin = new Thickness(22, 16, 22, 18), HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = head, Foreground = accent, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = title, Foreground = text, FontSize = 25, FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            });
            if (!string.IsNullOrWhiteSpace(sub))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = sub, Foreground = dim, FontSize = 14, TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0)
                });
            }

            var card = new Border
            {
                CornerRadius = new CornerRadius(22),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                BorderBrush = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(t.EdgeA, 0), new GradientStop(t.EdgeB, 0.5), new GradientStop(t.EdgeC, 1)
                    }, new Point(0, 0), new Point(1, 1)),
                Background = new LinearGradientBrush(
                    Color.FromArgb(0xF4, t.GlassTop.R, t.GlassTop.G, t.GlassTop.B),
                    Color.FromArgb(0xF8, t.GlassBottom.R, t.GlassBottom.G, t.GlassBottom.B), 90),
                Child = stack
            };
            if (!AppSettings.GetBool("lowgpu"))
                card.Effect = new DropShadowEffect { Color = t.Accent, BlurRadius = 30, ShadowDepth = 0, Opacity = 0.45 };
            card.MouseLeftButtonUp += (s, e) => Dismiss();

            var outer = new Grid { Margin = new Thickness(16), RenderTransform = _slide };
            outer.Children.Add(card);
            Content = outer;

            _life.Tick += (s, e) => { _life.Stop(); Dismiss(); };

            Opacity = 0;
            Loaded += (s, e) =>
            {
                _life.Start();
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
                _slide.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(-34, 0, TimeSpan.FromMilliseconds(520))
                    { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } });
            };
        }

        public void Dismiss()
        {
            if (_closing) return;
            _closing = true;
            _life.Stop();

            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
            fade.Completed += (s, e) => { try { Close(); } catch { } };
            BeginAnimation(OpacityProperty, fade);
        }

        public void CloseNow()
        {
            _closing = true;
            IsDead = true;
            _life.Stop();
            try { Close(); } catch { }
        }
    }
}
