// Ties it together: one tick a second.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;

namespace LagE
{
    public sealed class Engine : IDisposable
    {
        public readonly Detector Det = new Detector();
        public readonly Store Store;
        public readonly Link Link = new Link();
        public readonly List<Row> Seconds = new List<Row>();      // last hour
        public readonly object Gate = new object();
        public Sample Now = new Sample { Connected = false };
        public int Jitter = -1;
        public string EtwProblem;
        public Action Ticked;

        public readonly Pinger Router = new Pinger(), Isp = new Pinger(), A = new Pinger { Host = "1.1.1.1" }, B = new Pinger { Host = "8.8.8.8" };
        public readonly List<GameRegion> GameRegions = Games.Make(false);     // Bard: always while open, NA only (2026-12-14)
        readonly Counter count = new Counter();
        readonly DnsCheck dns = new DnsCheck();
        readonly Dictionary<string, Use> acc = new Dictionary<string, Use>();
        readonly List<Row> minute = new List<Row>();
        Thread thread; volatile bool stop;
        int n;

        public Engine(Store store)
        {
            Store = store;
            foreach (var e in store.Old) Det.Events.Add(e);
            Det.Closed = e => Store.Add(e);
            double v; string s; var set = store.Settings();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (set.TryGetValue("capDown", out s) && double.TryParse(s, System.Globalization.NumberStyles.Float, inv, out v)) Det.CapDown = Math.Max(10, v);
            if (set.TryGetValue("capUp", out s) && double.TryParse(s, System.Globalization.NumberStyles.Float, inv, out v)) Det.CapUp = Math.Max(2, v);
        }

        // direct = this process is already admin (tests). False = the person said No.
        public bool Start(bool direct = false)
        {
            count.OnUse = (name, d, u) => { lock (acc) { Use v; acc.TryGetValue(name, out v); v.Down += d; v.Up += u; acc[name] = v; } };
            count.OnProblem = p => EtwProblem = p;
            if (direct) count.StartDirect(); else if (!count.StartHelper()) return false;
            dns.Start();
            thread = new Thread(Loop) { IsBackground = true, Name = "engine" };
            thread.Start();
            return true;
        }

        public int EventsLost() { return count.EventsLost(); }

        void Loop()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long next = 0;
            while (!stop)
            {
                try { Tick(); } catch { }
                next += 1000;
                long wait = next - clock.ElapsedMilliseconds;
                if (wait < -3000) { next = clock.ElapsedMilliseconds; wait = 0; }
                if (wait > 0) Thread.Sleep((int)wait);
            }
        }

        void Tick()
        {
            if (n % 10 == 0) { Link.Refresh(); Router.Retarget(Link.Router); }
            Isp.Retarget(Link.IspHop);
            var s = new Sample { T = DateTime.Now, Router = Router.Rtt, Isp = Isp.Rtt, A = A.Rtt, B = B.Rtt, Cpu = Link.Cpu(), Wifi = Link.Wifi, Vpn = Link.Vpn, Signal = Link.WifiSignal, Connected = Link.Connected };
            if (!Link.Connected && n % 10 != 0) { Link.Refresh(); s.Connected = Link.Connected; }
            s.DnsSeq = dns.Seq; s.Dns = dns.Ms;
            Router.Tick(); Isp.Tick(); A.Tick(); B.Tick();
            foreach (var gr in GameRegions) { if (gr.Ping.Host == null) gr.Ping.Retarget(gr.Host); else if (gr.Ping.Rtt != -2) gr.Add(gr.Ping.Rtt); gr.Ping.Tick(); }
            // A router or first stop that never answers pings is set up that way. It isn't broken.
            if (!Router.EverAnswered) s.Router = -2;
            if (!Isp.EverAnswered) s.Isp = -2;
            lock (acc) { foreach (var g in acc) s.Progs[g.Key] = g.Value; acc.Clear(); }
            Link.Bytes(out s.Down, out s.Up);
            lock (Gate)
            {
                Det.Feed(s);
                Now = s;
                var r = new Row { T = s.T, Down = (float)Detector.Mbps(s.Down), Up = (float)Detector.Mbps(s.Up), Ping = s.Net, Worst = s.Net, Lost = s.Net == -1 ? 1 : 0, Router = s.Router };
                r.PeakDown = r.Down; r.PeakUp = r.Up;
                r.Top = s.Progs.OrderByDescending(x => x.Value.Down + x.Value.Up).Take(12).ToArray();
                Seconds.Add(r);
                if (Seconds.Count > 3600) Seconds.RemoveRange(0, Seconds.Count - 3600);
                var pings = Seconds.Skip(Math.Max(0, Seconds.Count - 30)).Where(x => x.Ping >= 0).Select(x => x.Ping).ToList();
                if (pings.Count >= 5) { double sum = 0; for (int i = 1; i < pings.Count; i++) sum += Math.Abs(pings[i] - pings[i - 1]); Jitter = (int)Math.Round(sum / (pings.Count - 1)); } else Jitter = -1;
                if (minute.Count > 0 && (minute[0].T.Minute != r.T.Minute || (r.T - minute[0].T).TotalSeconds > 60)) FlushMinute();
                minute.Add(r);
            }
            n++;
            Ticked?.Invoke();
        }

        void FlushMinute() { if (minute.Count == 0) return; Store.Add(Store.Minute(minute)); minute.Clear(); }

        public NetEvent Mark() { lock (Gate) return Det.Mark(DateTime.Now); }

        public void Dispose()
        {
            stop = true; dns.Stop();
            if (thread != null) thread.Join(2500);
            count.Stop();
            lock (Gate)
            {
                Det.Finish(); FlushMinute();
                var set = Store.Settings();
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                set["capDown"] = Det.CapDown.ToString("0.0", inv); set["capUp"] = Det.CapUp.ToString("0.0", inv);
                Store.Save(set);
            }
        }
    }
}
