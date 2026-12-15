using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace TicketWatch
{
    /// <summary>
    /// TicketWatch's own words in the user's language. Code writes the English text through <see cref="T"/> or, with
    /// values filled in, <see cref="F"/>; each language is a file in src/lang (built into the exe) with lines
    /// "English<TAB>Translation". Anything missing falls back to English. Log lines stay English on purpose.
    /// </summary>
    public static class L
    {
        /// <summary>Language codes and their names in that language, in the order Settings lists them.</summary>
        public static readonly KeyValuePair<string, string>[] Languages =
        {
            Pair("en", "English"), Pair("de", "Deutsch"), Pair("fr", "Français"), Pair("es", "Español"),
            Pair("pt", "Português"), Pair("it", "Italiano"), Pair("pl", "Polski"), Pair("nl", "Nederlands"),
            Pair("ru", "Русский"), Pair("uk", "Українська"), Pair("tr", "Türkçe"), Pair("cs", "Čeština"),
            Pair("sv", "Svenska"), Pair("da", "Dansk"), Pair("nb", "Norsk"), Pair("fi", "Suomi"),
            Pair("ja", "日本語"), Pair("ko", "한국어"), Pair("zh-Hans", "简体中文"), Pair("zh-Hant", "繁體中文"),
            Pair("vi", "Tiếng Việt"), Pair("th", "ไทย"), Pair("ar", "العربية")
        };

        static KeyValuePair<string, string> Pair(string k, string v) { return new KeyValuePair<string, string>(k, v); }

        static Dictionary<string, string> table = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The language in use ("en", "de", ... "zh-Hans").</summary>
        public static string Code { get; private set; }

        static CultureInfo culture = CultureInfo.InvariantCulture;

        /// <summary>For day and month names ("Tue", "15 Dec") in the chosen language.</summary>
        public static CultureInfo Culture { get { return culture; } }

        /// <summary>Arabic reads right to left.</summary>
        public static bool RightToLeft { get { return Code == "ar"; } }

        static L() { Code = "en"; }

        /// <summary>The language's own name ("Deutsch"), or the code if unknown.</summary>
        public static string NativeName(string code)
        {
            foreach (var x in Languages) if (x.Key == code) return x.Value;
            return code;
        }

        /// <summary>Windows' display language -> one of ours (English if we don't have it).</summary>
        public static string FromCulture(CultureInfo c)
        {
            for (var x = c; x != null && x.Name.Length > 0; x = x.Parent)
            {
                string n = x.Name;
                if (n == "zh-Hans" || n == "zh-CN" || n == "zh-SG") return "zh-Hans";
                if (n == "zh-Hant" || n == "zh-TW" || n == "zh-HK" || n == "zh-MO") return "zh-Hant";
                if (n == "no" || n == "nn" || n == "nb" || n.StartsWith("nb-") || n.StartsWith("nn-")) return "nb";
                foreach (var l in Languages) if (string.Equals(l.Key, n, StringComparison.OrdinalIgnoreCase)) return l.Key;
                if (x.Parent == x) break;
            }
            return "en";
        }

        /// <summary>Uses the chosen language, or Windows' if none was chosen ("").</summary>
        public static void Use(string chosen)
        {
            string code = string.IsNullOrEmpty(chosen) ? FromCulture(CultureInfo.CurrentUICulture) : chosen;
            table = Load(code) ?? new Dictionary<string, string>(StringComparer.Ordinal);
            Code = table.Count > 0 || code == "en" ? code : "en";
            try { culture = Code == "en" ? CultureInfo.GetCultureInfo("en-GB") : CultureInfo.GetCultureInfo(Code); }
            catch { culture = CultureInfo.InvariantCulture; }
        }

        /// <summary>A language's translations from the exe (null if there's no such file).</summary>
        public static Dictionary<string, string> Load(string code)
        {
            if (code == "en") return new Dictionary<string, string>(StringComparer.Ordinal);
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TicketWatch.lang." + code + ".txt");
            if (s == null) return null;
            using (var r = new StreamReader(s, Encoding.UTF8)) return Parse(r.ReadToEnd());
        }

        /// <summary>"English<TAB>Translation" lines; "\n" in either part is a line break; # starts a comment.</summary>
        public static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string en = Unescape(line.Substring(0, tab)), tr = Unescape(line.Substring(tab + 1));
                if (tr.Length > 0) d[en] = tr;
            }
            return d;
        }

        public static string Escape(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\t", "\\t"); }

        static string Unescape(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char c = s[++i];
                    sb.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        /// <summary>The English text in the current language.</summary>
        public static string T(string en)
        {
            if (string.IsNullOrEmpty(en)) return en;
            string tr;
            return table.TryGetValue(en, out tr) ? tr : en;
        }

        /// <summary>T, then fills in {0}, {1}... A translation with broken placeholders falls back to English.</summary>
        public static string F(string en, params object[] args)
        {
            try { return string.Format(T(en), args); }
            catch (FormatException) { return string.Format(en, args); }
        }

        /// <summary>The English text with its {0} filled in - for the log.</summary>
        public static string English(string en, params object[] args)
        {
            try { return string.Format(CultureInfo.InvariantCulture, en, args); } catch (FormatException) { return en; }
        }

        /// <summary>Lays a window out right to left when the language needs it (Arabic).</summary>
        public static void ApplyDirection(System.Windows.Forms.Form f)
        {
            if (!RightToLeft) return;
            f.RightToLeft = System.Windows.Forms.RightToLeft.Yes;
            f.RightToLeftLayout = true;
        }
    }
}
