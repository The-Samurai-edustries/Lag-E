// Turns a process id into a name a person knows ("Steam", "Windows Update", "Google Chrome").
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LagE
{
    public static class Names
    {
        public const string Closed = "A program that already closed";
        public const string Windows = "Windows itself (file sharing, drivers)";

        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"steam","Steam"},{"steamwebhelper","Steam"},{"steamservice","Steam"},
            {"EpicGamesLauncher","Epic Games Launcher"},{"EpicWebHelper","Epic Games Launcher"},{"EpicOnlineServicesUserHelper","Epic Games Launcher"},
            {"EpicOnlineServices","Epic Games Launcher"},{"EpicOnlineServicesHost","Epic Games Launcher"},
            {"FortniteClient-Win64-Shipping","Fortnite"},{"FortniteLauncher","Fortnite"},
            {"chrome","Google Chrome"},{"msedge","Microsoft Edge"},{"msedgewebview2","Microsoft Edge (inside another app)"},{"firefox","Firefox"},{"opera","Opera"},{"brave","Brave"},
            {"Discord","Discord"},{"DiscordPTB","Discord"},{"DiscordCanary","Discord"},{"OneDrive","OneDrive"},{"FileCoAuth","OneDrive"},
            {"Dropbox","Dropbox"},{"GoogleDriveFS","Google Drive"},{"Spotify","Spotify"},{"MsMpEng","Windows security scanner"},{"MpDefenderCoreService","Windows security scanner"},
            {"Battle.net","Battle.net"},{"Agent","Battle.net"},{"EADesktop","EA app"},{"EABackgroundService","EA app"},{"upc","Ubisoft Connect"},{"UbisoftConnect","Ubisoft Connect"},
            {"GalaxyClient","GOG Galaxy"},{"RiotClientServices","Riot Client"},{"obs64","OBS"},{"parsecd","Parsec"},{"pservice","Parsec"},
            {"qbittorrent","qBittorrent"},{"uTorrent","uTorrent"},{"Transmission-qt","Transmission"},
            {"pol","Final Fantasy XI"},{"xiloader","Final Fantasy XI"},{"ffxiv_dx11","Final Fantasy XIV"},{"XIVLauncher","Final Fantasy XIV launcher"},
            {"SearchApp","Windows search"},{"SearchHost","Windows search"},{"backgroundTaskHost","Windows background apps"},{"explorer","File Explorer"},
            {"WinStore.App","Microsoft Store"},{"lsass","Windows sign-in"},{"spoolsv","Windows printing"},{"TiWorker","Windows Update"},{"MoUsoCoreWorker","Windows Update"},{"usocoreworker","Windows Update"},
            {"wuauclt","Windows Update"},{"wuaucltcore","Windows Update"},{"vmwp","A virtual machine"},{"vmmem","Docker / Linux on Windows"},{"vmmemWSL","Docker / Linux on Windows"},
            {"com.docker.backend","Docker"},{"Docker Desktop","Docker"},{"vpnkit","Docker"},{"RvControlSvc","Radmin VPN"},{"RvRvpnGui","Radmin VPN"},
            {"nvcontainer","NVIDIA app"},{"NVIDIA Share","NVIDIA app"},{"NVIDIA Overlay","NVIDIA app"},{"curl","curl (a download tool)"},
        };

        static readonly Dictionary<string, string> Services = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"wuauserv","Windows Update"},{"UsoSvc","Windows Update"},{"DoSvc","Windows Update (Delivery Optimization)"},{"WaaSMedicSvc","Windows Update"},
            {"BITS","Windows background downloads (often updates)"},{"Dnscache","Windows name lookups (DNS)"},{"InstallService","Microsoft Store"},{"ClipSVC","Microsoft Store"},
            {"DiagTrack","Windows usage data to Microsoft"},{"CryptSvc","Windows certificate checks"},{"WpnService","Windows notifications"},{"W32Time","Windows clock sync"},
            {"SSDPSRV","Windows device finder"},{"FDResPub","Windows device finder"},{"LanmanServer","File sharing"},{"LanmanWorkstation","File sharing"},
            {"NlaSvc","Windows internet check"},{"netprofm","Windows internet check"},{"iphlpsvc","Windows IPv6 helper"},{"Dhcp","Windows network address"},{"TermService","Remote Desktop"},
            {"OneSyncSvc","Windows mail and calendar sync"},{"wlidsvc","Microsoft account sign-in"},{"TokenBroker","Microsoft account sign-in"},{"SharedAccess","Windows connection sharing"},
            {"lfsvc","Windows location"},{"RasMan","Windows VPN"},{"IKEEXT","Windows VPN"},
        };

        class Entry { public string Name; public int Expires; }
        static readonly Dictionary<int, Entry> cache = new Dictionary<int, Entry>();
        static readonly Dictionary<string, string> described = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<int, List<string>> byPid = new Dictionary<int, List<string>>();
        static int servicesAt = Environment.TickCount - 600000;

        static readonly Dictionary<int, string> started = new Dictionary<int, string>();

        // Windows told us this program just started. Process ids get reused, so drop the old name.
        public static void Started(int pid, string exe)
        {
            if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = exe.Substring(0, exe.Length - 4);
            lock (cache) { if (started.Count > 4000) started.Clear(); started[pid] = exe; cache.Remove(pid); }
        }

        public static string Of(int pid)
        {
            lock (cache)
            {
                Entry e; int now = Environment.TickCount;
                if (cache.TryGetValue(pid, out e) && now - e.Expires < 0) return e.Name;
                string n = Find(pid);
                string hint, kn;
                if (n == null && e == null && started.TryGetValue(pid, out hint)) n = Known.TryGetValue(hint, out kn) ? kn : hint;
                if (n == null) n = e != null ? e.Name : Closed;
                if (cache.Count > 800) cache.Clear();
                // Process ids get reused, so look again now and then.
                cache[pid] = new Entry { Name = n, Expires = now + (n == Closed ? 5000 : 30000) };
                return n;
            }
        }

        static string Find(int pid)
        {
            if (pid == 4) return Windows;
            if (pid <= 0) return null;
            string path = PathOf(pid);
            string exe = path != null ? Path.GetFileNameWithoutExtension(path) : null;
            if (exe == null) { try { using (var p = Process.GetProcessById(pid)) exe = p.ProcessName; } catch { return null; } }
            if (string.Equals(exe, "svchost", StringComparison.OrdinalIgnoreCase)) return Service(pid);
            string s;
            if (Known.TryGetValue(exe, out s)) return s;
            if (path == null) return exe;
            if (described.TryGetValue(path, out s)) return s;
            s = exe;
            try
            {
                var v = FileVersionInfo.GetVersionInfo(path);
                string d = (v.FileDescription ?? "").Trim(), p = (v.ProductName ?? "").Trim();
                string pick = d.Length >= 3 && d.Length <= 40 ? d : p.Length >= 3 && p.Length <= 40 ? p : null;
                if (pick != null) s = pick;
                if (pick != null && pick.IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0 && exe.Length <= 20) s = pick + " (" + exe + ")";
            }
            catch { }
            if (described.Count > 2000) described.Clear();
            described[path] = s;
            return s;
        }

        static string Service(int pid)
        {
            List<string> l;
            if (!byPid.TryGetValue(pid, out l) && Environment.TickCount - servicesAt > 5000) LoadServices();
            if (!byPid.TryGetValue(pid, out l) || l.Count == 0) return "A Windows service";
            foreach (string x in l)      // "BITS", or "Display name|shortname"
            {
                string s, key = x.Substring(x.IndexOf('|') + 1);
                int u = key.IndexOf('_');           // per-user services look like OneSyncSvc_1a2b3
                if (u > 0) key = key.Substring(0, u);
                if (Services.TryGetValue(key, out s)) return s;
            }
            string first = l[0].Substring(0, l[0].IndexOf('|'));
            int us = first.LastIndexOf('_');
            if (us > 0) first = first.Substring(0, us);
            return "Windows: " + first + (l.Count > 1 ? " and " + (l.Count - 1) + " more" : "");
        }

        static void LoadServices()
        {
            servicesAt = Environment.TickCount;
            var map = new Dictionary<int, List<string>>();
            IntPtr scm = OpenSCManager(null, null, 4);
            if (scm == IntPtr.Zero) return;
            try
            {
                int need, count, resume = 0;
                EnumServicesStatusEx(scm, 0, 0x30 | 0xC0, 1, IntPtr.Zero, 0, out need, out count, ref resume, null);
                if (need <= 0) return;
                int size = need + 8192;
                IntPtr buf = Marshal.AllocHGlobal(size);
                resume = 0;
                if (EnumServicesStatusEx(scm, 0, 0x30 | 0xC0, 1, buf, size, out need, out count, ref resume, null))
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr e = buf + i * 56;        // ENUM_SERVICE_STATUS_PROCESSW on x64
                        int pid = Marshal.ReadInt32(e, 16 + 28);
                        if (pid == 0) continue;
                        List<string> l;
                        if (!map.TryGetValue(pid, out l)) map[pid] = l = new List<string>();
                        l.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, 8)) + "|" + Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, 0)));
                    }
                Marshal.FreeHGlobal(buf);
                byPid = map;
            }
            finally { CloseServiceHandle(scm); }
        }

        static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        [DllImport("kernel32")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManager(string m, string db, int access);
        [DllImport("advapi32")] static extern bool CloseServiceHandle(IntPtr h);
        [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern bool EnumServicesStatusEx(IntPtr scm, int level, int type, int state, IntPtr buf, int size, out int need, out int count, ref int resume, string group);
    }
}
