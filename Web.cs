using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CrossCrease
{
    // crosscrease.com's public API: the same answers the website's Stats, Matches and Players pages
    // use, so the launcher always shows the same numbers as the website (website README, "Server
    // numbers", "Matches", "Players", "Live rink"). Read-only, no sign-in.
    static class Web
    {
        const string DefaultBase = "https://crosscrease.com/dashboard/api/public/";

        // CROSSCREASE_WEB_API: a local test copy of the website only (http://127.0.0.1, localhost or [::1]).
        public static string Base
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("CROSSCREASE_WEB_API") ?? "";
                if (Regex.IsMatch(over, @"^http://(127\.0\.0\.1|localhost|\[::1\])(:[0-9]{1,5})?(/[A-Za-z0-9/_.-]*)?/$")) return over;
                return DefaultBase;
            }
        }

        public const string Site = "https://crosscrease.com";

        // GETs one endpoint ("stats", "matches?page=0", ...). Null and a message when it fails.
        public static Dictionary<string, object> Get(string path, out string error) { return GetUrl(Base + path, out error); }

        // GETs a JSON file at a full crosscrease.com address (for example the website's games list).
        public static Dictionary<string, object> GetUrl(string url, out string error)
        {
            error = null;
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = PackageStore.UserAgent;
                request.Timeout = request.ReadWriteTimeout = 15000;
                // .NET allows 2 connections a host by default: pages that look up many players at once
                // (and the polls of the other pages) would wait in line.
                if (request.ServicePoint.ConnectionLimit < 12) request.ServicePoint.ConnectionLimit = 12;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };
                    return serializer.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                }
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                error = response != null && (int)response.StatusCode == 404 ? "Not found." : "crosscrease.com cannot be reached right now.";
            }
            catch { error = "crosscrease.com sent an answer the launcher cannot read."; }
            return null;
        }

        // Downloads one endpoint's bytes (a saved replay); null when it fails or is larger than the limit.
        public static byte[] GetBytes(string path, int limit)
        {
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
                var request = (HttpWebRequest)WebRequest.Create(Base + path);
                request.UserAgent = PackageStore.UserAgent;
                request.Timeout = request.ReadWriteTimeout = 30000;
                request.AutomaticDecompression = DecompressionMethods.GZip;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var source = response.GetResponseStream())
                using (var target = new MemoryStream())
                {
                    var part = new byte[65536];
                    int n;
                    while ((n = source.Read(part, 0, part.Length)) > 0)
                    {
                        target.Write(part, 0, n);
                        if (target.Length > limit) return null;
                    }
                    return target.ToArray();
                }
            }
            catch (WebException) { return null; }
            catch (IOException) { return null; }
        }

        public static string Escape(string value) { return Uri.EscapeDataString(value ?? ""); }

        // ----- reading answers -----

        public static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v is string ? (string)v : "";
        }

        public static int Int(Dictionary<string, object> d, string key, int fallback = 0)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            if (v is decimal) return (int)(decimal)v;
            if (v is double) return (int)(double)v;
            return fallback;
        }

        // A number that may be fractional (rates); null when absent or null.
        public static double? Num(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return null;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            if (v is decimal) return (double)(decimal)v;
            if (v is double) return (double)v;
            return null;
        }

        public static bool Has(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v != null;
        }

        public static bool Bool(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v is bool && (bool)v;
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
        }

        public static List<object> Arr(object value)
        {
            var list = new List<object>();
            if (value is IEnumerable && !(value is string) && !(value is IDictionary))
                foreach (var item in (IEnumerable)value) list.Add(item);
            return list;
        }

        public static List<object> Arr(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) ? Arr(v) : new List<object>();
        }

        public static List<Dictionary<string, object>> Items(Dictionary<string, object> d, string key)
        {
            var list = new List<Dictionary<string, object>>();
            foreach (var item in Arr(d, key)) if (item is Dictionary<string, object>) list.Add((Dictionary<string, object>)item);
            return list;
        }

        // Parsed times are kept: pages read the same times on every frame.
        static readonly Dictionary<string, DateTime?> times = new Dictionary<string, DateTime?>();
        public static DateTime? Time(Dictionary<string, object> d, string key)
        {
            string s = Str(d, key);
            if (s.Length == 0) return null;
            DateTime? known;
            lock (times)
                if (times.TryGetValue(s, out known)) return known;
            DateTime t;
            known = DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t : (DateTime?)null;
            lock (times)
            {
                if (times.Count > 20000) times.Clear();
                times[s] = known;
            }
            return known;
        }

        // "just now", "4 min ago", "3 h ago", "2 days ago", "12 Nov".
        public static string Ago(DateTime? utc)
        {
            if (utc == null) return "";
            var span = DateTime.UtcNow - utc.Value;
            if (span.TotalSeconds < 60) return "just now";
            if (span.TotalMinutes < 60) return (int)span.TotalMinutes + " min ago";
            if (span.TotalHours < 24) return (int)span.TotalHours + " h ago";
            if (span.TotalDays < 7) return (int)span.TotalDays + (span.TotalDays < 2 ? " day ago" : " days ago");
            return utc.Value.ToLocalTime().ToString("d MMM", CultureInfo.InvariantCulture);
        }

        public static string Minutes(DateTime? utc)
        {
            if (utc == null) return "";
            int m = Math.Max(0, (int)(DateTime.UtcNow - utc.Value).TotalMinutes);
            return m < 1 ? "under a minute" : m == 1 ? "1 min" : m + " min";
        }
    }

    // What the launcher knows about each game id from its profiles: the shown name and colour.
    static class Games
    {
        static readonly Dictionary<string, Tuple<string, Color>> known = new Dictionary<string, Tuple<string, Color>>(StringComparer.OrdinalIgnoreCase);

        public static void Set(string id, string name, Color color) { if (!string.IsNullOrEmpty(id)) known[id] = Tuple.Create(name, color); }

        public static string Name(string id)
        {
            Tuple<string, Color> g;
            if (id != null && known.TryGetValue(id, out g) && !string.IsNullOrEmpty(g.Item1)) return g.Item1;
            if (string.Equals(id, "nhl24-icehouse", StringComparison.OrdinalIgnoreCase)) return "NHL 24 (ICEHOUSE)"; // made outside CrossCrease, no profile
            return id != null && id.StartsWith("nhl", StringComparison.OrdinalIgnoreCase) && id.Length > 3 ? "NHL " + id.Substring(3) : (id ?? "");
        }

        public static Color Color(string id)
        {
            Tuple<string, Color> g;
            return id != null && known.TryGetValue(id, out g) ? g.Item2 : Ui.Brand;
        }

        // Games in the order every list shows them: by name, numbers as numbers (NHL 17, NHL 20, NHL 27).
        public static int Compare(string a, string b)
        {
            int c = MainForm.NaturalCompare(Name(a), Name(b));
            return c != 0 ? c : MainForm.NaturalCompare(a, b);
        }

        public static List<string> Sorted(IEnumerable<string> ids)
        {
            var list = new List<string>(ids);
            list.Sort(Compare);
            return list;
        }

        // Items with a "game" key (the website's servers, matches, players), in that order; the
        // website's order within one game is kept.
        public static List<Dictionary<string, object>> Sorted(List<Dictionary<string, object>> items)
        {
            var indexed = new List<KeyValuePair<int, Dictionary<string, object>>>();
            for (int i = 0; i < items.Count; i++) indexed.Add(new KeyValuePair<int, Dictionary<string, object>>(i, items[i]));
            indexed.Sort((x, y) => { int c = Compare(Web.Str(x.Value, "game"), Web.Str(y.Value, "game")); return c != 0 ? c : x.Key.CompareTo(y.Key); });
            return indexed.ConvertAll(p => p.Value);
        }
    }
}
