// Decides what is going on. Pure logic: feed it one Sample a second, read Headline and Events. No Windows calls, so it can be tested.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LagE
{
    public struct Use { public long Down, Up; }

    public sealed class Sample
    {
        public DateTime T;
        public long Down, Up;                  // whole adapter, bytes this second
        public int Router = -2, Isp = -2, A = -2, B = -2;   // ms, -1 no answer, -2 not asked
        public int Dns = -2, DnsSeq;           // last name lookup: ms, -1 no answer, -2 not asked; Seq = which lookup
        public int Cpu, Signal = -1;
        public bool Wifi, Vpn, Connected = true, Admin = true;
        public Dictionary<string, Use> Progs = new Dictionary<string, Use>();

        // The better of the two public servers: one slow server is that server's problem, not yours.
        public int Net { get { return A >= 0 && B >= 0 ? Math.Min(A, B) : A >= 0 ? A : B >= 0 ? B : A == -2 && B == -2 ? -2 : -1; } }
    }

    public enum Kind { Lag, Traffic, Mark }
    public enum Cause { None, Program, Pc, Home, Isp, Far, Cut, Dns }

    public sealed class NetEvent
    {
        public DateTime Start, End;
        public Kind Kind;
        public Cause Cause;
        public string Program = "", Text = "";
        public bool Open;
    }

    public sealed class Detector
    {
        public string Headline = "Getting to know your net...", Detail = "Give me about 15 seconds.";
        public int Level;               // 0 learning, 1 good, 2 busy but fine, 3 bad
        public readonly List<NetEvent> Events = new List<NetEvent>();
        public Action<NetEvent> Closed;
        public double CapDown = 10, CapUp = 2;      // Mbps: the fastest this connection has been seen to go
        public int Base = -1, RouterBase = -1;

        readonly List<Sample> ring = new List<Sample>();    // newest last, up to 10 minutes
        NetEvent lag, busy, dns;
        int dnsSeq, dnsBad, dnsWorst; bool dnsDead;
        string busyProg; bool busyUp; double busyPeak; int busyQuiet, busyWorstPing;
        int good, seen; DateTime lastClose = DateTime.MinValue; bool answered;
        bool[] slow = new bool[0];

        public static double Mbps(double bytesPerSecond) { return bytesPerSecond * 8 / 1e6; }
        public static string Rate(double mbps)
        {
            return mbps >= 10 ? mbps.ToString("0") + " Mbps" : mbps >= 0.1 ? mbps.ToString("0.0") + " Mbps" : (mbps * 1000).ToString("0") + " Kbps";
        }
        static string Clock(DateTime t) { return t.ToString("h:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture); }
        static string Span(double s) { int n = Math.Max(1, (int)Math.Round(s)); return n < 90 ? n + (n == 1 ? " second" : " seconds") : Math.Round(n / 60.0) + " minutes"; }

        static int Quarter(IEnumerable<int> v)
        {
            var l = v.Where(x => x >= 0).ToList();
            if (l.Count < 8) return -1;
            l.Sort();
            return l[l.Count / 4];
        }

        bool Slow(int ms) { return ms == -1 || ms >= 0 && Base >= 0 && ms > Math.Max(Base * 2.5, Base + 40); }
        bool RouterBad(Sample s) { return s.Router == -1 || s.Router >= 0 && RouterBase >= 0 && s.Router > Math.Max(RouterBase * 3, RouterBase + 15); }
        bool Bad(Sample s) { return !s.Connected || (answered && Slow(s.Net)); }

        public void Feed(Sample s)
        {
            if (ring.Count > 0 && Math.Abs((s.T - ring[ring.Count - 1].T).TotalSeconds) > 8)
            {   // the PC slept or the clock changed: what came before says nothing about now
                CloseLag(ring[ring.Count - 1].T); CloseBusy(ring[ring.Count - 1].T); CloseDns();
                ring.Clear(); seen = 0; good = 0; dnsBad = 0;
            }
            ring.Add(s); seen++;
            if (ring.Count > 600) ring.RemoveRange(0, ring.Count - 600);
            if (s.Net >= 0) answered = true;
            if (seen == 12 || seen % 10 == 0)
            {
                Base = Quarter(ring.Select(x => x.Net)); RouterBase = Quarter(ring.Select(x => x.Router));
            }
            if (ring.Count >= 5)
            {
                var five = Last(5);
                double d = Mbps(five.Average(x => x.Down)), u = Mbps(five.Average(x => x.Up));
                if (d > CapDown) CapDown = d;
                if (u > CapUp) CapUp = u;
            }
            if (seen < 12) { Level = 0; return; }
            WatchLag(s);
            WatchDns(s);
            WatchBusy(s);
            Say(s);
        }

        List<Sample> Last(int n) { return ring.GetRange(Math.Max(0, ring.Count - n), Math.Min(n, ring.Count)); }

        void WatchLag(Sample s)
        {
            bool bad = Bad(s);
            double score = Last(5).Sum(x => !Bad(x) ? 0 : x.Net == -1 || !x.Connected ? 1.5 : 1);
            var minute = Last(60).Where(x => x.T > lastClose).ToList();     // an old event must not start a second one
            int rough = minute.Count(Bad);
            // Both servers missing answers at different times = data really is getting lost on the way.
            int lossA = minute.Count(x => x.A == -1), lossB = minute.Count(x => x.B == -1);
            bool leaky = answered && lossA >= 3 && lossB >= 3 && lossA + lossB >= 8 && minute.Any(x => x.A >= 0) && minute.Any(x => x.B >= 0);
            bool dripping = Last(20).Count(x => x.A == -1 || x.B == -1) >= 3;
            bool patchy = minute.Count >= 30 && rough >= 6 || leaky;

            if (lag == null)
            {
                good = 0;
                if (score >= 3 || patchy)
                {
                    int back = score >= 3 ? 5 : 60;
                    var w = Last(back);
                    var first = w.FirstOrDefault(x => Bad(x) || x.A == -1 && x.B != -1 || x.B == -1 && x.A != -1) ?? s;
                    lag = new NetEvent { Start = first.T, End = s.T, Kind = Kind.Lag, Open = true };
                    Events.Add(lag);
                    Trim();
                }
            }
            else
            {
                good = bad ? 0 : good + 1;
                if (bad) lag.End = s.T;
                if (good >= 10 && (!patchy || good >= 20 && !dripping)) { CloseLag(lag.End); good = 0; return; }
            }
            if (lag != null) Judge(lag, true);
        }

        void CloseLag(DateTime end)
        {
            if (lag == null) return;
            lag.End = end < lag.Start ? lag.Start : end; lag.Open = false;
            Judge(lag, false);
            if (lag.Cause == Cause.Program)     // the lag line already tells that story
                for (int i = Events.Count - 1; i >= 0; i--)
                {
                    var e = Events[i];
                    if (e.Kind == Kind.Traffic && e.Program == lag.Program && e.Open && e.Start <= lag.End)
                    { Events.RemoveAt(i); if (e == busy) { busy = null; busyProg = null; } }
                }
            lastClose = ring.Count > 0 ? ring[ring.Count - 1].T : end;
            var done = lag; lag = null;
            Closed?.Invoke(done);
        }

        // Who was using the line in these seconds? Looks at the busier direction.
        struct Load { public string Prog; public bool Up; public double Mbps, Total, Before; public bool Heavy; public bool Unnamed; }

        Load FindLoad(List<Sample> during, List<Sample> before)
        {
            var r = new Load();
            if (during.Count == 0) return r;
            double d = Mbps(during.Average(x => x.Down)), u = Mbps(during.Average(x => x.Up));
            double bd = before.Count == 0 ? 0 : Mbps(before.Average(x => x.Down)), bu = before.Count == 0 ? 0 : Mbps(before.Average(x => x.Up));
            bool hd = d >= Math.Max(5, 0.35 * CapDown) && (d >= 1.5 * bd || d >= 0.8 * CapDown);
            bool hu = u >= Math.Max(1, 0.35 * CapUp) && (u >= 1.5 * bu || u >= 0.8 * CapUp);
            r.Up = hu && (!hd || u / CapUp >= d / CapDown);
            r.Heavy = hd || hu;
            r.Total = r.Up ? u : d; r.Before = r.Up ? bu : bd;
            var sum = new Dictionary<string, double>();
            foreach (var s in during)
                foreach (var p in s.Progs) { double v; sum.TryGetValue(p.Key, out v); sum[p.Key] = v + (r.Up ? p.Value.Up : p.Value.Down); }
            if (sum.Count > 0)
            {
                var top = sum.OrderByDescending(x => x.Value).First();
                r.Prog = top.Key; r.Mbps = Mbps(top.Value / during.Count);
            }
            double named = Mbps(sum.Values.Sum() / during.Count);
            r.Unnamed = named < 0.5 * r.Total;
            return r;
        }

        void Judge(NetEvent e, bool now)
        {
            var during = ring.Where(x => x.T >= e.Start.AddSeconds(-2) && x.T <= e.End).ToList();
            var before = ring.Where(x => x.T < e.Start.AddSeconds(-3) && x.T >= e.Start.AddSeconds(-33)).ToList();
            var bad = during.Where(Bad).ToList();
            int n = Math.Max(1, bad.Count);
            int worst = during.Max(x => (int?)x.Net) ?? -1, lost = during.Count(x => x.Net == -1);
            int lossA = during.Count(x => x.A == -1), lossB = during.Count(x => x.B == -1);
            bool routerBad = bad.Count(RouterBad) * 2 >= n && bad.Count > 0 && during.Any(x => x.Router != -2) && RouterBase >= 0;
            bool ispKnown = bad.Count(x => x.Isp != -2) * 2 >= n;
            bool ispBad = bad.Count(x => x.Isp == -1 || x.Isp >= 0 && x.Isp > Math.Max(Base * 2.5, Base + 40)) * 2 >= n;
            if (bad.Count * 5 < during.Count && lossA + lossB >= 8)
            {   // a leak, not a stall: ask which stop loses pings over the whole stretch
                routerBad = during.Count(x => x.Router == -1) * 20 >= during.Count;
                ispKnown = during.Any(x => x.Isp != -2);
                ispBad = during.Count(x => x.Isp == -1) * 20 >= during.Count;
            }
            bool cpu = bad.Count(x => x.Cpu >= 95) * 2 >= n && bad.Count > 0;
            bool wifi = during.Count > 0 && during[during.Count - 1].Wifi;
            var sig = (bad.Count > 0 ? bad : during).Where(x => x.Signal >= 0).Select(x => x.Signal).ToList();

            string what;
            bool allLost = lost * 10 >= bad.Count * 8 && lost >= 3 && bad.Count * 10 >= during.Count * 6;
            // In a blackout only count what still flowed during it: a download the blackout cut off is not the cause.
            var load = FindLoad(allLost ? bad : during, before);
            string sure = allLost ? " That is probably why." : " That is most likely why.";
            if (bad.Count(x => !x.Connected) * 2 >= n && bad.Count > 0) what = "this PC had no network";
            else if (allLost) what = "nothing got through to the internet";
            else if (lost > 0 && worst <= Math.Max(Base, 0) + 40) what = "some data got lost (" + lost + " of " + during.Count + " seconds)";
            else if (bad.Count * 5 < during.Count && lossA + lossB >= 8) what = "some data got lost (about " + Math.Max(1, (int)Math.Round(50.0 * (lossA + lossB) / during.Count)) + "% of pings)";
            else what = (Base >= 0 ? "ping went from " + Base + " to " + worst : "ping hit " + worst) + (lost > 0 ? " and some data got lost" : "");

            string why;
            e.Program = "";
            if (bad.Count(x => !x.Connected) * 2 >= n && bad.Count > 0)
            { e.Cause = Cause.Cut; why = wifi ? "The Wi-Fi dropped or was turned off." : "The cable or Wi-Fi was off, or the router restarted."; }
            else if (load.Heavy && load.Unnamed)
            { e.Cause = Cause.Program; e.Program = "Something Windows can't name"; why = "Something on this PC that Windows can't name (a virtual machine or Docker, probably) was " + (load.Up ? "uploading" : "downloading") + " at " + Rate(load.Total) + "." + sure; }
            else if (load.Heavy && load.Prog != null)
            {
                e.Cause = Cause.Program; e.Program = load.Prog;
                string verb = load.Up ? "uploading" : "downloading";
                why = load.Mbps >= 0.5 * load.Total
                    ? load.Prog + " was " + verb + " at " + Rate(load.Mbps) + "." + sure
                    : "Several programs were " + verb + " at once (" + Rate(load.Total) + " together, most from " + load.Prog + ")." + sure;
                if (routerBad && wifi) why += " It probably filled up your Wi-Fi.";
            }
            else if (routerBad && cpu) { e.Cause = Cause.Pc; why = "This PC was flat out (processor at 95% or more), so it's probably the PC, not the net."; }
            else if (routerBad)
            {
                e.Cause = Cause.Home;
                why = wifi ? "The trouble is between this PC and your router, so probably Wi-Fi" + (sig.Count > 0 ? " (signal " + (int)sig.Average() + "%)" : "") + "."
                           : "The trouble is between this PC and your router: probably the router itself, the cable, or a very busy home network.";
            }
            else if (ispKnown && !ispBad && bad.Count > 0) { e.Cause = Cause.Far; why = "Your home and your internet company's first stop looked fine. Probably trouble farther out on the internet."; }
            else if (bad.Count == 0 || RouterBase < 0)
            { e.Cause = Cause.Isp; why = "Nothing heavy on this PC. Probably your internet company, your router, or another device at home. I can't see which."; }
            else { e.Cause = Cause.Isp; why = "Your router answered fine and nothing heavy ran on this PC. Probably your internet company, or another device at home (phone, TV, console) filling the line. I can't see other devices."; }

            string whatC = char.ToUpperInvariant(what[0]) + what.Substring(1);
            bool onOff = bad.Count * 2 < during.Count && during.Count > 20;
            e.Text = whatC + (onOff ? " on and off for " : " for ") + Span((e.End - e.Start).TotalSeconds + 1) + ". " + why;
        }

        // Pings are fine but names can't be looked up: web pages won't open, though the line itself works.
        void WatchDns(Sample s)
        {
            bool fresh = s.DnsSeq != dnsSeq && s.Dns != -2;
            dnsSeq = s.DnsSeq;
            // When the whole net is bad, lookups fail too. That's the other event's story.
            bool netBad = !answered || lag != null || Last(20).Any(Bad) || Last(60).Count(x => x.Net >= 0) < Math.Min(10, ring.Count);
            if (netBad) { dnsBad = 0; CloseDns(); return; }
            if (!fresh) return;
            bool bad = s.Dns == -1 || s.Dns > 1500;
            dnsBad = bad ? dnsBad + 1 : 0;
            if (bad && dns != null) dns.End = s.T;
            if (!bad) { CloseDns(); return; }
            if (dns == null)
            {
                if (dnsBad < 2) return;
                dns = new NetEvent { Start = s.T, End = s.T, Kind = Kind.Lag, Cause = Cause.Dns, Open = true };
                dnsWorst = 0; dnsDead = false;
                Events.Add(dns); Trim();
            }
            if (s.Dns == -1) dnsDead = true;
            dnsWorst = Math.Max(dnsWorst, s.Dns);
            DnsText();
        }

        void DnsText()
        {
            dns.Text = (dnsDead ? "Website names couldn't be looked up (DNS)" : "Looking up website names (DNS) took up to " + (dnsWorst / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " seconds")
                + " for " + Span((dns.End - dns.Start).TotalSeconds + 1) + ", but your line answered pings. Pages may not open while a running game still works. Probably your router or internet company's lookup service. Restarting the router often helps.";
        }

        void CloseDns()
        {
            if (dns == null) return;
            DnsText(); dns.Open = false;
            var done = dns; dns = null;
            Closed?.Invoke(done);
        }

        // A program suddenly using a lot, whether or not it hurt.
        void WatchBusy(Sample s)
        {
            var five = Last(5);
            if (busy == null)
            {
                if (ring.Count < 15) return;
                var before = ring.GetRange(Math.Max(0, ring.Count - 65), Math.Min(60, ring.Count - 5));
                string best = null; double bestScore = 0, rate = 0; bool up = false;
                foreach (string p in five.SelectMany(x => x.Progs.Keys).Distinct())
                    for (int k = 0; k < 2; k++)
                    {
                        bool ku = k == 1; Use z;
                        double now = Mbps(five.Average(x => x.Progs.TryGetValue(p, out z) ? (ku ? z.Up : z.Down) : 0));
                        double min = ku ? 2 : 5;
                        if (now < min || five.Count(x => x.Progs.TryGetValue(p, out z) && Mbps(ku ? z.Up : z.Down) >= min * 0.5) < 4) continue;
                        double was = Mbps(before.Average(x => x.Progs.TryGetValue(p, out z) ? (ku ? z.Up : z.Down) : 0));
                        if (now < 3 * was) continue;
                        if (now / min > bestScore) { bestScore = now / min; best = p; up = ku; rate = now; }
                    }
                if (best == null) return;
                busy = new NetEvent { Start = five[0].T, End = s.T, Kind = Kind.Traffic, Cause = Cause.Program, Program = best, Open = true };
                busyProg = best; busyUp = up; busyPeak = rate; busyQuiet = 0; busyWorstPing = five.Max(x => x.Net);
                Events.Add(busy); Trim();
            }
            Use v; s.Progs.TryGetValue(busyProg, out v);
            double cur = Mbps(busyUp ? v.Up : v.Down);
            double avg = Mbps(five.Average(x => { Use q; x.Progs.TryGetValue(busyProg, out q); return busyUp ? q.Up : q.Down; }));
            if (avg > busyPeak) busyPeak = avg;
            busyWorstPing = Math.Max(busyWorstPing, s.Net);
            if (cur >= Math.Max(busyUp ? 0.8 : 2, 0.2 * busyPeak)) { busyQuiet = 0; busy.End = s.T; } else busyQuiet++;
            BusyText();
            if (busyQuiet >= 10) CloseBusy(busy.End);
        }

        void BusyText()
        {
            if (busy == null) return;
            string ping = !answered || Base < 0 ? "" : busyWorstPing > Math.Max(Base * 2.5, Base + 40) ? " Ping went up to " + busyWorstPing + " at worst." : " Ping stayed fine.";
            busy.Text = busyProg + " " + (busyUp ? "uploaded" : "downloaded") + " at up to " + Rate(busyPeak) + " for " + Span((busy.End - busy.Start).TotalSeconds + 1) + "." + ping;
        }

        void CloseBusy(DateTime end)
        {
            if (busy == null) return;
            busy.End = end; busy.Open = false; BusyText();
            var done = busy; busy = null; busyProg = null;
            // Already told by a lag line about the same program?
            if (Events.Any(e => e.Kind == Kind.Lag && e.Cause == Cause.Program && e.Program == done.Program && e.Start <= done.End && e.End >= done.Start)) { Events.Remove(done); return; }
            Closed?.Invoke(done);
        }

        void Trim() { if (Events.Count > 3000) Events.RemoveRange(0, 500); }

        public NetEvent Mark(DateTime t)
        {
            var w = ring.Where(x => x.T >= t.AddSeconds(-20)).ToList();
            var e = new NetEvent { Start = t, End = t, Kind = Kind.Mark, Text = "You marked lag, but I had only just started." };
            if (w.Count >= 5)
            {
                int worst = w.Max(x => x.Net), lost = w.Count(x => x.Net == -1), slowN = w.Count(Bad);
                var load = FindLoad(w, new List<Sample>());
                string top = load.Prog == null ? "" : " Busiest program: " + load.Prog + " (" + Rate(load.Mbps) + (load.Up ? " up)." : " down).");
                if (lag != null) { Judge(lag, true); e.Text = "You marked lag. I saw it too: " + lag.Text; e.Cause = lag.Cause; e.Program = lag.Program; }
                else if (dns != null) { e.Text = "You marked lag. I saw it too: " + dns.Text; e.Cause = Cause.Dns; }
                else if (!answered) e.Text = "You marked lag. Pings are blocked here, so I can't tell whether the net was slow." + top;
                else if (slowN > 0) e.Text = "You marked lag. Ping was bad in " + slowN + " of the last " + w.Count + " seconds (worst " + worst + (lost > 0 ? ", " + lost + " lost" : "") + ")." + top;
                else e.Text = "You marked lag, but your net looked fine (ping " + w.Where(x => x.Net >= 0).Min(x => x.Net) + " to " + worst + ", nothing lost). Probably the game's server or the PC itself." + (w.Average(x => x.Cpu) >= 90 ? " The processor was almost flat out." : "") + top;
            }
            Events.Add(e); Trim();
            Closed?.Invoke(e);
            return e;
        }

        public void Finish() { if (ring.Count == 0) return; CloseDns(); CloseLag(lag == null ? DateTime.Now : lag.End); CloseBusy(busy == null ? DateTime.Now : busy.End); }

        void Say(Sample s)
        {
            if (lag != null)
            {
                Level = 3;
                switch (lag.Cause)
                {
                    case Cause.Program: Headline = lag.Program + (good > 2 ? " just slowed your net down" : " is slowing your net down"); break;
                    case Cause.Pc: Headline = "It's probably this PC"; break;
                    case Cause.Home: Headline = s.Wifi ? "It's probably your Wi-Fi" : "It's probably your router or home network"; break;
                    case Cause.Far: Headline = "Trouble far away, not at your home"; break;
                    case Cause.Cut: Headline = "This PC lost its network"; break;
                    default: Headline = "Probably your internet company, or another device at home"; break;
                }
                Detail = lag.Text;
                return;
            }
            if (!s.Connected) { Level = 3; Headline = "No network"; Detail = "This PC isn't connected to anything right now."; return; }
            if (!answered) { Level = 0; Headline = "No ping answers here"; Detail = "I can still show who uses the net, but I can't tell you when it gets slow."; return; }
            if (dns != null) { Level = 3; Headline = dnsDead ? "Website names can't be looked up" : "Website names are slow to look up"; Detail = dns.Text; return; }
            if (busy != null)
            {
                Level = 2;
                Headline = busyProg + " is " + (busyUp ? "uploading" : "downloading") + " a lot";
                Detail = Rate(Mbps(busyUp ? s.Up : s.Down)) + " right now. Your ping is still fine" + (s.Net >= 0 ? " (" + s.Net + " ms)." : ".");
                return;
            }
            Level = 1;
            Headline = "Your net is fine";
            string top = "";
            if (s.Progs.Count > 0)
            {
                var five = Last(5); var sum = new Dictionary<string, long>();
                foreach (var x in five) foreach (var p in x.Progs) { long q; sum.TryGetValue(p.Key, out q); sum[p.Key] = q + p.Value.Down + p.Value.Up; }
                var b = sum.OrderByDescending(x => x.Value).First();
                top = " Busiest: " + b.Key + " (" + Rate(Mbps(b.Value / (double)five.Count)) + ").";
            }
            Detail = (Base >= 0 ? "Ping is " + (s.Net >= 0 ? s.Net : Base) + " ms, the usual is " + Base + "." : "") + top;
        }
    }
}
