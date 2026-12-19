using System;
using System.Windows;
using System.Windows.Threading;

namespace DreamIsland
{
    /// <summary>
    /// Праздники: отсчёт до Нового года на острове, крупный отсчёт последних 10 секунд, салют в полночь,
    /// поздравления по датам и с днём рождения (в том числе напоминание за день). Всё настраивается
    /// на вкладке «Праздники» в настройках; данные лежат в %AppData%\DreamIsland\holidays.json.
    /// </summary>
    public partial class MainWindow
    {
        private readonly DispatcherTimer _holTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private DateTime _nyTarget = NextNewYear(DateTime.Now);
        private int _lastCount = -1;
        private string _lastNyText;
        private DateTime _lastGreetCheck = DateTime.MinValue;
        private FireworksWindow _fw;
        private GreetingWindow _gw;

        private static DateTime NextNewYear(DateTime now)
        {
            return new DateTime(now.Year + 1, 1, 1, 0, 0, 0);
        }

        private void InitHolidays()
        {
            _holTick.Tick += (s, e) => HolidayTick();
            _holTick.Start();

            // сразу после запуска проверяем, не сегодня ли чей-то праздник или день рождения
            var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
            first.Tick += (s, e) =>
            {
                first.Stop();
                _lastGreetCheck = DateTime.Now;
                CheckGreetings();
            };
            first.Start();
        }

        private void DisposeHolidays()
        {
            _holTick.Stop();
            if (_fw != null && !_fw.IsDead) _fw.CloseNow();
            if (_gw != null && !_gw.IsDead) _gw.CloseNow();
        }

        // ---------- раз в секунду ----------

        private void HolidayTick()
        {
            var cfg = HolidayConfig.Current;
            var now = DateTime.Now;

            // наступил Новый год
            if (now >= _nyTarget)
            {
                var passed = _nyTarget;
                _nyTarget = NextNewYear(now);
                _lastCount = -1;
                RefreshDateText();
                // если компьютер просыпался после полуночи, праздновать уже поздно: об этом позаботятся обычные поздравления
                if ((now - passed).TotalMinutes <= 5) Celebrate(passed.Year);
                return;
            }

            TimeSpan left = _nyTarget - now;

            // последние 10 секунд крупно на острове
            if (cfg.Countdown && cfg.FinalCount && left.TotalSeconds <= 10.0 && left.TotalSeconds > 0)
            {
                int sec = (int)Math.Ceiling(left.TotalSeconds);
                if (sec != _lastCount)
                {
                    _lastCount = sec;
                    ShowToast("\uE916", false, _theme.Accent, "До Нового года", sec.ToString(), _theme.Accent, -1, 950);
                }
            }

            // текст на острове обновляем, только когда он изменился
            string txt = HolidayDateText(false);
            if (txt != _lastNyText)
            {
                _lastNyText = txt;
                RefreshDateText();
            }

            // поздравления проверяем раз в минуту
            if ((now - _lastGreetCheck).TotalSeconds >= 60)
            {
                _lastGreetCheck = now;
                CheckGreetings();
            }
        }

        /// <summary>
        /// Отсчёт вместо даты в «пустом» острове. При наведении остаётся обычная полная дата,
        /// поэтому возвращает null, пока отсчёт выключен, слишком далеко или остров под курсором.
        /// </summary>
        private string HolidayDateText(bool hover)
        {
            var cfg = HolidayConfig.Current;
            if (!cfg.Countdown || hover) return null;

            TimeSpan left = _nyTarget - DateTime.Now;
            if (left.TotalSeconds <= 0 || left.TotalDays > cfg.CountdownDays) return null;

            if (left.TotalDays >= 1) return "\u2744 " + (int)left.TotalDays + " д " + left.Hours + " ч";
            return "\u2744 " + left.ToString(@"hh\:mm\:ss");
        }

        // ---------- Новый год наступил ----------

        private void Celebrate(int year)
        {
            var cfg = HolidayConfig.Current;
            string key = DateTime.Today.ToString("yyyy-MM-dd");

            // «Новый год» в списке праздников отмечаем показанным: в этот раз его поздравляет сам салют
            HolidayItem ny = null;
            foreach (var it in cfg.Items)
            {
                if (it.Kind == "holiday" && it.Month == 1 && it.Day == 1)
                {
                    ny = it;
                    if (it.Enabled) it.LastShown = key;
                }
            }
            HolidayConfig.Save();

            if (cfg.Greetings && (ny == null || ny.Enabled))
            {
                string title = (ny != null && !string.IsNullOrWhiteSpace(ny.Text))
                    ? ExpandGreeting(ny.Text, ny, 0, year)
                    : "С Новым годом, " + year + "!";
                ShowGreeting("\u2605 " + year, title, "Пусть всё задуманное сбудется");
            }
            if (cfg.Fireworks) StartFireworks(false);
        }

        // ---------- поздравления по датам ----------

        private void CheckGreetings()
        {
            var cfg = HolidayConfig.Current;
            if (!cfg.Greetings) return;

            var today = DateTime.Today;
            var tomorrow = today.AddDays(1);
            string key = today.ToString("yyyy-MM-dd");

            foreach (var it in cfg.Items)
            {
                if (!it.Enabled) continue;

                if (it.IsOn(today) && it.LastShown != key)
                {
                    it.LastShown = key;
                    HolidayConfig.Save();
                    ShowItemGreeting(it, today, false);
                    return;   // по одному за раз: остальные покажутся в следующую минуту
                }

                if (cfg.BirthdayReminders && it.Kind == "birthday" && it.IsOn(tomorrow) && it.LastReminded != key)
                {
                    it.LastReminded = key;
                    HolidayConfig.Save();
                    ShowItemGreeting(it, tomorrow, true);
                    return;
                }
            }
        }

        private static string YearsWord(int n)
        {
            int a = n % 100, b = n % 10;
            if (a >= 11 && a <= 14) return "лет";
            if (b == 1) return "год";
            if (b >= 2 && b <= 4) return "года";
            return "лет";
        }

        private static string ExpandGreeting(string template, HolidayItem it, int age, int year)
        {
            return (template ?? "")
                .Replace("{name}", it.Name)
                .Replace("{age}", age > 0 ? age.ToString() : "")
                .Replace("{year}", year.ToString());
        }

        private void ShowItemGreeting(HolidayItem it, DateTime day, bool reminder)
        {
            string head = Cap(day.ToString("d MMMM", Ru));
            int age = it.Year > 0 ? day.Year - it.Year : 0;
            string title, sub = "";

            if (it.Kind == "birthday")
            {
                if (reminder)
                {
                    title = "Завтра день рождения: " + it.Name;
                    if (age > 0) sub = "Исполнится " + age + " " + YearsWord(age);
                }
                else
                {
                    title = ExpandGreeting(string.IsNullOrWhiteSpace(it.Text) ? "С днём рождения, {name}!" : it.Text, it, age, day.Year);
                    if (age > 0) sub = "Исполняется " + age + " " + YearsWord(age);
                }
            }
            else
            {
                title = ExpandGreeting(string.IsNullOrWhiteSpace(it.Text) ? "С праздником: {name}!" : it.Text, it, 0, day.Year);
            }

            ShowGreeting("\u2605 " + head, title, sub);
            if (!reminder && it.Confetti) StartFireworks(true);
        }

        /// <summary>Из окна настроек: показать поздравление выбранного праздника сразу.</summary>
        private void TestGreeting(int index)
        {
            var items = HolidayConfig.Current.Items;
            if (index < 0 || index >= items.Count) return;

            var it = items[index];
            int day = Math.Min(it.Day, DateTime.DaysInMonth(DateTime.Today.Year, it.Month));
            ShowItemGreeting(it, new DateTime(DateTime.Today.Year, it.Month, day), false);
        }

        // ---------- окна ----------

        private void ShowGreeting(string head, string title, string sub)
        {
            if (_gw != null && !_gw.IsDead) _gw.CloseNow();

            var w = new GreetingWindow(_theme, head, title, sub);
            _gw = w;

            var m = _mon ?? Displays.Primary();
            double k = Displays.PxToDip;
            w.Left = m.Left * k + (m.Width * k - w.Width) / 2;
            w.Top = m.Top * k + 56;
            w.Show();
        }

        private void StartFireworks(bool confettiOnly)
        {
            if (_fw != null && !_fw.IsDead) _fw.CloseNow();

            var m = _mon ?? Displays.Primary();
            double k = Displays.PxToDip;
            var cfg = HolidayConfig.Current;
            var w = new FireworksWindow(m.Left * k, m.Top * k, m.Width * k, m.Height * k, confettiOnly, _lowGpu, cfg.FireworkStyle, cfg.Cannons);
            _fw = w;
            w.Show();
        }

        /// <summary>Из окна настроек.</summary>
        private void TestFireworks()
        {
            StartFireworks(false);
        }
    }
}
