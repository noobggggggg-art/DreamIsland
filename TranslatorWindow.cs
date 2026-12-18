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
    /// Окошко с переводом. Не забирает фокус (поэтому выделение в вашей программе не сбрасывается),
    /// окрашено в цвета текущей темы острова, само исчезает, а пока над ним мышь — остаётся.
    /// </summary>
    internal sealed class TranslatorWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        private readonly IslandTheme _t;
        private readonly double _slideX, _slideY;
        private readonly TextBlock _head, _src, _out, _copyText;
        private readonly Border _copyBtn;
        private readonly TranslateTransform _slide = new TranslateTransform();
        private readonly DispatcherTimer _life = new DispatcherTimer();
        private bool _closing, _hover;
        private string _translation = "";

        public bool IsDead { get; private set; }

        /// <summary>Кладёт текст в буфер обмена (даёт главное окно, чтобы остров не принял это за новое копирование).</summary>
        public Action<string> CopyText;

        public TranslatorWindow(IslandTheme t, double slideX, double slideY)
        {
            _t = t;
            _slideX = slideX;
            _slideY = slideY;

            Title = "DreamIsland: перевод";
            Width = 360;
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
            var dim = new SolidColorBrush(Color.FromArgb(0xA0, t.Text.R, t.Text.G, t.Text.B));

            // шапка: «EN → RU» и крестик
            _head = new TextBlock { Foreground = accent, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var close = new TextBlock
            {
                Text = "\u2715", Foreground = dim, FontSize = 12, Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 2, 2, 2)
            };
            close.MouseEnter += (s, e) => close.Foreground = text;
            close.MouseLeave += (s, e) => close.Foreground = dim;
            close.MouseLeftButtonUp += (s, e) => Dismiss();

            var header = new Grid();
            header.Children.Add(_head);
            header.Children.Add(close);

            _src = new TextBlock
            {
                Foreground = dim, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 34, Margin = new Thickness(0, 6, 0, 0)
            };

            var line = new Border
            {
                Height = 1, Margin = new Thickness(0, 8, 0, 8),
                Background = new SolidColorBrush(Color.FromArgb(0x30, t.Text.R, t.Text.G, t.Text.B))
            };

            _out = new TextBlock { Foreground = text, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            var scroll = new ScrollViewer
            {
                MaxHeight = 230,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _out
            };

            _copyText = new TextBlock { Text = "Копировать", Foreground = accent, FontSize = 12, FontWeight = FontWeights.SemiBold };
            _copyBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, t.Accent.R, t.Accent.G, t.Accent.B)),
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(0, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                Child = _copyText
            };
            _copyBtn.MouseLeftButtonUp += (s, e) =>
            {
                if (CopyText != null && _translation.Length > 0) CopyText(_translation);
                _copyText.Text = "Скопировано \u2713";
            };

            var stack = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
            stack.Children.Add(header);
            stack.Children.Add(_src);
            stack.Children.Add(line);
            stack.Children.Add(scroll);
            stack.Children.Add(_copyBtn);

            var card = new Border
            {
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1),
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
                card.Effect = new DropShadowEffect { Color = t.Accent, BlurRadius = 24, ShadowDepth = 0, Opacity = 0.35 };

            // отступ вокруг карточки нужен, чтобы тень не обрезалась краем окна
            var outer = new Grid { Margin = new Thickness(14), RenderTransform = _slide };
            outer.Children.Add(card);
            Content = outer;

            card.MouseEnter += (s, e) => { _hover = true; _life.Stop(); };
            card.MouseLeave += (s, e) => { _hover = false; if (!_closing) StartLife(3); };
            _life.Tick += (s, e) => { _life.Stop(); if (!_hover) Dismiss(); };

            Opacity = 0;
            Loaded += (s, e) =>
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                if (_slideX != 0) _slide.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(_slideX, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
                if (_slideY != 0) _slide.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(_slideY, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
            };
        }

        private void StartLife(double seconds)
        {
            _life.Stop();
            _life.Interval = TimeSpan.FromSeconds(seconds);
            _life.Start();
        }

        public void ShowLoading(string source, string toName)
        {
            _head.Text = "Перевод \u2192 " + toName;
            _src.Text = source;
            _out.Text = "Перевожу\u2026";
            _out.Opacity = 0.6;
        }

        public void ShowResult(string source, TranslateResult r)
        {
            _translation = r.Text;
            _head.Text = (string.IsNullOrEmpty(r.From) ? "?" : r.From.ToUpperInvariant()) + " \u2192 " + r.To.ToUpperInvariant();
            _src.Text = source;
            _out.Text = r.Text;
            _out.Opacity = 1;
            _copyText.Text = "Копировать";
            _copyBtn.Visibility = Visibility.Visible;
            if (!_hover) StartLife(Math.Max(6, Math.Min(25, 4 + r.Text.Length / 14.0)));
        }

        public void ShowError(string message)
        {
            _head.Text = "Переводчик";
            _out.Text = message;
            _out.FontSize = 13;
            _out.Opacity = 1;
            if (!_hover) StartLife(6);
        }

        /// <summary>Плавно закрывает окно.</summary>
        public void Dismiss()
        {
            if (_closing) return;
            _closing = true;
            _life.Stop();

            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150));
            fade.Completed += (s, e) => { try { Close(); } catch { } };
            BeginAnimation(OpacityProperty, fade);
        }

        /// <summary>Закрывает сразу (когда открывается новый перевод).</summary>
        public void CloseNow()
        {
            _closing = true;
            _life.Stop();
            try { Close(); } catch { }
        }
    }
}
