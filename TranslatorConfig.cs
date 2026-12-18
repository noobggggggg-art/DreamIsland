using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace DreamIsland
{
    /// <summary>
    /// Один профиль переводчика: своё сочетание клавиш, язык, место окна и сервис перевода.
    /// Например: «Ctrl+Alt+T: на русский» и «Ctrl+Alt+E: на английский через DeepL».
    /// </summary>
    internal sealed class TranslatorProfile
    {
        public string Name { get; set; } = "Основной";
        public uint Mods { get; set; } = 3;              // 1 Alt, 2 Ctrl, 4 Shift, 8 Win
        public uint Vk { get; set; } = 0x54;             // клавиша T
        public string Lang { get; set; } = "ru";
        public string Place { get; set; } = "bottom";    // bottom | right | left
        public string Service { get; set; } = "auto";    // auto | google | lingva | mymemory | custom

        // свой сервис по ссылке (Service = custom)
        public string Url { get; set; } = "";
        public string Method { get; set; } = "GET";      // GET | POST
        public string Body { get; set; } = "";
        public string Header { get; set; } = "";         // одна строка «Имя: значение», например Authorization: Bearer ...
        public string ResultPath { get; set; } = "";     // где в JSON-ответе лежит перевод, например translations[0].text
    }

    /// <summary>Настройки переводчика: %AppData%\DreamIsland\translator.json.</summary>
    internal sealed class TranslatorConfig
    {
        public bool Enabled { get; set; } = true;
        public bool Auto { get; set; }                   // автоперевод скопированного (по первому профилю)
        public List<TranslatorProfile> Profiles { get; set; } = new List<TranslatorProfile>();

        private static readonly string FilePath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DreamIsland", "translator.json");

        public static TranslatorConfig Current = Load();

        private static TranslatorConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var c = JsonSerializer.Deserialize<TranslatorConfig>(File.ReadAllText(FilePath));
                    if (c != null && c.Profiles != null && c.Profiles.Count > 0) return c;
                }
            }
            catch { }
            return Default();
        }

        /// <summary>Первый запуск: берём то, что было в старых настройках переводчика (если было).</summary>
        private static TranslatorConfig Default()
        {
            var c = new TranslatorConfig();
            var p = new TranslatorProfile();

            string lang = AppSettings.GetString("tr_lang", "");
            if (lang != "") p.Lang = lang;
            switch (AppSettings.GetString("tr_key", ""))
            {
                case "ctrlshift_t": p.Mods = 6; p.Vk = 0x54; break;
                case "ctrlalt_q": p.Mods = 3; p.Vk = 0x51; break;
                case "ctrlalt_space": p.Mods = 3; p.Vk = 0x20; break;
            }
            string place = AppSettings.GetString("tr_place", "");
            if (place != "") p.Place = place;

            c.Enabled = !AppSettings.GetBool("notr");
            c.Auto = AppSettings.GetBool("tr_auto");
            c.Profiles.Add(p);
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

        /// <summary>«Ctrl + Alt + T».</summary>
        public static string HotkeyText(uint mods, uint vk)
        {
            var parts = new List<string>();
            if ((mods & 2) != 0) parts.Add("Ctrl");
            if ((mods & 1) != 0) parts.Add("Alt");
            if ((mods & 4) != 0) parts.Add("Shift");
            if ((mods & 8) != 0) parts.Add("Win");

            string key;
            try
            {
                var k = KeyInterop.KeyFromVirtualKey((int)vk);
                key = k.ToString();
                if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1])) key = key.Substring(1);
                if (k == Key.Space) key = "Пробел";
            }
            catch { key = "0x" + vk.ToString("X"); }

            parts.Add(key);
            return string.Join(" + ", parts);
        }
    }
}
