using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace DreamIsland
{
    /// <summary>Вкладка «Праздники»: отсчёт до Нового года, салют, поздравления по датам и дни рождения.</summary>
    public sealed partial class SettingsWindow
    {
        /// <summary>Настройки отсчёта изменились: остров обновляет текст.</summary>
        public Action HolidaysChanged;

        public Action HolidayTestFireworks;

        /// <summary>Эффекты изменились: остров пересоздаёт их.</summary>
        public Action EffectsChanged;
        public Action ScreenFxToggle;
        public Func<bool> ScreenFxRunning;
        public Action<int> HolidayTestGreeting;

        private int _holSel;

        private static readonly int[] CountdownDays = { 7, 14, 31, 60, 366 };
        private static readonly string[] CountdownNames = { "7 дней", "14 дней", "Месяц", "2 месяца", "Весь год" };

        private static void HolSave()
        {
            HolidayConfig.Save();
        }

        private void HolChanged()
        {
            HolidayConfig.Save();
            if (HolidaysChanged != null) HolidaysChanged();
        }

        private void RebuildHol()
        {
            double off = _scroll.VerticalOffset;
            _scroll.Content = PageHolidays();
            _scroll.UpdateLayout();
            _scroll.ScrollToVerticalOffset(off);
        }

        private UIElement PageHolidays()
        {
            var cfg = HolidayConfig.Current;
            if (_holSel < 0 || _holSel >= cfg.Items.Count) _holSel = 0;

            var p = new StackPanel();

            // ---------- Новый год ----------
            p.Children.Add(Section("Новый год"));
            p.Children.Add(SwitchRow("Отсчёт до Нового года",
                "На острове вместо даты: сколько осталось до 1 января. При наведении по-прежнему показывается полная дата",
                cfg.Countdown, on => { cfg.Countdown = on; HolChanged(); }));
            p.Children.Add(Choice("Начинать отсчёт за", CountdownNames, Seq(CountdownDays.Length),
                () => Math.Max(0, Array.IndexOf(CountdownDays, cfg.CountdownDays)),
                v => { cfg.CountdownDays = CountdownDays[v]; HolChanged(); }));
            p.Children.Add(SwitchRow("Последние 10 секунд",
                "Крупные цифры обратного отсчёта на острове", cfg.FinalCount, on => { cfg.FinalCount = on; HolSave(); }));
            p.Children.Add(SwitchRow("Салют в полночь",
                "В 00:00 на экране вспыхивает фейерверк с конфетти. Остров в это время должен быть запущен",
                cfg.Fireworks, on => { cfg.Fireworks = on; HolSave(); }));
            var styleIds = new[] { "mix", "classic", "rings", "hearts", "stars", "rain" };
            var styleNames = new[] { "Вперемешку", "Классика", "Кольца", "Сердца", "Звёзды", "Золотой дождь" };
            p.Children.Add(Choice("Стиль салюта", styleNames, Seq(styleIds.Length),
                () => Math.Max(0, Array.IndexOf(styleIds, cfg.FireworkStyle)),
                v => { cfg.FireworkStyle = styleIds[v]; HolSave(); }));
            p.Children.Add(SwitchRow("Конфетти-пушки",
                "Из нижних углов экрана вылетают залпы конфетти", cfg.Cannons, on => { cfg.Cannons = on; HolSave(); }));
            p.Children.Add(Chips(Chip("Показать салют", () => { if (HolidayTestFireworks != null) HolidayTestFireworks(); }, false)));

            // ---------- эффекты на экране ----------
            Action fx = () => { HolidayConfig.Save(); if (EffectsChanged != null) EffectsChanged(); };

            p.Children.Add(Section("Эффекты на экране"));
            p.Children.Add(Hint("Снег, лепестки, сердечки и другое поверх рабочего стола; клики проходят сквозь. Прячутся, когда игра или видео на весь экран, и не работают при «Экономии видеопамяти»."));

            var modeIds = new[] { "off", "auto", "on" };
            var modeNames = new[] { "Выключены", "Только в праздники", "Включены" };
            p.Children.Add(Choice("Когда показывать", modeNames, Seq(modeIds.Length),
                () => Math.Max(0, Array.IndexOf(modeIds, cfg.FxMode)),
                v => { cfg.FxMode = modeIds[v]; fx(); RebuildHol(); }));

            var kindIds = new[] { "theme", "snow", "petals", "hearts", "halloween", "bubbles", "cyber" };
            var kindNames = new[] { "Как у темы острова", "Снег", "Лепестки сакуры", "Сердечки", "Искры и летучие мыши", "Пузырьки", "Неон" };
            p.Children.Add(Choice("Какой эффект", kindNames, Seq(kindIds.Length),
                () => Math.Max(0, Array.IndexOf(kindIds, cfg.FxKind)),
                v => { cfg.FxKind = kindIds[v]; fx(); }));

            p.Children.Add(Choice("Сколько частиц", new[] { "Слабо", "Средне", "Сильно" }, Seq(3),
                () => Math.Max(0, Math.Min(2, cfg.FxLevel)),
                v => { cfg.FxLevel = v; fx(); }));

            var garIds = new[] { "off", "top", "bottom", "both" };
            var garNames = new[] { "Нет", "Сверху", "Снизу", "Сверху и снизу" };
            p.Children.Add(Choice("Гирлянда по краю экрана", garNames, Seq(garIds.Length),
                () => Math.Max(0, Array.IndexOf(garIds, cfg.Garland)),
                v => { cfg.Garland = garIds[v]; fx(); }));

            bool fxOn = ScreenFxRunning != null && ScreenFxRunning();
            p.Children.Add(Chips(Chip(fxOn ? "Выключить эффекты" : "Включить эффекты сейчас",
                () => { if (ScreenFxToggle != null) ScreenFxToggle(); RebuildHol(); }, false)));

            // ---------- эффекты острова ----------
            p.Children.Add(Section("Эффекты острова"));
            p.Children.Add(SwitchRow("Дыхание рамки",
                "Рамка острова плавно разгорается и затухает", cfg.IslandBreath, on => { cfg.IslandBreath = on; fx(); }));
            p.Children.Add(SwitchRow("Искры при уведомлениях",
                "При копировании, скриншоте и других событиях из острова вылетают искры цвета темы", cfg.IslandSparks, on => { cfg.IslandSparks = on; fx(); }));

            // ---------- поздравления ----------
            p.Children.Add(Section("Поздравления"));
            p.Children.Add(SwitchRow("Поздравлять по датам",
                "Остров покажет карточку с поздравлением в день праздника или дня рождения (в 00:00 или при запуске, если он был выключен)",
                cfg.Greetings, on => { cfg.Greetings = on; HolSave(); }));
            p.Children.Add(SwitchRow("Напоминать о дне рождения за день",
                "Накануне появится карточка «Завтра день рождения: …»", cfg.BirthdayReminders, on => { cfg.BirthdayReminders = on; HolSave(); }));

            var chips = new List<UIElement>();
            for (int i = 0; i < cfg.Items.Count; i++)
            {
                int me = i;
                var it = cfg.Items[i];
                string nm = string.IsNullOrWhiteSpace(it.Name) ? "Без названия" : it.Name;
                if (it.Kind == "birthday") nm = "\u2605 " + nm;
                chips.Add(Chip(nm, () => { _holSel = me; RebuildHol(); }, i == _holSel));
            }
            if (cfg.Items.Count < 60)
            {
                chips.Add(Chip("+ Праздник", () =>
                {
                    cfg.Items.Add(new HolidayItem { Kind = "holiday", Name = "Мой праздник", Day = DateTime.Today.Day, Month = DateTime.Today.Month });
                    _holSel = cfg.Items.Count - 1;
                    HolSave();
                    RebuildHol();
                }, false));
                chips.Add(Chip("+ День рождения", () =>
                {
                    cfg.Items.Add(new HolidayItem { Kind = "birthday", Name = "Имя", Day = DateTime.Today.Day, Month = DateTime.Today.Month });
                    _holSel = cfg.Items.Count - 1;
                    HolSave();
                    RebuildHol();
                }, false));
            }
            p.Children.Add(Chips(chips.ToArray()));

            // ---------- редактор выбранного ----------
            if (cfg.Items.Count == 0)
            {
                p.Children.Add(Hint("Список пуст. Добавьте праздник или день рождения кнопками выше."));
                return p;
            }

            var item = cfg.Items[_holSel];
            bool bd = item.Kind == "birthday";

            p.Children.Add(Section(bd ? "День рождения" : "Праздник"));
            p.Children.Add(Field(bd ? "Имя" : "Название", null, item.Name, 40, v => { item.Name = v; HolSave(); }));
            p.Children.Add(Field("Дата",
                bd ? "ДД.ММ или ДД.ММ.ГГГГ: с годом остров скажет, сколько исполняется. Например 25.07 или 25.07.1995"
                   : "ДД.ММ, например 31.12",
                item.DateText(), 10,
                v =>
                {
                    int d, m, y;
                    if (HolidayConfig.TryParseDate(v, bd, out d, out m, out y))
                    {
                        item.Day = d;
                        item.Month = m;
                        item.Year = y;
                        item.LastShown = "";
                        item.LastReminded = "";
                        HolSave();
                    }
                }));
            p.Children.Add(Field("Текст поздравления",
                bd ? "Пусто — «С днём рождения, {name}!». Можно использовать {name}, {age} и {year}"
                   : "Пусто — «С праздником: {name}!». Можно использовать {name} и {year}",
                item.Text, 120, v => { item.Text = v; HolSave(); }));
            p.Children.Add(SwitchRow("Включено", null, item.Enabled, on => { item.Enabled = on; HolSave(); }));
            p.Children.Add(SwitchRow("Конфетти", "Вместе с поздравлением по экрану посыплется конфетти", item.Confetti, on => { item.Confetti = on; HolSave(); }));

            var acts = new List<UIElement>();
            acts.Add(Chip("Показать поздравление", () => { if (HolidayTestGreeting != null) HolidayTestGreeting(_holSel); }, false));
            acts.Add(Chip("Удалить", () =>
            {
                cfg.Items.RemoveAt(_holSel);
                _holSel = 0;
                HolSave();
                RebuildHol();
            }, false));
            p.Children.Add(Chips(acts.ToArray()));
            p.Children.Add(Hint("Данные лежат в %AppData%\\DreamIsland\\holidays.json. Поздравления приходят, пока остров запущен; если он был выключен, поздравит при запуске в тот же день."));
            return p;
        }
    }
}
