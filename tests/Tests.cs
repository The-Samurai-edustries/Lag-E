// lagtest.exe logic            made-up nets through the detector (no admin)
// lagtest.exe shot out.png [w h]   the real window with a made-up hour, off screen (no admin)
// lagtest.exe live out.txt     needs admin: real numbers against a known download and upload, a real spike, a quiet minute, CPU and memory
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LagE
{
    static class Tests
    {
        static int fails, checks;
        static void Check(string what, bool ok, string got = "") { checks++; if (!ok) fails++; Console.WriteLine((ok ? "ok   " : "FAIL ") + what + (ok ? "" : "  -> " + got)); }

        class World
        {
            public Detector D = new Detector { CapDown = 100, CapUp = 20 };
            public DateTime T = new DateTime(2026, 12, 3, 20, 0, 0);
            public Random R = new Random(7);
            public void Run(int secs, Action<Sample, int> change = null)
            {
                for (int i = 0; i < secs; i++)
                {
                    var s = new Sample { T = T, Router = R.Next(0, 2), Isp = 8 + R.Next(0, 4), A = 11 + R.Next(0, 6), B = 12 + R.Next(0, 6), Cpu = 20 };
                    if (R.Next(60) == 0) s.B = -1;                      // one server misses one now and then, as measured here
                    if (R.Next(90) == 0) s.A = 45;                      // a lone blip
                    Use(s, "Discord", 0.4, 0.2); Use(s, "Google Chrome", R.NextDouble() * 3, 0.1);
                    change?.Invoke(s, i);
                    D.Feed(s); T = T.AddSeconds(1);
                }
            }
            public static void Use(Sample s, string p, double down, double up)
            {
                Use u; s.Progs.TryGetValue(p, out u); u.Down += (long)(down * 125000); u.Up += (long)(up * 125000); s.Progs[p] = u;
                s.Down += (long)(down * 125000); s.Up += (long)(up * 125000);
            }
            public List<NetEvent> Lags { get { return D.Events.Where(x => x.Kind == Kind.Lag).ToList(); } }
        }
        static void Ping(Sample s, int ms) { s.A = s.B = s.Isp = ms; }

        static void Logic()
        {
            var w = new World(); w.Run(7200);
            Check("2 quiet hours, no alarm", w.D.Events.Count == 0, string.Join(" / ", w.D.Events.Select(x => x.Text)));
            Check("says fine", w.D.Level == 1, w.D.Headline);

            w = new World(); w.Run(120); w.Run(30, (s, i) => { World.Use(s, "Steam", 90, 1); Ping(s, 150 + i * 3); }); w.Run(30);
            Check("Steam spike named", w.Lags.Count == 1 && w.Lags[0].Program == "Steam" && !w.Lags[0].Open, Dump(w));
            Check("Steam told once", w.D.Events.Count == 1, Dump(w));
            Console.WriteLine("       " + w.D.Events[0].Text);

            w = new World(); w.Run(120); w.Run(30, (s, i) => World.Use(s, "Steam", 60, 1)); w.Run(30);
            Check("Harmless download is busy, not lag", w.Lags.Count == 0 && w.D.Events.Count == 1 && w.D.Events[0].Program == "Steam", Dump(w));
            Console.WriteLine("       " + w.D.Events[0].Text);

            w = new World(); w.Run(120); w.Run(20, (s, i) => { World.Use(s, "OneDrive", 0.2, 18); Ping(s, 240); }); w.Run(30);
            Check("Upload spike named", w.Lags.Count == 1 && w.Lags[0].Program == "OneDrive" && w.Lags[0].Text.Contains("uploading"), Dump(w));

            w = new World(); w.Run(120); w.Run(20, (s, i) => { Ping(s, 200); }); w.Run(30);
            Check("No load = internet company or another device", w.Lags.Count == 1 && w.Lags[0].Cause == Cause.Isp && w.Lags[0].Text.Contains("Probably"), Dump(w));

            w = new World(); w.Run(120); w.Run(20, (s, i) => { Ping(s, 200); s.Isp = 9; }); w.Run(30);
            Check("First stop fine = farther out", w.Lags.Count == 1 && w.Lags[0].Cause == Cause.Far, Dump(w));

            w = new World(); w.Run(120, (s, i) => { s.Wifi = true; s.Signal = 70; }); w.Run(20, (s, i) => { Ping(s, 180); s.Router = 120; s.Wifi = true; s.Signal = 28; }); w.Run(30, (s, i) => s.Wifi = true);
            Check("Router bad on Wi-Fi = home, signal shown", w.Lags.Count == 1 && w.Lags[0].Cause == Cause.Home && w.Lags[0].Text.Contains("28%"), Dump(w));

            w = new World(); w.Run(120); w.Run(20, (s, i) => s.Router = 90); w.Run(30);
            Check("Router slow to answer pings but net fine = no alarm", w.D.Events.Count == 0, Dump(w));

            w = new World(); w.Run(120); w.Run(20, (s, i) => s.B = 400); w.Run(30);
            Check("One slow public server = no alarm", w.D.Events.Count == 0, Dump(w));

            w = new World(); w.Run(120); w.Run(20, (s, i) => { Ping(s, 180); s.Router = 120; s.Cpu = 99; }); w.Run(30);
            Check("PC flat out", w.Lags.Count == 1 && w.Lags[0].Cause == Cause.Pc, Dump(w));

            w = new World(); w.Run(120); w.Run(15, (s, i) => { s.A = s.B = s.Isp = -1; }); w.Run(30);
            Check("Internet out", w.Lags.Count == 1 && w.Lags[0].Text.StartsWith("Nothing got through") && w.Lags[0].Cause == Cause.Isp, Dump(w));

            w = new World(); w.Run(120); w.Run(15, (s, i) => { s.Connected = false; s.A = s.B = s.Isp = s.Router = -1; }); w.Run(30);
            Check("Cable out", w.Lags.Count == 1 && w.Lags[0].Cause == Cause.Cut, Dump(w));

            w = new World(); w.Run(300, (s, i) => World.Use(s, "YouTube app", 45, 0.5)); int before = w.Lags.Count; w.Run(20, (s, i) => { World.Use(s, "YouTube app", 45, 0.5); Ping(s, 200); }); w.Run(30, (s, i) => World.Use(s, "YouTube app", 45, 0.5));
            Check("Steady stream that was fine before isn't blamed", before == 0 && w.Lags.Count == 1 && w.Lags[0].Cause != Cause.Program, Dump(w));

            w = new World(); w.Run(120); w.Run(90, (s, i) => { if (w.R.Next(5) == 0) s.A = -1; if (w.R.Next(5) == 0) s.B = -1; }); w.Run(90);
            Check("Leaky line (20% loss) caught, told once", w.Lags.Count == 1 && w.Lags[0].Text.Contains("lost"), Dump(w));
            if (w.Lags.Count > 0) Console.WriteLine("       " + w.Lags[0].Text);

            w = new World(); w.Run(120); w.Run(60, (s, i) => { if (i % 6 == 0) Ping(s, 160); }); w.Run(90);
            Check("Stutter every 6 seconds caught, told once", w.Lags.Count == 1, Dump(w));
            if (w.Lags.Count > 0) Console.WriteLine("       " + w.Lags[0].Text);

            w = new World(); w.Run(120); w.Run(20, (s, i) => { s.Down += 90 * 125000; Ping(s, 200); }); w.Run(30);
            Check("Unnamed traffic (Docker) admitted", w.Lags.Count == 1 && w.Lags[0].Program.StartsWith("Something"), Dump(w));

            w = new World(); w.Run(60, (s, i) => { s.A = s.B = s.Isp = s.Router = -2; });
            Check("Pings blocked = says so", w.D.Events.Count == 0 && w.D.Headline.StartsWith("No ping"), w.D.Headline);

            w = new World(); w.Run(60); w.T = w.T.AddHours(3); w.Run(60);
            Check("Sleep for 3 hours = no alarm", w.D.Events.Count == 0, Dump(w));

            w = new World(); w.D.CapUp = 5; w.Run(120); w.Run(30, (s, i) => { World.Use(s, "Cloud backup", 0.1, 4.5); if (i % 8 != 0) s.A = s.B = s.Isp = -1; }); w.Run(30);
            Check("Line so full that nearly all is lost: program still named", w.Lags.Count == 1 && w.Lags[0].Program == "Cloud backup", Dump(w));
            w = new World(); w.Run(120); w.Run(20, (s, i) => World.Use(s, "Steam", 60, 1)); w.Run(15, (s, i) => { s.Progs.Clear(); s.Down = s.Up = 0; s.A = s.B = s.Isp = -1; }); w.Run(30);
            Check("Blackout cutting off a download: download not blamed", w.Lags.Count == 1 && w.Lags[0].Cause == Cause.Isp, Dump(w));
            // ---- Week ----
            var now = new DateTime(2026, 12, 14, 1, 30, 0);       // 1:30 AM Monday: still Sunday night
            var evs = new List<NetEvent>();
            Func<DateTime, Cause, int, NetEvent> ev = (t, c, secs) => new NetEvent { Start = t, End = t.AddSeconds(secs), Kind = Kind.Lag, Cause = c, Text = "Ping went from 14 to 300 for " + secs + " seconds. Probably your internet company." };
            evs.Add(ev(new DateTime(2026, 12, 13, 20, 10, 0), Cause.Isp, 59));
            evs.Add(ev(new DateTime(2026, 12, 13, 20, 40, 0), Cause.Isp, 59));
            evs.Add(ev(new DateTime(2026, 12, 14, 0, 30, 0), Cause.Isp, 119));     // after midnight: same night
            evs.Add(ev(new DateTime(2026, 12, 12, 21, 0, 0), Cause.Program, 30));
            evs.Add(ev(new DateTime(2026, 12, 5, 21, 0, 0), Cause.Isp, 30));       // older than 7 nights
            evs.Add(new NetEvent { Start = new DateTime(2026, 12, 13, 21, 0, 0), End = new DateTime(2026, 12, 13, 21, 5, 0), Kind = Kind.Traffic, Cause = Cause.Program, Text = "busy" });
            var mins = new List<Row> { new Row { T = new DateTime(2026, 12, 13, 20, 10, 0), Ping = 30, Worst = 297, Lost = 7, Count = 60, Router = 1 }, new Row { T = new DateTime(2026, 12, 13, 19, 0, 0), Ping = 14, Worst = 20, Count = 60, Router = 1 }, new Row { T = new DateTime(2026, 12, 13, 18, 0, 0), Ping = 14, Worst = 21, Count = 60, Router = 1 } };
            var nights = Week.Build(evs, mins, now, 6);
            var sun = nights[6];
            Check("Week: 7 nights, newest is Sunday the 13th", nights.Count == 7 && sun.Day == new DateTime(2026, 12, 13), sun.Day.ToString());
            Check("Week: 12:30 AM counts for the night before", sun.Count == 3 && sun.IspCount == 3 && sun.ByHour[0] == 1 && sun.ByHour[20] == 2, sun.Count + " " + sun.ByHour[0]);
            Check("Week: busy lines and old nights left out", nights.Sum(n => n.Count) == 4 && nights[5].ByGroup[1] == 1, nights.Sum(n => n.Count).ToString());
            Check("Week: worst ping and loss per night", sun.WorstPing == 297 && sun.WorstAt.Hour == 20 && sun.LostSeconds == 7 && sun.UsualPing == 14 && sun.RouterPing == 1, sun.WorstPing + " " + sun.UsualPing);
            Check("Week: slow minutes", Math.Abs(sun.SlowMinutes - 4) < 0.01, sun.SlowMinutes.ToString());
            string sm = Week.Summary(nights);
            Check("Week: summary names the worst hours", sm.StartsWith("4 slow moments on 2 of 7 nights. 75%") && sm.Contains("Worst time: 8 PM to 10 PM"), sm);
            string cp = Week.Complaint(nights, evs, 6);
            Check("Complaint: ISP nights only, with times, ping and router", cp.Contains("Sunday, December 13, 2026") && cp.Contains("3 slow periods") && cp.Contains("worst 297 ms at 8:10 PM") && cp.Contains("Router ping stayed about 1 ms") && !cp.Contains("December 12") && !cp.Contains("December 5"), cp);
            Console.WriteLine(cp);
            Check("Week: empty week says so", Week.Summary(Week.Build(new List<NetEvent>(), new List<Row>(), now, 6)).StartsWith("Nothing recorded"));
            int gu, gw, gl, gj; Games.Stats(new[] { 20, 22, -1, 24, 90 }, out gu, out gw, out gl, out gj);
            Check("Gamer stats", gu == 24 && gw == 90 && gl == 1 && gj == 23, gu + " " + gw + " " + gl + " " + gj);
            Check("Gamer: NA only by default, 1 ping a second each", Games.Make(false).Count == 3 && Games.Make(false).All(x => x.Game == "Fortnite"));

            int q = 0;
            w = new World(); w.Run(120, (s, i) => { if (i % 15 == 0) q++; s.DnsSeq = q; s.Dns = 20; }); w.Run(60, (s, i) => { if (i % 15 == 0) q++; s.DnsSeq = q; s.Dns = -1; });
            Check("DNS dead, pings fine", w.Lags.Count == 1 && w.Lags[0].Cause == Cause.Dns && w.Lags[0].Open && w.D.Headline.StartsWith("Website names"), Dump(w));
            w.Run(60, (s, i) => { if (i % 15 == 0) q++; s.DnsSeq = q; s.Dns = 20; });
            Check("DNS back, told once", w.Lags.Count == 1 && !w.Lags[0].Open && w.D.Level == 1, Dump(w));
            Console.WriteLine("       " + w.Lags[0].Text);
            w = new World(); w.Run(120, (s, i) => { if (i % 15 == 0) q++; s.DnsSeq = q; s.Dns = i == 45 ? -1 : 20; if (i >= 45 && i < 60) s.Dns = -1; });
            Check("One failed lookup = no alarm", w.D.Events.Count == 0, Dump(w));
            w = new World(); w.Run(120); w.Run(40, (s, i) => { s.A = s.B = s.Isp = -1; if (i % 5 == 0) q++; s.DnsSeq = q; s.Dns = -1; }); w.Run(40, (s, i) => { if (i == 12) q++; s.DnsSeq = q; s.Dns = i < 12 ? -1 : 20; });
            Check("Internet out isn't called DNS", w.Lags.Count == 1 && w.Lags[0].Cause != Cause.Dns, Dump(w));
            w = new World(); w.Run(120); w.Run(60, (s, i) => { if (i % 5 == 0) q++; s.DnsSeq = q; s.Dns = 2600; });
            Check("Slow DNS named", w.Lags.Count == 1 && w.Lags[0].Text.Contains("2.6 seconds"), Dump(w));
            Check("Real lookup answers here", DnsCheck.Ask("example.com") >= 0);
            Check("Missing name still counts as answered", DnsCheck.Ask("no-such-name.example.com") >= 0);

            w = new World(); w.Run(60); var m = w.D.Mark(w.T);
            Check("Mark on a fine net blames game or PC", m.Text.Contains("looked fine"), m.Text);

            string scr = Store.Scrub(@"1.2.3.4 fe80::1234:5 aa:bb:cc:dd:ee:ff C:\Users\Some One\x Bobby me@x.com at 8:42:10 PM 2026", "Bobby");
            Check("Report hides private bits, keeps times", !scr.Contains("1.2.3") && !scr.Contains("fe80") && !scr.Contains("aa:bb") && !scr.Contains("Bobby") && !scr.Contains("@") && scr.Contains("8:42:10 PM"), scr);
            Check("Scrub hides a user folder with a space", !scr.Contains("Some One") && !scr.Contains("One\\"), scr);

            string dir = Path.Combine(Path.GetTempPath(), "lag-e-test-" + Guid.NewGuid().ToString("N"));
            var st = new Store(dir);
            st.Add(new Row { T = DateTime.Now.AddMinutes(-2), Down = 1.5f, Ping = 20, Worst = 40, Count = 60, Top = new[] { new KeyValuePair<string, Use>("A=b|c", new Use { Down = 5, Up = 6 }) } });
            st.Add(new NetEvent { Start = DateTime.Now, End = DateTime.Now, Kind = Kind.Lag, Text = "hi\tthere" });
            File.WriteAllText(Path.Combine(dir, "minutes-20200101.tsv"), "old");
            var s2 = new Store(dir);
            Check("History survives a restart", s2.Minutes.Count == 1 && s2.Old.Count == 1 && s2.Minutes[0].Top[0].Value.Up == 6 && s2.Minutes[0].Top[0].Key == "A=b/c");
            Check("History older than 7 days is deleted", !File.Exists(Path.Combine(dir, "minutes-20200101.tsv")));
            Directory.Delete(dir, true);
            Console.WriteLine(checks + " checks, " + fails + " failed");
        }
        static string Dump(World w) { return w.D.Events.Count + " events: " + string.Join(" / ", w.D.Events.Select(x => x.Kind + " " + x.Cause + " " + x.Text)); }

        static Engine Fake(string dir)
        {
            var eng = new Engine(new Store(dir));
            var w = new World(); w.T = DateTime.Now.AddSeconds(-700);
            eng.Det.CapDown = 100; eng.Det.CapUp = 20;
            Action<Sample, int> add = (s, i) =>
            {
                int k = (int)(s.T - DateTime.Now.AddSeconds(-700)).TotalSeconds;
                World.Use(s, "Windows Update (Delivery Optimization)", 0.02, 0); World.Use(s, "Epic Games Launcher", 0.05, 0.01); World.Use(s, "Windows: Connected Devices Platform and 2 more", 0.001, 0.001);
                if (k > 500 && k < 540) { World.Use(s, "Steam", 85 + w.R.Next(10), 1); Ping(s, 180 + w.R.Next(60)); if (w.R.Next(6) == 0) s.A = s.B = -1; }
                if (k > 620 && k < 640) World.Use(s, "OneDrive", 0.1, 9);
                var r = new Row { T = s.T, Down = (float)Detector.Mbps(s.Down), Up = (float)Detector.Mbps(s.Up), Ping = s.Net, Worst = s.Net, Lost = s.Net == -1 ? 1 : 0, Router = s.Router, Top = s.Progs.OrderByDescending(x => x.Value.Down).ToArray() };
                r.PeakDown = r.Down; r.PeakUp = r.Up; eng.Seconds.Add(r); eng.Now = s;
            };
            eng.Det.Closed = null;
            w.D = eng.Det; w.Run(700, add); eng.Jitter = 3;
            eng.Det.Mark(DateTime.Now.AddSeconds(-30));
            // a made-up week: ISP trouble most evenings, worst 7-10 PM
            var rnd = new Random(3);
            for (int d = 7; d >= 1; d--)
            {
                DateTime night = DateTime.Today.AddDays(-d);
                if (d == 4) continue;
                for (int k = 0; k < 20 + rnd.Next(60); k++)
                {
                    DateTime t = night.AddHours(18 + rnd.NextDouble() * 7);
                    var c = rnd.Next(10) == 0 ? Cause.Program : rnd.Next(15) == 0 ? Cause.Far : Cause.Isp;
                    eng.Det.Events.Add(new NetEvent { Start = t, End = t.AddSeconds(5 + rnd.Next(60)), Kind = Kind.Lag, Cause = c, Program = c == Cause.Program ? "Discord" : "", Text = "Ping went from 14 to " + (150 + rnd.Next(200)) + " for 30 seconds. Probably your internet company." });
                }
                for (int m = 0; m < 24 * 60; m += 10)
                {
                    DateTime t = night.AddHours(6).AddMinutes(m);
                    bool eve = t.Hour >= 19 || t.Hour < 1;
                    eng.Store.Minutes.Add(new Row { T = t, Ping = 14, Worst = eve ? 120 + rnd.Next(250) : 20, Lost = eve ? rnd.Next(5) : 0, Count = 60, Router = 1 });
                }
            }
            eng.Det.Events.Sort((x, y) => x.Start.CompareTo(y.Start));
            eng.Store.Minutes.Sort((x, y) => x.T.CompareTo(y.T));
            foreach (var gr in eng.GameRegions) for (int k = 0; k < 300; k++) gr.Add(gr.Region == "NA-East" ? 20 + rnd.Next(5) + (k > 200 && k < 215 ? 150 : 0) : gr.Region == "NA-Central" ? (rnd.Next(80) == 0 ? -1 : 48 + rnd.Next(8)) : 92 + rnd.Next(6));
            return eng;
        }

        [System.Runtime.InteropServices.DllImport("user32")] static extern IntPtr SendMessage(IntPtr h, int m, int w, int l);
        static IEnumerable<Control> All(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (var x in All(k)) yield return x; } }

        static void Shot(string[] a)
        {
            string dir = Path.Combine(Path.GetTempPath(), "lag-e-shot-" + Guid.NewGuid().ToString("N"));
            Application.EnableVisualStyles();
            var f = new MainForm(Fake(dir)) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
            if (a.Length > 3) { f.MinimumSize = Size.Empty; f.Size = new Size(int.Parse(a[2]), int.Parse(a[3])); }
            f.Show(); if (a.Contains("click")) f.ShowTab(0); else f.ShowTab(a.Contains("week") ? 1 : a.Contains("gamer") ? 2 : 0);
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
            using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height)); b.Save(a[1]); }
            if (a.Contains("click"))   // real mouse messages to every button
                foreach (var b in All(f).OfType<Button>().OrderBy(x => x.Text == "Week" || x.Text == "Gamer" ? 1 : 0).ToList())
                {
                    bool hit = false; b.Click += (q, z) => hit = true;
                    if (b.Text == "Report" || b.Text.StartsWith("What") || b.Text.StartsWith("Copy for")) { Console.WriteLine("skip (opens a window) " + b.Text); continue; }
                    SendMessage(b.Handle, 0x201, 1, 0x000a000a); Application.DoEvents(); SendMessage(b.Handle, 0x202, 0, 0x000a000a); Application.DoEvents();
                    Console.WriteLine((hit ? "ok   " : "FAIL ") + "click: " + b.Text + " visible " + b.Visible);
                }
            Console.WriteLine(f.BuildReport());
            f.Close();
            try { Directory.Delete(dir, true); } catch { }
        }

        static void Live(string outFile)
        {
            var o = new StreamWriter(outFile) { AutoFlush = true };
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string dir = Path.Combine(Path.GetTempPath(), "lag-e-live-" + Guid.NewGuid().ToString("N"));
            var me = Process.GetCurrentProcess();
            var eng = new Engine(new Store(dir));
            eng.Start(true);
            o.WriteLine("etw problem: " + (eng.EtwProblem ?? "none"));
            // quiet first: only what the PC does by itself
            Thread.Sleep(20000);
            TimeSpan c0 = me.TotalProcessorTime; var sw = Stopwatch.StartNew();
            Thread.Sleep(90000);
            me.Refresh();
            o.WriteLine("quiet 90 s: cpu " + (100 * (me.TotalProcessorTime - c0).TotalMilliseconds / sw.ElapsedMilliseconds).ToString("0.00") + "% of one core, memory " + me.PrivateMemorySize64 / 1048576 + " MB private, " + me.WorkingSet64 / 1048576 + " MB working set");
            lock (eng.Gate) { o.WriteLine("router " + (eng.Router.EverAnswered ? "answers" : "silent") + ", first stop " + (eng.Isp.EverAnswered ? "answers" : "unknown") + ", lost-from-trace " + eng.EventsLost()); o.WriteLine("events in quiet: " + eng.Det.Events.Count); foreach (var e in eng.Det.Events) o.WriteLine("   " + e.Kind + " " + e.Text); }

            string exe = "curl (a download tool)";
            // Known download by a separate program, so the byte count is not ours.
            o.WriteLine("--- download 100 MB with curl"); Curl(o, eng, exe, "-s -o NUL -w \"%{size_download} %{http_code}\" \"https://speed.cloudflare.com/__down?bytes=100000000\"", true);
            Thread.Sleep(20000);
            // curl -T - with a file of zeros, deleted afterwards
            string up = Path.Combine(Path.GetTempPath(), "lag-e-upload.bin");
            using (var f = File.Create(up)) f.SetLength(50000000);
            o.WriteLine("--- upload 50 MB with curl"); Curl(o, eng, exe, "-s -o NUL -w \"%{size_upload} %{http_code}\" -X POST -H \"Content-Type: application/octet-stream\" --data-binary \"@" + up + "\" https://speed.cloudflare.com/__up", false);
            Thread.Sleep(20000);
            o.WriteLine("--- deliberate spike: 5 downloads at once (40 MB each)");
            int n0; lock (eng.Gate) n0 = eng.Det.Events.Count;
            var ps = Enumerable.Range(0, 5).Select(i => Start("-s -o NUL \"https://speed.cloudflare.com/__down?bytes=40000000\"")).ToList();
            me.Refresh(); c0 = me.TotalProcessorTime; sw.Restart();
            foreach (var p in ps) p.WaitForExit(120000);
            me.Refresh();
            o.WriteLine("took " + sw.ElapsedMilliseconds + " ms, our cpu then " + (100 * (me.TotalProcessorTime - c0).TotalMilliseconds / Math.Max(1, sw.ElapsedMilliseconds)).ToString("0.0") + "% of one core");
            Thread.Sleep(25000);
            File.Delete(up);
            lock (eng.Gate)
            {
                o.WriteLine("usual ping " + eng.Det.Base + ", fastest seen " + eng.Det.CapDown.ToString("0") + " / " + eng.Det.CapUp.ToString("0") + " Mbps, lost-from-trace " + eng.EventsLost());
                foreach (var e in eng.Det.Events) o.WriteLine("   " + e.Start.ToString("HH:mm:ss") + " " + e.Kind + " " + e.Cause + " [" + e.Program + "] " + e.Text);
                o.WriteLine("seconds around:"); foreach (var r in eng.Seconds.Skip(105)) o.WriteLine(r.T.ToString("HH:mm:ss") + " d " + r.Down.ToString("0.0") + " u " + r.Up.ToString("0.0") + " ping " + r.Ping + " router " + r.Router + " top " + (r.Top.Length > 0 ? r.Top[0].Key : ""));
            }
            eng.Dispose(); Directory.Delete(dir, true);
            o.WriteLine("DONE"); o.Close();
        }
        // One download of N bytes, counted.
        static void Down(string outFile, string bytes)
        {
            using (var o = new StreamWriter(outFile) { AutoFlush = true })
            {
                string dir = Path.Combine(Path.GetTempPath(), "lag-e-down-" + Guid.NewGuid().ToString("N"));
                var eng = new Engine(new Store(dir)); eng.Start(true);
                o.WriteLine("etw problem: " + (eng.EtwProblem ?? "none"));
                Thread.Sleep(8000);
                Curl(o, eng, "curl (a download tool)", "-s -o NUL -w \"%{size_download} %{http_code}\" \"https://speed.cloudflare.com/__down?bytes=" + bytes + "\"", true);
                eng.Dispose(); Directory.Delete(dir, true);
            }
        }
        static Process Start(string args) { return Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "curl.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); }
        static void Curl(StreamWriter o, Engine eng, string exe, string args, bool down)
        {
            DateTime t0 = DateTime.Now; var sw = Stopwatch.StartNew();
            var p = Start(args); string got = p.StandardOutput.ReadToEnd().Trim(); string[] gp = got.Split(' '); got = gp[0]; p.WaitForExit();
            long ms = sw.ElapsedMilliseconds; Thread.Sleep(4000);
            lock (eng.Gate)
            {
                long sum = eng.Seconds.Where(r => r.T >= t0).SelectMany(r => r.Top).Where(x => x.Key == exe).Sum(x => down ? x.Value.Down : x.Value.Up);
                double wire = eng.Seconds.Where(r => r.T >= t0).Sum(r => down ? r.Down : r.Up) * 125000;
                double real = 0; double.TryParse(got.Trim(), out real);
                o.WriteLine("http code " + (gp.Length > 1 ? gp[1] : "?") + "; everyone: " + string.Join(", ", Store.Sum(eng.Seconds.Where(r => r.T >= t0)).Take(5).Select(x => x.Key + " d " + x.Value.Down + " u " + x.Value.Up)));
                o.WriteLine("curl says " + got + " bytes in " + ms + " ms; Lag-E counted " + sum + " for it (" + (real > 0 ? (100 * sum / real - 100).ToString("+0.00;-0.00") : "?") + "%); whole adapter " + wire.ToString("0"));
            }
        }

        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length > 1 && a[0] == "live") { try { Live(a[1]); } catch (Exception x) { File.AppendAllText(a[1] + ".err", x.ToString()); } return 0; }
            if (a.Length > 2 && a[0] == "down") { try { Down(a[1], a[2]); } catch (Exception x) { File.AppendAllText(a[1] + ".err", x.ToString()); } return 0; }
            if (a.Length > 1 && a[0] == "shot") { Shot(a); return 0; }
            Logic();
            return fails;
        }
    }
}
