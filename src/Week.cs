// The last 7 nights at a glance, from the saved sentences and minute rows. Pure: no Windows calls, so it can be tested.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace LagE
{
    public sealed class Night
    {
        public DateTime Day;                    // the evening's date (with a 6 AM split, 1:30 AM Sunday belongs to Saturday)
        public int[] ByGroup = new int[Week.Groups.Length];
        public int Count { get { return ByGroup.Sum(); } }
        public double SlowMinutes;
        public int[] ByHour = new int[24];      // lag events starting in each hour of the clock
        public int WorstPing = -1, LostSeconds, Watched;   // seconds Lag-E was open
        public DateTime WorstAt, First, Last;
        public int UsualPing = -1, RouterPing = -1, IspCount;
    }

    public static class Week
    {
        public static readonly string[] Groups = { "Internet company", "A program on this PC", "Router, cable or Wi-Fi", "Farther out", "Other" };
        public static int Group(Cause c)
        {
            switch (c)
            {
                case Cause.Isp: return 0;
                case Cause.Program: return 1;
                case Cause.Home: return 2;
                case Cause.Far: return 3;
                default: return 4;          // this PC, cable out, DNS
            }
        }

        public static DateTime NightOf(DateTime t, int splitHour) { return t.AddHours(-splitHour).Date; }

        public static List<Night> Build(IEnumerable<NetEvent> events, IEnumerable<Row> minutes, DateTime now, int splitHour)
        {
            DateTime last = NightOf(now, splitHour);
            var nights = Enumerable.Range(0, 7).Select(i => new Night { Day = last.AddDays(i - 6) }).ToList();
            Func<DateTime, Night> find = t => { int i = (int)(NightOf(t, splitHour) - nights[0].Day).TotalDays; return i >= 0 && i < 7 ? nights[i] : null; };

            foreach (var e in events)
            {
                if (e.Kind != Kind.Lag) continue;
                var n = find(e.Start);
                if (n == null) continue;
                int g = Group(e.Cause);
                n.ByGroup[g]++;
                if (g == 0) n.IspCount++;
                n.ByHour[e.Start.Hour]++;
                n.SlowMinutes += Math.Max(1, (e.End - e.Start).TotalSeconds + 1) / 60.0;
                if (n.First == default(DateTime) || e.Start < n.First) n.First = e.Start;
                if (e.End > n.Last) n.Last = e.End;
            }
            var pings = nights.Select(x => new List<int>()).ToArray();
            var routers = nights.Select(x => new List<int>()).ToArray();
            foreach (var r in minutes)
            {
                var n = find(r.T);
                if (n == null) continue;
                int i = nights.IndexOf(n);
                n.Watched += r.Count;
                n.LostSeconds += r.Lost;
                if (r.Worst > n.WorstPing) { n.WorstPing = r.Worst; n.WorstAt = r.T; }
                if (r.Ping >= 0) pings[i].Add(r.Ping);
                if (r.Router >= 0) routers[i].Add(r.Router);
            }
            for (int i = 0; i < 7; i++)
            {
                if (pings[i].Count > 0) { pings[i].Sort(); nights[i].UsualPing = pings[i][pings[i].Count / 2]; }
                if (routers[i].Count > 0) { routers[i].Sort(); nights[i].RouterPing = routers[i][routers[i].Count / 2]; }
            }
            return nights;
        }

        static string H(int h) { return (h % 12 == 0 ? 12 : h % 12) + (h < 12 ? " AM" : " PM"); }

        // The hour of the clock with the most slow moments over the week, as "8 PM to 9 PM".
        public static string WorstHours(List<Night> nights)
        {
            var by = new int[24];
            foreach (var n in nights) for (int h = 0; h < 24; h++) by[h] += n.ByHour[h];
            int best = Array.IndexOf(by, by.Max());
            if (by[best] == 0) return null;
            // widen to neighbours that are at least half as bad
            int a = best, b = best;
            while (by[(a + 23) % 24] * 2 >= by[best] && a - 1 != best - 23) { a = (a + 23) % 24; if (a == (best + 1) % 24) break; }
            while (by[(b + 1) % 24] * 2 >= by[best] && (b + 1) % 24 != a) b = (b + 1) % 24;
            return H(a) + " to " + H((b + 1) % 24);
        }

        public static string Summary(List<Night> nights)
        {
            int total = nights.Sum(n => n.Count);
            if (total == 0) return nights.Sum(n => n.Watched) == 0 ? "Nothing recorded this week yet. Lag-E only watches while it's open." : "No slow moments this week while Lag-E was open.";
            int isp = nights.Sum(n => n.IspCount);
            var bad = nights.Where(n => n.Count > 0).ToList();
            string s = total + " slow moments on " + bad.Count + " of 7 nights. " + (int)Math.Round(100.0 * isp / total) + "% pointed at your internet company (router fine, nothing heavy on this PC).";
            string w = WorstHours(nights);
            if (w != null) s += " Worst time: " + w + ".";
            return s;
        }

        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        // Plain facts for a complaint to the internet company. Times, pings and loss only.
        public static string Complaint(List<Night> nights, IEnumerable<NetEvent> events, int splitHour)
        {
            var o = new StringBuilder();
            var isp = events.Where(e => e.Kind == Kind.Lag && e.Cause == Cause.Isp).ToList();
            o.AppendLine("Internet problems, measured on my PC with a monitoring program (E-Dustries Lag-E)");
            o.AppendLine("Method: one ping a second to my router and to two public servers (1.1.1.1 and 8.8.8.8). \"Slow\" = ping at least 2.5 times normal and 40 ms higher, or no answer.");
            o.AppendLine("During every time below, my router answered normally and no program on my PC was using much bandwidth.").AppendLine();
            foreach (var n in nights)
            {
                var mine = isp.Where(e => NightOf(e.Start, splitHour) == n.Day).OrderBy(e => e.Start).ToList();
                if (mine.Count == 0) continue;
                double mins = mine.Sum(e => Math.Max(1, (e.End - e.Start).TotalSeconds + 1)) / 60.0;
                o.AppendLine(n.Day.ToString("dddd, MMMM d, yyyy", C) + " (evening): " + mine.Count + " slow periods, about " + Math.Round(mins) + " minutes in total, between "
                    + mine[0].Start.ToString("h:mm tt", C) + " and " + mine[mine.Count - 1].End.ToString("h:mm tt", C) + ".");
                o.AppendLine("  Normal ping " + (n.UsualPing >= 0 ? n.UsualPing + " ms" : "unknown") + ", worst " + (n.WorstPing >= 0 ? n.WorstPing + " ms at " + n.WorstAt.ToString("h:mm tt", C) : "unknown")
                    + ", " + n.LostSeconds + " seconds with no answer at all. Router ping stayed about " + (n.RouterPing >= 0 ? n.RouterPing + " ms" : "normal") + ".");
                foreach (var e in mine.OrderByDescending(e => e.End - e.Start).Take(3).OrderBy(e => e.Start))
                    o.AppendLine("  " + e.Start.ToString("h:mm:ss tt", C) + ": " + e.Text.Split(new[] { ". " }, StringSplitOptions.None)[0] + ".");
            }
            if (isp.Count == 0) o.AppendLine("(No slow periods pointing at the internet company in the last 7 days.)");
            o.AppendLine().AppendLine("I can provide more detail. The program saves a record each minute.");
            return o.ToString();
        }
    }
}
