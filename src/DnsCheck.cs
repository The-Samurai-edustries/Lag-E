// Can this PC still turn a website name into an address? Asks Windows, skipping its memory of earlier answers.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace LagE
{
    public sealed class DnsCheck
    {
        public volatile int Ms = -2;        // -1 = no answer, -2 = not asked yet
        public volatile int Seq;            // goes up with every finished check
        volatile bool stop;
        static readonly string[] Names = { "example.com", "example.org", "example.net" };

        [DllImport("dnsapi", CharSet = CharSet.Unicode, EntryPoint = "DnsQuery_W")]
        static extern int DnsQuery(string name, ushort type, uint options, IntPtr extra, out IntPtr results, IntPtr reserved);
        [DllImport("dnsapi")] static extern void DnsRecordListFree(IntPtr list, int type);

        public void Start() { new Thread(Loop) { IsBackground = true, Name = "dns" }.Start(); }
        public void Stop() { stop = true; }

        // Milliseconds, or -1. A server that answers "no such name" still answered.
        public static int Ask(string name)
        {
            IntPtr r = IntPtr.Zero;
            var w = Stopwatch.StartNew();
            int code = DnsQuery(name, 1, 0x8, IntPtr.Zero, out r, IntPtr.Zero);     // type A, DNS_QUERY_BYPASS_CACHE
            if (r != IntPtr.Zero) DnsRecordListFree(r, 1);
            return code == 0 || code == 9003 || code == 9501 ? (int)w.ElapsedMilliseconds : -1;
        }

        void Loop()
        {
            for (int i = 0; !stop; i++)
            {
                int ms = -1;
                try { ms = Ask(Names[i % Names.Length]); } catch { ms = -2; }
                Ms = ms; Seq++;
                for (int k = 0; k < (ms == -1 || ms > 1500 ? 3 : 15) && !stop; k++) Thread.Sleep(1000);
            }
        }
    }
}
