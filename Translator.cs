using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Threading.Tasks;

namespace DreamIsland
{
    internal sealed class TranslateResult
    {
        public string Text = "";
        public string From = "";   // определённый язык оригинала (например "en")
        public string To = "";     // язык перевода
        public string Error;       // не null, если перевести не вышло
    }

    /// <summary>
    /// Перевод без ключей. Несколько бесплатных сервисов по очереди: если один отвечает ошибкой
    /// (например 429 «слишком много запросов»), берётся следующий. Повторы одного и того же текста идут из кэша.
    /// Текст уходит на серверы этих сервисов, поэтому переводчик включается и выключается в настройках.
    /// </summary>
    internal static class Translator
    {
        private static readonly HttpClient Http = MakeClient();
        private static readonly Dictionary<string, TranslateResult> Cache = new Dictionary<string, TranslateResult>();

        private static HttpClient MakeClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
            return c;
        }

        /// <summary>«ru» и «ru-RU» считаются одним языком.</summary>
        public static bool SameLang(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(a.Split('-')[0], b.Split('-')[0], StringComparison.OrdinalIgnoreCase);
        }

        /// <param name="fallback">если текст уже на целевом языке, переводим на этот (или null — не переводить)</param>
        public static async Task<TranslateResult> TranslateAsync(string text, TranslatorProfile prof, string fallback)
        {
            string target = prof.Lang;
            var r = await Call(text, target, prof);
            if (r.Error == null && SameLang(r.From, target) && fallback != null && !SameLang(fallback, target))
            {
                var r2 = await Call(text, fallback, prof);
                if (r2.Error == null) return r2;
            }
            return r;
        }

        private static Func<string, string, TranslatorProfile, Task<TranslateResult>>[] ProvidersFor(string service)
        {
            switch (service)
            {
                case "google": return new Func<string, string, TranslatorProfile, Task<TranslateResult>>[] { GoogleGtx, GoogleChrome };
                case "lingva": return new Func<string, string, TranslatorProfile, Task<TranslateResult>>[] { Lingva };
                case "mymemory": return new Func<string, string, TranslatorProfile, Task<TranslateResult>>[] { MyMemory };
                case "custom": return new Func<string, string, TranslatorProfile, Task<TranslateResult>>[] { CustomCall };
                default: return new Func<string, string, TranslatorProfile, Task<TranslateResult>>[] { GoogleGtx, GoogleChrome, Lingva, MyMemory };
            }
        }

        private static async Task<TranslateResult> Call(string text, string tl, TranslatorProfile prof)
        {
            string key = prof.Service + "|" + prof.Url + "|" + prof.Body + "|" + tl + "\n" + text;
            lock (Cache) { TranslateResult hit; if (Cache.TryGetValue(key, out hit)) return hit; }

            string lastError = null;
            var providers = ProvidersFor(prof.Service);
            foreach (var p in providers)
            {
                var r = await p(text, tl, prof);
                if (r.Error == null && r.Text.Length > 0)
                {
                    lock (Cache)
                    {
                        if (Cache.Count > 60) Cache.Clear();
                        Cache[key] = r;
                    }
                    return r;
                }
                if (r.Error != null && lastError == null) lastError = r.Error;
            }

            string msg = providers.Length > 1
                ? "Не удалось перевести: все сервисы перевода сейчас недоступны или ограничили запросы (" + (lastError ?? "нет ответа") + "). Попробуйте через минуту."
                : "Не удалось перевести: " + (lastError ?? "пустой ответ сервиса") + ".";
            return new TranslateResult { To = tl, Error = msg };
        }

        // ---------- общий запрос ----------

        private static async Task<string> Get(string url, TranslateResult res, string name)
        {
            try
            {
                using (var resp = await Http.GetAsync(url))
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        res.Error = name + ": ошибка " + (int)resp.StatusCode;
                        return null;
                    }
                    return await resp.Content.ReadAsStringAsync();
                }
            }
            catch (TaskCanceledException) { res.Error = name + ": нет ответа"; }
            catch (HttpRequestException) { res.Error = name + ": нет соединения"; }
            catch (Exception ex) { res.Error = name + ": " + ex.Message; }
            return null;
        }

        private static string Str(JsonElement e, string name)
        {
            JsonElement v;
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out v) && v.ValueKind == JsonValueKind.String)
                return v.GetString();
            return null;
        }

        // ---------- сервисы ----------

        /// <summary>translate.googleapis.com (тот же, что использует расширение Google Translate).</summary>
        private static async Task<TranslateResult> GoogleGtx(string text, string tl, TranslatorProfile prof)
        {
            var res = new TranslateResult { To = tl };
            if (text.Length > 1200) text = text.Substring(0, 1200);

            string json = await Get("https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&dt=t&tl="
                                    + Uri.EscapeDataString(tl) + "&q=" + Uri.EscapeDataString(text), res, "Google");
            if (json == null) return res;

            try
            {
                using (var doc = JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    var sb = new StringBuilder();
                    foreach (var seg in root[0].EnumerateArray())
                    {
                        if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 &&
                            seg[0].ValueKind == JsonValueKind.String)
                            sb.Append(seg[0].GetString());
                    }
                    res.Text = sb.ToString();
                    if (root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
                        res.From = root[2].GetString();
                }
            }
            catch (Exception ex) { res.Error = "Google: " + ex.Message; }
            return res;
        }

        /// <summary>clients5.google.com (запасной адрес Google, у него свои лимиты).</summary>
        private static async Task<TranslateResult> GoogleChrome(string text, string tl, TranslatorProfile prof)
        {
            var res = new TranslateResult { To = tl };
            if (text.Length > 1200) text = text.Substring(0, 1200);

            string json = await Get("https://clients5.google.com/translate_a/t?client=dict-chrome-ex&sl=auto&tl="
                                    + Uri.EscapeDataString(tl) + "&q=" + Uri.EscapeDataString(text), res, "Google 2");
            if (json == null) return res;

            try
            {
                using (var doc = JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Object)
                    {
                        var sb = new StringBuilder();
                        JsonElement sentences;
                        if (root.TryGetProperty("sentences", out sentences) && sentences.ValueKind == JsonValueKind.Array)
                            foreach (var s in sentences.EnumerateArray()) sb.Append(Str(s, "trans") ?? "");
                        res.Text = sb.ToString();
                        res.From = Str(root, "src") ?? "";
                    }
                    else if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
                    {
                        var first = root[0];
                        if (first.ValueKind == JsonValueKind.String) res.Text = first.GetString();
                        else if (first.ValueKind == JsonValueKind.Array && first.GetArrayLength() > 0)
                        {
                            res.Text = first[0].GetString();
                            if (first.GetArrayLength() > 1 && first[1].ValueKind == JsonValueKind.String) res.From = first[1].GetString();
                        }
                    }
                }
            }
            catch (Exception ex) { res.Error = "Google 2: " + ex.Message; }
            return res;
        }

        /// <summary>Lingva: открытая оболочка над Google Translate.</summary>
        private static async Task<TranslateResult> Lingva(string text, string tl, TranslatorProfile prof)
        {
            var res = new TranslateResult { To = tl };
            if (text.Length > 900) text = text.Substring(0, 900);

            string json = await Get("https://lingva.ml/api/v1/auto/" + Uri.EscapeDataString(tl) + "/" + Uri.EscapeDataString(text), res, "Lingva");
            if (json == null) return res;

            try
            {
                using (var doc = JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    res.Text = Str(root, "translation") ?? "";
                    JsonElement info;
                    if (root.TryGetProperty("info", out info)) res.From = Str(info, "detectedSource") ?? "";
                }
            }
            catch (Exception ex) { res.Error = "Lingva: " + ex.Message; }
            return res;
        }

        /// <summary>MyMemory: только короткие тексты (до 450 символов), есть дневной лимит.</summary>
        private static async Task<TranslateResult> MyMemory(string text, string tl, TranslatorProfile prof)
        {
            var res = new TranslateResult { To = tl };
            if (text.Length > 450) { res.Error = "MyMemory принимает тексты до 450 символов"; return res; }

            string json = await Get("https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(text)
                                    + "&langpair=" + Uri.EscapeDataString("autodetect|" + tl), res, "MyMemory");
            if (json == null) return res;

            try
            {
                using (var doc = JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    JsonElement data;
                    if (root.TryGetProperty("responseData", out data))
                    {
                        res.Text = Str(data, "translatedText") ?? "";
                        res.From = Str(data, "detectedLanguage") ?? "";
                    }
                    JsonElement status;
                    if (root.TryGetProperty("responseStatus", out status))
                    {
                        string st = status.ToString();
                        if (st != "200") { res.Text = ""; res.Error = "MyMemory: ошибка " + st; }
                    }
                }
            }
            catch (Exception ex) { res.Error = "MyMemory: " + ex.Message; }
            return res;
        }

        // ---------- свой сервис по ссылке ----------

        private static readonly Regex Placeholder = new Regex(@"\{(textjson|text|TO|to|from)\}", RegexOptions.Compiled);

        /// <summary>
        /// Подстановки в ссылке, теле и заголовке: {text} (для адреса и форм), {textjson} (внутрь JSON-строки),
        /// {to} (ru), {TO} (RU), {from} (auto). Подстановка за один проход: текст не может подставить в себя что-то ещё.
        /// </summary>
        private static string Fill(string tpl, string text, string tl)
        {
            return Placeholder.Replace(tpl ?? "", m =>
            {
                switch (m.Groups[1].Value)
                {
                    case "text": return Uri.EscapeDataString(text);
                    case "textjson":
                        string q = JsonSerializer.Serialize(text);
                        return q.Substring(1, q.Length - 2);
                    case "TO": return tl.ToUpperInvariant();
                    case "to": return tl;
                    default: return "auto";
                }
            });
        }

        private static async Task<TranslateResult> CustomCall(string text, string tl, TranslatorProfile prof)
        {
            var res = new TranslateResult { To = tl };
            if (string.IsNullOrWhiteSpace(prof.Url)) { res.Error = "не указана ссылка своего сервиса"; return res; }

            try
            {
                bool post = string.Equals(prof.Method, "POST", StringComparison.OrdinalIgnoreCase);
                using (var req = new HttpRequestMessage(post ? HttpMethod.Post : HttpMethod.Get, Fill(prof.Url, text, tl)))
                {
                    if (post)
                    {
                        string body = Fill(prof.Body, text, tl);
                        string head = body.TrimStart();
                        string ct = (head.StartsWith("{") || head.StartsWith("[")) ? "application/json" : "application/x-www-form-urlencoded";
                        req.Content = new StringContent(body, Encoding.UTF8, ct);
                    }

                    if (!string.IsNullOrWhiteSpace(prof.Header))
                    {
                        int i = prof.Header.IndexOf(':');
                        if (i > 0) req.Headers.TryAddWithoutValidation(prof.Header.Substring(0, i).Trim(), Fill(prof.Header.Substring(i + 1).Trim(), text, tl));
                    }

                    using (var resp = await Http.SendAsync(req))
                    {
                        string raw = await resp.Content.ReadAsStringAsync();
                        if (!resp.IsSuccessStatusCode)
                        {
                            string snip = raw.Length > 80 ? raw.Substring(0, 80) : raw;
                            res.Error = "свой сервис ответил ошибкой " + (int)resp.StatusCode + (snip.Length > 0 ? " (" + snip.Trim() + ")" : "");
                            return res;
                        }

                        string path = (prof.ResultPath ?? "").Trim();
                        if (path.Length == 0)
                        {
                            res.Text = raw.Trim();   // сервис отвечает просто текстом
                            return res;
                        }

                        using (var doc = JsonDocument.Parse(raw))
                        {
                            JsonElement found;
                            if (!Walk(doc.RootElement, path, out found)) { res.Error = "в ответе нет пути «" + path + "»"; return res; }
                            res.Text = Flatten(found);
                        }
                    }
                }
            }
            catch (TaskCanceledException) { res.Error = "свой сервис не ответил"; }
            catch (HttpRequestException) { res.Error = "нет соединения со своим сервисом"; }
            catch (JsonException) { res.Error = "ответ своего сервиса не похож на JSON (оставьте поле пути пустым, если он отдаёт просто текст)"; }
            catch (Exception ex) { res.Error = "свой сервис: " + ex.Message; }
            return res;
        }

        /// <summary>Путь вида translations[0].text или [0][0][0] по JSON-ответу.</summary>
        private static bool Walk(JsonElement root, string path, out JsonElement found)
        {
            found = root;
            int i = 0;
            while (i < path.Length)
            {
                char c = path[i];
                if (c == '.') { i++; continue; }

                if (c == '[')
                {
                    int j = path.IndexOf(']', i);
                    int idx;
                    if (j < 0 || !int.TryParse(path.Substring(i + 1, j - i - 1), out idx)) return false;
                    if (found.ValueKind != JsonValueKind.Array || idx < 0 || idx >= found.GetArrayLength()) return false;
                    found = found[idx];
                    i = j + 1;
                    continue;
                }

                int k = i;
                while (k < path.Length && path[k] != '.' && path[k] != '[') k++;
                JsonElement next;
                if (found.ValueKind != JsonValueKind.Object || !found.TryGetProperty(path.Substring(i, k - i), out next)) return false;
                found = next;
                i = k;
            }
            return true;
        }

        private static string Flatten(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.String: return e.GetString();
                case JsonValueKind.Array:
                    var sb = new StringBuilder();
                    foreach (var x in e.EnumerateArray()) sb.Append(Flatten(x));
                    return sb.ToString();
                case JsonValueKind.Number: return e.GetRawText();
                default: return "";
            }
        }
    }
}
