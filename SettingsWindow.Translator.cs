using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DreamIsland
{
    /// <summary>
    /// Вкладка «Переводчик»: профили (у каждого своё сочетание клавиш, язык, место окна и сервис перевода),
    /// запись своего сочетания и подключение другого сервиса по ссылке.
    /// </summary>
    public sealed partial class SettingsWindow
    {
        /// <summary>Конфиг сохранён: главное окно перерегистрирует сочетания клавиш.</summary>
        public Action TrChanged;

        /// <summary>Пробный перевод по профилю с этим номером.</summary>
        public Action<int> TrTestProfile;

        private int _trSel;                    // выбранный профиль
        private Action<uint, uint> _capture;   // пока не null, следующее нажатое сочетание записывается

        // быстрые сочетания: Alt=1, Ctrl=2, Shift=4
        private static readonly uint[] PresetMods = { 3, 6, 2, 4, 2, 4, 3 };
        private static readonly uint[] PresetVk = { 0x54, 0x54, 0x54, 0x54, 0x51, 0x51, 0x51 };   // T, T, T, T, Q, Q, Q

        private static void SaveOnly()
        {
            TranslatorConfig.Save();
        }

        private void CommitHotkeys()
        {
            TranslatorConfig.Save();
            if (TrChanged != null) TrChanged();
        }

        private static int[] Seq(int n)
        {
            var a = new int[n];
            for (int i = 0; i < n; i++) a[i] = i;
            return a;
        }

        /// <summary>Строка настроек: подпись, поле ввода и необязательная подсказка.</summary>
        private static Border Field(string label, string hint, string init, int max, Action<string> changed)
        {
            var box = new StackPanel();
            box.Children.Add(T(label, 14, White, FontWeights.Normal));
            box.Children.Add(TextField(init, max, changed));
            if (hint != null)
            {
                var h = T(hint, 11.5, Dim, FontWeights.Normal);
                h.Margin = new Thickness(0, 6, 0, 0);
                box.Children.Add(h);
            }
            return RowBox(box);
        }

        /// <summary>Перестраивает вкладку, оставляя прокрутку на месте.</summary>
        private void RebuildTr()
        {
            double off = _scroll.VerticalOffset;
            _scroll.Content = PageTranslator();
            _scroll.UpdateLayout();
            _scroll.ScrollToVerticalOffset(off);
        }

        /// <summary>Ловит сочетание клавиш, когда включена запись (кнопка «Записать своё…»).</summary>
        private void TrPreviewKey(object sender, KeyEventArgs e)
        {
            if (_capture == null) return;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.ImeProcessed) key = e.ImeProcessedKey;
            e.Handled = true;

            if (key == Key.Escape) { _capture = null; RebuildTr(); return; }

            // одни модификаторы не считаются: ждём основную клавишу
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin ||
                key == Key.System || key == Key.None || key == Key.DeadCharProcessed) return;

            uint mods = (uint)Keyboard.Modifiers;   // Alt = 1, Ctrl = 2, Shift = 4, Windows = 8
            bool fkey = key >= Key.F1 && key <= Key.F12;
            if (mods == 0 && !fkey) return;          // голая буква перестала бы печататься во всех программах

            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            var done = _capture;
            _capture = null;
            done(mods, vk);
        }

        private UIElement PageTranslator()
        {
            _capture = null;
            var cfg = TranslatorConfig.Current;
            if (_trSel < 0 || _trSel >= cfg.Profiles.Count) _trSel = 0;
            var prof = cfg.Profiles[_trSel];

            var p = new StackPanel();

            // ---------- общее ----------
            p.Children.Add(Section("Переводчик"));
            p.Children.Add(SwitchRow("Переводчик",
                "Выделите текст в любой программе и нажмите сочетание клавиш профиля: появится окошко с переводом",
                cfg.Enabled, on => { cfg.Enabled = on; CommitHotkeys(); }));
            p.Children.Add(SwitchRow("Автоперевод скопированного",
                "Скопировали текст на другом языке: перевод появится сам. Берётся первый профиль из списка",
                cfg.Auto, on => { cfg.Auto = on; SaveOnly(); }));

            // ---------- профили ----------
            p.Children.Add(Section("Профили"));
            var chips = new List<UIElement>();
            for (int i = 0; i < cfg.Profiles.Count; i++)
            {
                int me = i;
                string nm = string.IsNullOrWhiteSpace(cfg.Profiles[i].Name) ? "Профиль " + (i + 1) : cfg.Profiles[i].Name;
                chips.Add(Chip(nm, () => { _trSel = me; RebuildTr(); }, i == _trSel));
            }
            if (cfg.Profiles.Count < 12)
            {
                chips.Add(Chip("+ Новый профиль", () =>
                {
                    // новый профиль по умолчанию переводит на английский по Ctrl + Alt + E
                    cfg.Profiles.Add(new TranslatorProfile { Name = "Профиль " + (cfg.Profiles.Count + 1), Mods = 3, Vk = 0x45, Lang = "en" });
                    _trSel = cfg.Profiles.Count - 1;
                    CommitHotkeys();
                    RebuildTr();
                }, false));
            }
            p.Children.Add(Chips(chips.ToArray()));

            string title = string.IsNullOrWhiteSpace(prof.Name) ? "Профиль " + (_trSel + 1) : prof.Name;
            p.Children.Add(Section("Профиль: " + title));
            p.Children.Add(Field("Название", null, prof.Name, 24, v => { prof.Name = v; SaveOnly(); }));

            // ---------- сочетание клавиш ----------
            var hk = new StackPanel();
            hk.Children.Add(T("Сочетание клавиш", 14, White, FontWeights.Normal));
            var cur = T(TranslatorConfig.HotkeyText(prof.Mods, prof.Vk), 18, PurpleLight, FontWeights.SemiBold);
            cur.Margin = new Thickness(0, 4, 0, 0);
            hk.Children.Add(cur);

            var presets = new List<UIElement>();
            for (int i = 0; i < PresetMods.Length; i++)
            {
                uint pm = PresetMods[i], pv = PresetVk[i];
                presets.Add(Chip(TranslatorConfig.HotkeyText(pm, pv), () =>
                {
                    prof.Mods = pm;
                    prof.Vk = pv;
                    CommitHotkeys();
                    RebuildTr();
                }, prof.Mods == pm && prof.Vk == pv));
            }

            Border rec = null;
            rec = Chip("Записать своё\u2026", () =>
            {
                _capture = (m, v) =>
                {
                    prof.Mods = m;
                    prof.Vk = v;
                    CommitHotkeys();
                    RebuildTr();
                };
                ((TextBlock)rec.Child).Text = "Нажмите сочетание\u2026 (Esc \u2014 отмена)";
            }, false);
            presets.Add(rec);

            var wrap = Chips(presets.ToArray());
            wrap.Margin = new Thickness(0, 10, 0, 0);
            hk.Children.Add(wrap);

            if (prof.Mods == 4 || prof.Mods == 2)
            {
                var warn = T("Сочетания только с Ctrl или только с Shift перехватываются во всех программах, пока работает переводчик: в браузере Ctrl+T не откроет новую вкладку, а Shift+T не напечатает заглавную T. Надёжнее сочетания с Alt или с двумя модификаторами.",
                             11.5, Dim, FontWeights.Normal);
                hk.Children.Add(warn);
            }
            p.Children.Add(RowBox(hk));

            // ---------- язык, место, сервис ----------
            p.Children.Add(Choice("Переводить на", MainWindow.TrLangNames, Seq(MainWindow.TrLangNames.Length),
                () => Math.Max(0, Array.IndexOf(MainWindow.TrLangCodes, prof.Lang)),
                v => { prof.Lang = MainWindow.TrLangCodes[v]; SaveOnly(); }));

            p.Children.Add(Choice("Где показывать окно", MainWindow.TrPosNames, Seq(MainWindow.TrPosNames.Length),
                () => Math.Max(0, Array.IndexOf(MainWindow.TrPosIds, prof.Place)),
                v => { prof.Place = MainWindow.TrPosIds[v]; SaveOnly(); }));

            var svcIds = new[] { "auto", "google", "lingva", "mymemory", "custom" };
            var svcNames = new[] { "Авто (по очереди)", "Google", "Lingva", "MyMemory", "Свой (по ссылке)" };
            p.Children.Add(Choice("Сервис перевода", svcNames, Seq(svcIds.Length),
                () => Math.Max(0, Array.IndexOf(svcIds, prof.Service)),
                v => { prof.Service = svcIds[v]; SaveOnly(); RebuildTr(); }));
            p.Children.Add(Hint("«Авто» пробует Google, потом Lingva и MyMemory, пока один из них не ответит (удобно при ошибке 429). Остальное — один выбранный сервис."));

            // ---------- свой сервис ----------
            if (prof.Service == "custom")
            {
                p.Children.Add(Section("Свой сервис"));
                p.Children.Add(Hint("Подставляются: {text} — текст (для ссылок и форм), {textjson} — текст внутри JSON-строки, {to} — язык (ru), {TO} — язык заглавными (RU). Можно взять готовый шаблон и поправить."));

                Action<string, string, string, string, string> apply = (url, method, body, header, path) =>
                {
                    prof.Url = url;
                    prof.Method = method;
                    prof.Body = body;
                    prof.Header = header;
                    prof.ResultPath = path;
                    SaveOnly();
                    RebuildTr();
                };
                p.Children.Add(Chips(
                    Chip("Шаблон: Lingva", () => apply("https://lingva.ml/api/v1/auto/{to}/{text}", "GET", "", "", "translation"), false),
                    Chip("Шаблон: LibreTranslate", () => apply("https://libretranslate.com/translate", "POST",
                        "{\"q\":\"{textjson}\",\"source\":\"auto\",\"target\":\"{to}\",\"api_key\":\"ВАШ_КЛЮЧ\"}", "", "translatedText"), false),
                    Chip("Шаблон: DeepL Free", () => apply("https://api-free.deepl.com/v2/translate", "POST",
                        "text={text}&target_lang={TO}", "Authorization: DeepL-Auth-Key ВАШ_КЛЮЧ", "translations[0].text"), false)));

                p.Children.Add(Field("Ссылка", "Например https://lingva.ml/api/v1/auto/{to}/{text}", prof.Url, 500, v => { prof.Url = v; SaveOnly(); }));
                p.Children.Add(Choice("Метод", new[] { "GET", "POST" }, new[] { 0, 1 },
                    () => prof.Method == "POST" ? 1 : 0,
                    v => { prof.Method = v == 1 ? "POST" : "GET"; SaveOnly(); RebuildTr(); }));
                if (prof.Method == "POST")
                    p.Children.Add(Field("Тело запроса", "JSON: {\"q\":\"{textjson}\",\"target\":\"{to}\"}  или форма: text={text}&target_lang={TO}", prof.Body, 1000, v => { prof.Body = v; SaveOnly(); }));
                p.Children.Add(Field("Заголовок (необязательно)", "Одна строка вида Имя: значение, например Authorization: Bearer ВАШ_КЛЮЧ", prof.Header, 300, v => { prof.Header = v; SaveOnly(); }));
                p.Children.Add(Field("Где в ответе перевод", "Для JSON-ответа путь, например translation или translations[0].text. Пусто — сервис отвечает просто текстом", prof.ResultPath, 100, v => { prof.ResultPath = v; SaveOnly(); }));
            }

            // ---------- действия ----------
            var acts = new List<UIElement>();
            acts.Add(Chip("Проверить перевод", () => { if (TrTestProfile != null) TrTestProfile(_trSel); }, false));
            if (cfg.Profiles.Count > 1)
            {
                acts.Add(Chip("Удалить профиль", () =>
                {
                    cfg.Profiles.RemoveAt(_trSel);
                    _trSel = 0;
                    CommitHotkeys();
                    RebuildTr();
                }, false));
            }
            p.Children.Add(Chips(acts.ToArray()));
            p.Children.Add(Hint("Если ничего не выделено, переводится текст из буфера обмена. Выделенный текст отправляется на сервер выбранного сервиса: выключите переводчик, если это нежелательно."));
            return p;
        }
    }
}
