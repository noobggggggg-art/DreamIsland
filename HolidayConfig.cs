using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DreamIsland
{
    /// <summary>Праздник или день рождения, который остров поздравляет сам.</summary>
    internal sealed class HolidayItem
    {
        public string Kind { get; set; } = "holiday";     // holiday | birthday
        public string Name { get; set; } = "";
        public int Day { get; set; } = 1;
        public int Month { get; set; } = 1;
        public int Year { get; set; }                     // год рождения (для дней рождения); 0 — не указан
        public string Text { get; set; } = "";            // свой текст; пусто — стандартный. Подстановки: {name} {age} {year}
        public bool Enabled { get; set; } = true;
        public bool Confetti { get; set; } = true;
        public string LastShown { get; set; } = "";       // yyyy-MM-dd: чтобы не поздравлять дважды за день
        public string LastReminded { get; set; } = "";

        public string DateText()
        {
            return Day.ToString("00") + "." + Month.ToString("00") + (Year > 0 ? "." + Year : "");
        }

        /// <summary>Совпадает ли день с датой праздника (29 февраля в невисокосный год празднуется 28-го).</summary>
        public bool IsOn(DateTime d)
        {
            if (Month == 2 && Day == 29 && !DateTime.IsLeapYear(d.Year)) return d.Month == 2 && d.Day == 28;
            return d.Month == Month && d.Day == Day;
        }
    }

    /// <summary>Настройки праздников: %AppData%\DreamIsland\holidays.json.</summary>
    internal sealed class HolidayConfig
    {
        public bool Countdown { get; set; } = true;            // отсчёт до Нового года вместо даты
        public int CountdownDays { get; set; } = 31;           // за сколько дней начинать
        public bool FinalCount { get; set; } = true;           // крупный отсчёт последних 10 секунд
        public bool Fireworks { get; set; } = true;            // салют в полночь
        public string FireworkStyle { get; set; } = "mix";     // mix | classic | rings | hearts | stars | rain
        public bool Cannons { get; set; } = true;              // конфетти-пушки из нижних углов

        // эффекты
        public string FxMode { get; set; } = "off";            // off | auto (в праздники) | on
        public string FxKind { get; set; } = "theme";          // theme | snow | petals | hearts | halloween | bubbles | cyber
        public int FxLevel { get; set; } = 1;                  // 0 слабо, 1 средне, 2 сильно
        public string Garland { get; set; } = "top";           // off | top | bottom | both
        public bool IslandBreath { get; set; }                 // дыхание рамки острова
        public bool IslandSparks { get; set; }                 // искры при уведомлениях
        public bool Greetings { get; set; } = true;            // поздравления по датам
        public bool BirthdayReminders { get; set; } = true;    // напоминать о дне рождения за день
        public List<HolidayItem> Items { get; set; } = new List<HolidayItem>();

        private static readonly string FilePath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DreamIsland", "holidays.json");

        public static HolidayConfig Current = Load();

        private static HolidayConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var c = JsonSerializer.Deserialize<HolidayConfig>(File.ReadAllText(FilePath));
                    if (c != null && c.Items != null) return c;
                }
            }
            catch { }
            return Default();
        }

        private static HolidayConfig Default()
        {
            var c = new HolidayConfig();
            c.Items.Add(new HolidayItem { Name = "Новый год", Day = 1, Month = 1, Text = "С Новым годом, {year}!" });
            c.Items.Add(new HolidayItem { Name = "Рождество", Day = 7, Month = 1, Text = "С Рождеством!" });
            c.Items.Add(new HolidayItem { Name = "День всех влюблённых", Day = 14, Month = 2, Text = "С Днём всех влюблённых!" });
            c.Items.Add(new HolidayItem { Name = "23 февраля", Day = 23, Month = 2, Text = "С Днём защитника Отечества!" });
            c.Items.Add(new HolidayItem { Name = "8 Марта", Day = 8, Month = 3, Text = "С 8 Марта!" });
            c.Items.Add(new HolidayItem { Name = "День Победы", Day = 9, Month = 5, Text = "С Днём Победы!", Confetti = false });
            c.Items.Add(new HolidayItem { Name = "Хэллоуин", Day = 31, Month = 10, Text = "Happy Halloween!" });
            return c;
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        /// <summary>«31.12» или «31.12.1995». Возвращает false, если дата некорректна.</summary>
        public static bool TryParseDate(string s, bool allowYear, out int day, out int month, out int year)
        {
            day = month = year = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;

            var parts = s.Trim().Split('.', '/', '-', ' ');
            if (parts.Length < 2 || parts.Length > 3) return false;
            if (!int.TryParse(parts[0], out day) || !int.TryParse(parts[1], out month)) return false;
            if (month < 1 || month > 12) return false;
            if (day < 1 || day > DateTime.DaysInMonth(2024, month)) return false;   // 2024 — високосный: 29.02 допустимо

            if (parts.Length == 3)
            {
                if (!allowYear || !int.TryParse(parts[2], out year)) return false;
                if (year < 1900 || year > DateTime.Now.Year) return false;
            }
            return true;
        }
    }
}
