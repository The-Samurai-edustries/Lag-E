// The connection itself: which adapter is really used, total bytes, pings, Wi-Fi signal, CPU.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LagE
{
    // Pings one place once a second. Rtt: milliseconds, -1 = no answer, -2 = nothing sent yet.
    public sealed class Pinger
    {
        public string Host;
        public int Rtt = -2;
        public bool EverAnswered;
        readonly Ping ping = new Ping();
        static readonly byte[] Payload = new byte[32];
        int busy;

        public async void Tick()
        {
            string h = Host;
            if (h == null) { Rtt = -2; return; }
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            int r = -1;
            try
            {
                var a = await ping.SendPingAsync(h, 950, Payload).ConfigureAwait(false);
                if (a.Status == IPStatus.Success) { r = (int)a.RoundtripTime; EverAnswered = true; }
            }
            catch { }
            if (h == Host) Rtt = r;
            busy = 0;
        }

        public void Retarget(string host) { if (host == Host) return; Host = host; Rtt = -2; EverAnswered = false; }
    }

    public sealed class Link
    {
        public string Router, IspHop;
        public bool Wifi, Vpn, Connected;
        public int WifiSignal = -1;     // percent, -1 unknown
        public int WifiMbps = -1;
        public long LinkMbps;
        NetworkInterface nic;
        string nicId;
        long lastRx = -1, lastTx = -1;
        bool tracing;

        [DllImport("iphlpapi")] static extern int GetBestInterface(uint dest, out uint index);

        // Windows can have many adapters (VPNs, virtual machines). Ask it which one it would use for the internet.
        public void Refresh()
        {
            uint index;
            NetworkInterface best = null;
            string router = null;
            try
            {
                if (GetBestInterface(0x01010101, out index) == 0)
                    foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (n.OperationalStatus != OperationalStatus.Up) continue;
                        IPInterfaceProperties p;
                        try { p = n.GetIPProperties(); if (p.GetIPv4Properties() == null || p.GetIPv4Properties().Index != index) continue; }
                        catch { continue; }
                        best = n;
                        var g = p.GatewayAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && !x.Address.Equals(IPAddress.Any));
                        router = g == null ? null : g.Address.ToString();
                        break;
                    }
            }
            catch { }
            Connected = best != null && best.NetworkInterfaceType != NetworkInterfaceType.Loopback;
            string id = best == null ? null : best.Id;
            if (id != nicId || router != Router) { nicId = id; lastRx = -1; IspHop = null; if (router != null) FindIsp(router); }
            nic = best; Router = router;
            Wifi = best != null && best.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            string d = best == null ? "" : best.Description.ToLowerInvariant();
            Vpn = best != null && (best.NetworkInterfaceType == NetworkInterfaceType.Ppp || best.NetworkInterfaceType == NetworkInterfaceType.Tunnel
                || d.Contains("vpn") || d.Contains("wireguard") || d.Contains("tap-") || d.Contains("tunnel") || d.Contains("wintun") || d.Contains("tailscale"));
            try { LinkMbps = best == null ? 0 : best.Speed / 1000000; } catch { LinkMbps = 0; }
            if (Wifi) ReadWifi(); else { WifiSignal = -1; WifiMbps = -1; }
        }

        // Bytes since the last call. False when it can't say (first call, adapter changed).
        public bool Bytes(out long down, out long up)
        {
            down = up = 0;
            var n = nic;
            if (n == null) return false;
            try
            {
                var s = n.GetIPStatistics();
                long rx = s.BytesReceived, tx = s.BytesSent;
                bool ok = lastRx >= 0 && rx >= lastRx && tx >= lastTx;
                if (ok) { down = rx - lastRx; up = tx - lastTx; }
                lastRx = rx; lastTx = tx;
                return ok;
            }
            catch { lastRx = -1; return false; }
        }

        // The first stop after the router that has a non-home address and answers a direct ping.
        async void FindIsp(string router)
        {
            if (tracing) return;
            tracing = true;
            try
            {
                for (int ttl = 2; ttl <= 6; ttl++)
                {
                    IPAddress a = null;
                    for (int k = 0; k < 2 && a == null; k++)
                        using (var p = new Ping())
                        {
                            var r = await p.SendPingAsync("8.8.8.8", 1000, new byte[32], new PingOptions(ttl, true)).ConfigureAwait(false);
                            if (r.Status == IPStatus.Success) return;
                            if (r.Status == IPStatus.TtlExpired || r.Status == IPStatus.TimeExceeded) a = r.Address;
                        }
                    if (a == null) continue;
                    byte[] b = a.GetAddressBytes();
                    if (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32) continue;
                    int good = 0;
                    using (var p = new Ping())
                        for (int k = 0; k < 4; k++)
                        {
                            var r = await p.SendPingAsync(a, 1000).ConfigureAwait(false);
                            if (r.Status == IPStatus.Success) good++;
                        }
                    if (good >= 3 && router == Router) { IspHop = a.ToString(); return; }
                }
            }
            catch { }
            finally { tracing = false; }
        }

        // ---- Wi-Fi. Network names are never read out of the structure. ----
        IntPtr wlan = IntPtr.Zero;
        [DllImport("wlanapi")] static extern int WlanOpenHandle(int ver, IntPtr r, out int neg, out IntPtr h);
        [DllImport("wlanapi")] static extern int WlanQueryInterface(IntPtr h, ref Guid id, int op, IntPtr r, out int size, out IntPtr data, IntPtr type);
        [DllImport("wlanapi")] static extern void WlanFreeMemory(IntPtr p);

        void ReadWifi()
        {
            WifiSignal = -1; WifiMbps = -1;
            try
            {
                int neg, size; IntPtr data;
                if (wlan == IntPtr.Zero && WlanOpenHandle(2, IntPtr.Zero, out neg, out wlan) != 0) { wlan = IntPtr.Zero; return; }
                Guid g = new Guid(nicId);
                if (WlanQueryInterface(wlan, ref g, 7, IntPtr.Zero, out size, out data, IntPtr.Zero) == 0)
                {
                    if (size >= 588) { WifiSignal = Marshal.ReadInt32(data, 576); WifiMbps = Marshal.ReadInt32(data, 580) / 1000; }
                    WlanFreeMemory(data);
                }
                // Newer Windows 11 hides the above unless location is on; the plain strength may still work.
                else if (WlanQueryInterface(wlan, ref g, 0x10000102, IntPtr.Zero, out size, out data, IntPtr.Zero) == 0)
                {
                    int dbm = Marshal.ReadInt32(data, 0);
                    WlanFreeMemory(data);
                    if (dbm < 0) WifiSignal = Math.Max(0, Math.Min(100, 2 * (dbm + 100)));
                }
            }
            catch { }
        }

        // ---- CPU ----
        [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        static long ci, ct;
        public static int Cpu()
        {
            long i, k, u;
            if (!GetSystemTimes(out i, out k, out u)) return 0;
            long t = k + u, di = i - ci, dt = t - ct;
            bool first = ct == 0;
            ci = i; ct = t;
            return first || dt <= 0 ? 0 : (int)(100 - 100 * di / dt);
        }
    }
}
