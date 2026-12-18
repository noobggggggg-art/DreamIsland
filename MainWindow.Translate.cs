using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace DreamIsland
{
    /// <summary>
    /// Переводчик: выделили текст, нажали сочетание клавиш — остров перевёл и показал окошко
    /// между серединой экрана и его краем. Если ничего не выделено, переводится то, что уже лежит в буфере.
    /// Есть режим «автоперевод»: всё скопированное на другом языке переводится само.
    /// Настройки: Настройки → Переводчик.
    /// </summary>
    public partial class MainWindow
    {
        private const int WM_HOTKEY = 0x0312;
        private const int TrHotkeyBase = 0xD1E0;     // id горячих клавиш: база + номер профиля
        private const int TrMaxProfiles = 12;
        private const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll", EntryPoint = "keybd_event")]
        private static extern void TrKeybd(byte vk, byte scan, uint flags, UIntPtr extra);

        // языки перевода (код для сервиса / название в настройках)
        public static readonly string[] TrLangCodes = { "ru", "en", "uk", "de", "fr", "es", "it", "pl", "tr", "zh-CN", "ja", "ko" };
        public static readonly string[] TrLangNames = { "Русский", "English", "Українська", "Deutsch", "Français", "Español", "Italiano", "Polski", "Türkçe", "中文", "日本語", "한국어" };

        public static readonly string[] TrPosIds = { "bottom", "right", "left" };
        public static readonly string[] TrPosNames = { "Снизу по центру", "Справа", "Слева" };

        private bool _trBusy;
        private IntPtr _trHwnd = IntPtr.Zero;
        private HwndSource _trSrc;
        private TranslatorWindow _trWin;

        private void InitTranslator()
        {
            try
            {
                _trHwnd = new WindowInteropHelper(this).EnsureHandle();
                _trSrc = HwndSource.FromHwnd(_trHwnd);
                if (_trSrc != null) _trSrc.AddHook(TrHook);
            }
            catch { }

            RegisterTrHotkeys(false);
        }

        private void DisposeTranslator()
        {
            try
            {
                if (_trHwnd != IntPtr.Zero)
                    for (int i = 0; i < TrMaxProfiles; i++) UnregisterHotKey(_trHwnd, TrHotkeyBase + i);
            }
            catch { }
            try { if (_trSrc != null) _trSrc.RemoveHook(TrHook); } catch { }
            if (_trWin != null && !_trWin.IsDead) _trWin.CloseNow();
        }

        private IntPtr TrHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int idx = wParam.ToInt32() - TrHotkeyBase;
                var profiles = TranslatorConfig.Current.Profiles;
                if (idx >= 0 && idx < TrMaxProfiles && idx < profiles.Count)
                {
                    handled = true;
                    TranslateSelection(profiles[idx]);
                }
            }
            return IntPtr.Zero;
        }

        /// <summary>Регистрирует сочетания всех профилей заново (после любого изменения в настройках).</summary>
        private void RegisterTrHotkeys(bool toastOnFail)
        {
            if (_trHwnd == IntPtr.Zero) return;
            for (int i = 0; i < TrMaxProfiles; i++) UnregisterHotKey(_trHwnd, TrHotkeyBase + i);

            var cfg = TranslatorConfig.Current;
            if (!cfg.Enabled) return;

            for (int i = 0; i < cfg.Profiles.Count && i < TrMaxProfiles; i++)
            {
                var p = cfg.Profiles[i];
                if (!RegisterHotKey(_trHwnd, TrHotkeyBase + i, p.Mods | MOD_NOREPEAT, p.Vk) && toastOnFail)
                    ShowToast("\uE783", false, Gray, "Переводчик", "«" + p.Name + "»: сочетание занято", Gray, -1, 3000);
            }
        }

        /// <summary>Из окна настроек: конфиг уже сохранён, остаётся перерегистрировать сочетания.</summary>
        private void OnTranslatorChanged()
        {
            RegisterTrHotkeys(true);
        }

        /// <summary>Из окна настроек: пробный перевод по профилю.</summary>
        private void TrTestProfile(int index)
        {
            var profiles = TranslatorConfig.Current.Profiles;
            if (index < 0 || index >= profiles.Count) return;
            ShowTranslation("Hello! This is a test of the DreamIsland translator.", profiles[index], false);
        }

        // ---------- выделенный текст ----------

        private static bool TrKeyIsDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private async void TranslateSelection(TranslatorProfile prof)
        {
            if (!TranslatorConfig.Current.Enabled || _trBusy) return;
            _trBusy = true;   // пока идёт копирование, история буфера острова его не замечает

            string text = null;
            try { text = await CaptureSelectionAsync(prof); } catch { }

            // хвост: уведомления буфера приходят с небольшой задержкой
            var tail = Task.Delay(600).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => _trBusy = false)));

            if (string.IsNullOrWhiteSpace(text))
            {
                ShowToast("\uE8C8", false, Gray, "Переводчик", "выделите текст", Gray, -1, 2000);
                return;
            }
            ShowTranslation(text, prof, false);
        }

        /// <summary>Нажимает Ctrl+C в активном окне, забирает текст и возвращает буфер как был.</summary>
        private async Task<string> CaptureSelectionAsync(TranslatorProfile prof)
        {
            int mainVk = (int)prof.Vk;

            // ждём, пока отпустят само сочетание: иначе Ctrl+C превратится в Ctrl+Alt+C
            for (int i = 0; i < 40; i++)
            {
                if (!TrKeyIsDown(0x11) && !TrKeyIsDown(0x12) && !TrKeyIsDown(0x10) && !TrKeyIsDown(0x5B) && !TrKeyIsDown(0x5C) && !TrKeyIsDown(mainVk)) break;
                await Task.Delay(20);
            }

            string old = null;
            try { if (Clipboard.ContainsText()) old = Clipboard.GetText(); } catch { }

            uint seq = GetClipboardSequenceNumber();
            TrKeybd(0x11, 0, 0, UIntPtr.Zero);
            TrKeybd(0x43, 0, 0, UIntPtr.Zero);
            TrKeybd(0x43, 0, 0x0002, UIntPtr.Zero);
            TrKeybd(0x11, 0, 0x0002, UIntPtr.Zero);

            bool changed = false;
            for (int i = 0; i < 25; i++)
            {
                await Task.Delay(20);
                if (GetClipboardSequenceNumber() != seq) { changed = true; break; }
            }
            if (!changed) return old;   // ничего не выделено: переводим то, что в буфере

            string copied = null;
            for (int i = 0; i < 6 && copied == null; i++)
            {
                try { if (Clipboard.ContainsText()) copied = Clipboard.GetText(); break; }
                catch { await Task.Delay(40); }
            }

            // возвращаем прежний текст в буфер
            if (old != null && copied != old)
            {
                _selfSetText = old;
                _selfSetAt = DateTime.UtcNow;
                for (int i = 0; i < 4; i++)
                {
                    try { Clipboard.SetText(old); break; }
                    catch { await Task.Delay(40); }
                }
            }
            return copied;
        }

        // ---------- показ перевода ----------

        private static bool HasLetters(string s)
        {
            foreach (char c in s) if (char.IsLetter(c)) return true;
            return false;
        }

        private static string TrLangName(string code)
        {
            int i = Array.IndexOf(TrLangCodes, code);
            return i < 0 ? code : TrLangNames[i];
        }

        private void PlaceTranslator(TranslatorWindow w, string place)
        {
            // монитор, где сейчас работаете (там, где активное окно), иначе тот, где остров
            var m = Displays.Foreground() ?? _mon ?? Displays.Primary();
            double k = Displays.PxToDip;

            if (place == "bottom")
            {
                // по центру внизу, над панелью задач; низ окна держится на месте, даже когда окно подрастает под текст
                const double BottomGap = 64;
                double bottom = (m.Top + m.Height) * k - BottomGap;
                w.Left = m.Left * k + (m.Width * k - w.Width) / 2;
                w.Top = bottom - 120;
                w.SizeChanged += (s, e) => { w.Top = bottom - w.ActualHeight; };
                return;
            }

            double frac = place == "left" ? 0.25 : 0.75;   // между серединой экрана и краем
            w.Left = m.Left * k + m.Width * k * frac - w.Width / 2;
            w.Top = m.Top * k + m.Height * k * 0.28;
        }

        private async void ShowTranslation(string text, TranslatorProfile prof, bool auto)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0 || prof == null) return;
            if (text.Length > 3000) text = text.Substring(0, 3000);

            string fallback = prof.Lang == "en" ? "ru" : "en";

            if (auto)
            {
                // автоперевод: показываем окно, только если текст на чужом языке
                var ar = await Translator.TranslateAsync(text, prof, null);
                if (ar.Error != null || Translator.SameLang(ar.From, prof.Lang)) return;
                OpenTranslator(text, ar, prof);
                return;
            }

            if (_trWin != null && !_trWin.IsDead) _trWin.CloseNow();
            var w = NewTranslatorWindow(prof.Place);
            _trWin = w;
            w.ShowLoading(text, TrLangName(prof.Lang));
            PlaceTranslator(w, prof.Place);
            w.Show();

            var r = await Translator.TranslateAsync(text, prof, fallback);
            if (_trWin != w || w.IsDead) return;
            if (r.Error != null) w.ShowError(r.Error);
            else w.ShowResult(text, r);
        }

        private void OpenTranslator(string text, TranslateResult r, TranslatorProfile prof)
        {
            if (_trWin != null && !_trWin.IsDead) _trWin.CloseNow();
            var w = NewTranslatorWindow(prof.Place);
            _trWin = w;
            w.ShowResult(text, r);
            PlaceTranslator(w, prof.Place);
            w.Show();
        }

        private TranslatorWindow NewTranslatorWindow(string place)
        {
            return new TranslatorWindow(_theme, place == "left" ? -30 : (place == "right" ? 30 : 0), place == "bottom" ? 30 : 0)
            {
                CopyText = t =>
                {
                    _selfSetText = t;
                    _selfSetAt = DateTime.UtcNow;
                    try { Clipboard.SetText(t); } catch { }
                }
            };
        }
    }
}
