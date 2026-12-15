// Seven days of history, on this PC only: one row a minute, plus the sentences. Nothing is ever sent anywhere.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LagE
{
    public sealed class Row      // one second (live) or one minute (history)
    {
        public DateTime T;
        public float Down, Up;          // Mbps
        public float PeakDown, PeakUp;
        public int Ping = -2, Worst = -2;   // typical and worst
        public int Lost, Count = 1, Router = -2;
        public KeyValuePair<string, Use>[] Top = new KeyValuePair<string, Use>[0];   // bytes in this row
    }

    public sealed class Store
    {
        public readonly string Dir;
        public readonly List<Row> Minutes = new List<Row>();
        public readonly List<NetEvent> Old = new List<NetEvent>();
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        public Store(string dir)
        {
            Dir = dir;
            try
            {
                Directory.CreateDirectory(dir);
                foreach (string f in Directory.GetFiles(dir, "*.tsv"))
                {
                    var m = Regex.Match(Path.GetFileName(f), @"^(minutes|events)-(\d{8})\.tsv$");
                    DateTime d;
                    if (!m.Success || !DateTime.TryParseExact(m.Groups[2].Value, "yyyyMMdd", C, DateTimeStyles.None, out d)) continue;
                    if (d < DateTime.Today.AddDays(-7)) { try { File.Delete(f); } catch { } continue; }
                    foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                        try { if (m.Groups[1].Value == "minutes") Minutes.Add(ReadRow(line)); else Old.Add(ReadEvent(line)); } catch { }
                }
                Minutes.Sort((a, b) => a.T.CompareTo(b.T));
                Old.Sort((a, b) => a.Start.CompareTo(b.Start));
            }
            catch { }
        }

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Replace('|', '/'); }

        static Row ReadRow(string l)
        {
            var p = l.Split('\t');
            var r = new Row
            {
                T = DateTime.ParseExact(p[0], "s", C), Down = float.Parse(p[1], C), Up = float.Parse(p[2], C), PeakDown = float.Parse(p[3], C), PeakUp = float.Parse(p[4], C),
                Ping = int.Parse(p[5], C), Worst = int.Parse(p[6], C), Lost = int.Parse(p[7], C), Count = int.Parse(p[8], C), Router = int.Parse(p[9], C)
            };
            r.Top = p[10].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(x =>
            {
                var q = x.Split('=');
                return new KeyValuePair<string, Use>(string.Join("=", q.Take(q.Length - 2)), new Use { Down = long.Parse(q[q.Length - 2], C), Up = long.Parse(q[q.Length - 1], C) });
            }).ToArray();
            return r;
        }

        static NetEvent ReadEvent(string l)
        {
            var p = l.Split('\t');
            return new NetEvent
            {
                Start = DateTime.ParseExact(p[0], "s", C), End = DateTime.ParseExact(p[1], "s", C), Kind = (Kind)Enum.Parse(typeof(Kind), p[2]),
                Cause = (Cause)Enum.Parse(typeof(Cause), p[3]), Program = p[4], Text = p[5]
            };
        }

        void Append(string kind, DateTime t, string line)
        {
            try { File.AppendAllText(Path.Combine(Dir, kind + "-" + t.ToString("yyyyMMdd", C) + ".tsv"), line + "\r\n", new UTF8Encoding(false)); } catch { }
        }

        public void Add(NetEvent e)
        {
            Append("events", e.Start, string.Join("\t", e.Start.ToString("s", C), e.End.ToString("s", C), e.Kind, e.Cause, Clean(e.Program), Clean(e.Text)));
        }

        public void Add(Row r)
        {
            Minutes.Add(r);
            DateTime cut = DateTime.Now.AddDays(-7);
            while (Minutes.Count > 0 && Minutes[0].T < cut) Minutes.RemoveAt(0);
            Append("minutes", r.T, string.Join("\t", r.T.ToString("s", C), r.Down.ToString("0.###", C), r.Up.ToString("0.###", C), r.PeakDown.ToString("0.##", C), r.PeakUp.ToString("0.##", C),
                r.Ping, r.Worst, r.Lost, r.Count, r.Router, string.Join("|", r.Top.Select(x => Clean(x.Key) + "=" + x.Value.Down + "=" + x.Value.Up))));
        }

        public static Row Minute(List<Row> sec)
        {
            var r = new Row { T = sec[0].T, Count = sec.Count };
            r.Down = sec.Average(x => x.Down); r.Up = sec.Average(x => x.Up);
            r.PeakDown = sec.Max(x => x.Down); r.PeakUp = sec.Max(x => x.Up);
            var p = sec.Where(x => x.Ping >= 0).Select(x => x.Ping).OrderBy(x => x).ToList();
            if (p.Count > 0) { r.Ping = p[p.Count / 2]; r.Worst = p[p.Count - 1]; }
            else if (sec.Any(x => x.Ping == -1)) { r.Ping = r.Worst = -1; }
            r.Lost = sec.Count(x => x.Ping == -1);
            var q = sec.Where(x => x.Router >= 0).Select(x => x.Router).OrderBy(x => x).ToList();
            if (q.Count > 0) r.Router = q[q.Count / 2];
            r.Top = Sum(sec).Take(8).ToArray();
            return r;
        }

        public static IEnumerable<KeyValuePair<string, Use>> Sum(IEnumerable<Row> rows)
        {
            var d = new Dictionary<string, Use>();
            foreach (var r in rows)
                foreach (var t in r.Top) { Use u; d.TryGetValue(t.Key, out u); u.Down += t.Value.Down; u.Up += t.Value.Up; d[t.Key] = u; }
            return d.OrderByDescending(x => x.Value.Down + x.Value.Up);
        }

        // ---- settings: one key=value per line ----
        public Dictionary<string, string> Settings()
        {
            var d = new Dictionary<string, string>();
            try { foreach (string l in File.ReadAllLines(Path.Combine(Dir, "settings.txt"))) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); } } catch { }
            return d;
        }
        public void Save(Dictionary<string, string> d) { try { File.WriteAllLines(Path.Combine(Dir, "settings.txt"), d.Select(x => x.Key + "=" + x.Value)); } catch { } }

        // ---- the report a friend can send ----
        static readonly Regex Ip4 = new Regex(@"\b\d{1,3}(\.\d{1,3}){3}\b"), Mac = new Regex(@"\b([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b"),
            Ip6 = new Regex(@"(?<![\w:])([0-9A-Fa-f]{1,4}:){3,7}[0-9A-Fa-f]{0,4}|\b[0-9A-Fa-f]{1,4}(:[0-9A-Fa-f]{1,4})*::([0-9A-Fa-f]{1,4}(:[0-9A-Fa-f]{1,4})*)?"),
            Mail = new Regex(@"\b[\w.+-]+@[\w-]+(\.[\w-]+)+\b"), Users = new Regex(@"(?i)\\Users\\[^\\\r\n]+");

        public static string Scrub(string s, params string[] secrets)
        {
            foreach (string x in secrets.Where(x => !string.IsNullOrEmpty(x) && x.Length >= 3).OrderByDescending(x => x.Length))
                s = Regex.Replace(s, Regex.Escape(x), "[hidden]", RegexOptions.IgnoreCase);
            s = Users.Replace(s, @"\Users\[hidden]");
            s = Mail.Replace(s, "[hidden]"); s = Mac.Replace(s, "[hidden]"); s = Ip6.Replace(s, "[hidden]"); s = Ip4.Replace(s, "[hidden]");
            return s;
        }
    }
}
