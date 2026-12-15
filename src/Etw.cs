// Reads Windows' own network counters as they happen (ETW, provider Microsoft-Windows-Kernel-Network).
// Each event says: which process id, how many bytes, sent or received. Never the contents.
// Needs admin (or the Performance Log Users group). x64 only: structures are read at fixed offsets.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace LagE
{
    public sealed class EtwNet : IDisposable
    {
        // pid, bytes, received?, local network only?
        public Action<int, int, bool, bool> OnBytes;
        public Action<int> OnRetransmit;
        public Action<int, string> OnProcess;      // a program started: pid, exe name
        public int LastError;
        public long Events;

        const string Session = "E-Dustries Lag-E";
        static readonly Guid Provider = new Guid("7DD42A49-5329-4832-8DFD-43D979153A88");

        static readonly Guid ProcProvider = new Guid("22FB2CD6-0E7B-422B-A0C7-2FAD1FD0E716");

        ulong session, trace;
        bool sessionOn, traceOn;
        Thread thread;
        EventCallback keep;         // the delegate must outlive ProcessTrace

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate void EventCallback(IntPtr record);

        [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern int StartTraceW(out ulong h, string name, IntPtr props);
        [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong h, string name, IntPtr props, uint code);
        [DllImport("advapi32")] static extern int EnableTraceEx2(ulong h, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr parms);
        [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern ulong OpenTraceW(IntPtr logfile);
        [DllImport("advapi32")] static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32")] static extern int CloseTrace(ulong h);

        static IntPtr Props()
        {
            const int size = 120 + 2 * 256;
            IntPtr p = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0);
            Marshal.WriteInt32(p, 0, size);
            Marshal.WriteInt32(p, 40, 1);           // clock: QPC
            Marshal.WriteInt32(p, 44, 0x20000);     // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);          // 64 KB buffers
            Marshal.WriteInt32(p, 52, 8);
            Marshal.WriteInt32(p, 56, 64);
            Marshal.WriteInt32(p, 64, 0x100);       // real time, nothing written to disk
            Marshal.WriteInt32(p, 68, 1);           // flush every second
            Marshal.WriteInt32(p, 116, 120);        // where the session name goes
            return p;
        }

        public bool Start()
        {
            IntPtr p = Props();
            try
            {
                int r = StartTraceW(out session, Session, p);
                if (r == 183)       // left over from a crash
                {
                    IntPtr q = Props();
                    ControlTraceW(0, Session, q, 1);
                    Marshal.FreeHGlobal(q);
                    Marshal.FreeHGlobal(p); p = Props();
                    r = StartTraceW(out session, Session, p);
                }
                if (r != 0) { LastError = r; return false; }
                sessionOn = true;
                Guid g = Provider;
                r = EnableTraceEx2(session, ref g, 1, 4, 0x30, 0, 0, IntPtr.Zero);
                if (r != 0) { LastError = r; Dispose(); return false; }
                // Program starts, so one that lives under a second still gets a name. Nice to have: ignore failure.
                g = ProcProvider;
                EnableTraceEx2(session, ref g, 1, 4, 0x10, 0, 0, IntPtr.Zero);
            }
            finally { Marshal.FreeHGlobal(p); }

            keep = Event;
            IntPtr lf = Marshal.AllocHGlobal(448), name = Marshal.StringToHGlobalUni(Session);
            for (int i = 0; i < 448; i++) Marshal.WriteByte(lf, i, 0);
            Marshal.WriteIntPtr(lf, 8, name);
            Marshal.WriteInt32(lf, 28, 0x100 | 0x10000000);     // real time + EVENT_RECORD callbacks
            Marshal.WriteIntPtr(lf, 424, Marshal.GetFunctionPointerForDelegate(keep));
            trace = OpenTraceW(lf);
            int err = Marshal.GetLastWin32Error();
            Marshal.FreeHGlobal(lf); Marshal.FreeHGlobal(name);
            if (trace == ulong.MaxValue) { LastError = err; Dispose(); return false; }
            traceOn = true;
            thread = new Thread(() => ProcessTrace(new[] { trace }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true, Name = "etw" };
            thread.Start();
            return true;
        }

        // Windows drops events if we fall behind. Anything above 0 means our numbers read low.
        public int EventsLost()
        {
            if (!sessionOn) return 0;
            IntPtr p = Props();
            try { return ControlTraceW(session, null, p, 0) == 0 ? Marshal.ReadInt32(p, 88) + Marshal.ReadInt32(p, 100) : 0; }
            finally { Marshal.FreeHGlobal(p); }
        }

        static bool Local4(uint a)     // first byte of the address is the low byte
        {
            byte b0 = (byte)a, b1 = (byte)(a >> 8);
            return b0 == 10 || b0 >= 224 || b0 == 0 || (b0 == 172 && b1 >= 16 && b1 < 32) || (b0 == 192 && b1 == 168)
                || (b0 == 169 && b1 == 254);
        }

        // The layout differs between Windows versions, but the pid comes first and the path always starts with \Device\.
        unsafe void Started(byte* d, int len)
        {
            if (len < 24 || OnProcess == null) return;
            for (int i = 4; i + 16 < len; i++)
                if (d[i] == 0x5c && d[i + 1] == 0 && d[i + 2] == 'D' && d[i + 3] == 0 && d[i + 4] == 'e' && d[i + 5] == 0 && d[i + 6] == 'v' && d[i + 7] == 0)
                {
                    int n = 0;
                    while (i + 2 * n + 1 < len && (d[i + 2 * n] != 0 || d[i + 2 * n + 1] != 0)) n++;
                    string path = new string((char*)(d + i), 0, n);
                    OnProcess(*(int*)d, path.Substring(path.LastIndexOf((char)0x5c) + 1));
                    return;
                }
        }

        unsafe void Event(IntPtr rec)
        {
            try
            {
                byte* r = (byte*)rec;
                int id = *(ushort*)(r + 40), len = *(ushort*)(r + 86);
                byte* d = *(byte**)(r + 96);
                if (*(Guid*)(r + 24) == ProcProvider)
                {
                    if (id == 1) Started(d, len);
                    return;
                }
                bool v6 = false, recv = false, retrans = false;
                switch (id)
                {
                    case 10: case 42: break;
                    case 11: case 43: recv = true; break;
                    case 26: case 58: v6 = true; break;
                    case 27: case 59: v6 = true; recv = true; break;
                    case 14: retrans = true; break;
                    case 30: v6 = true; retrans = true; break;
                    default: return;
                }
                if (len < (v6 ? 44 : 20)) return;
                int pid = *(int*)d, size = *(int*)(d + 4);
                if (size <= 0) return;
                bool local;
                if (!v6)
                {
                    uint a = *(uint*)(d + 8), b = *(uint*)(d + 12);
                    if ((byte)a == 127 || (byte)b == 127 || a == b) return;       // this PC talking to itself
                    local = Local4(a) && Local4(b);
                }
                else
                {
                    ulong a1 = *(ulong*)(d + 8), a2 = *(ulong*)(d + 16), b1 = *(ulong*)(d + 24), b2 = *(ulong*)(d + 32);
                    if (a1 == b1 && a2 == b2) return;
                    if (a1 == 0 && a2 == 0x0100000000000000UL) return;
                    byte x = d[8], y = d[24];
                    // fe80 link-local, fc/fd private, ff multicast on either end means it stays at home
                    local = x == 0xfe || (x & 0xfe) == 0xfc || x == 0xff || y == 0xfe || (y & 0xfe) == 0xfc || y == 0xff;
                }
                Events++;
                if (retrans) { if (!local) OnRetransmit?.Invoke(pid); }
                else OnBytes?.Invoke(pid, size, recv, local);
            }
            catch { }
        }

        public void Dispose()
        {
            if (sessionOn)
            {
                IntPtr p = Props();
                ControlTraceW(session, null, p, 1);
                Marshal.FreeHGlobal(p);
                sessionOn = false;
            }
            if (traceOn) { CloseTrace(trace); traceOn = false; }
        }
    }
}
