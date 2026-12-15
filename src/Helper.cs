// The counting needs admin, the window must not have it (Windows blocks Joy2Key and Parsec clicks on admin windows).
// So Lag-E starts a second copy of itself as admin. That copy only counts and writes lines into a pipe. It takes no orders.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace LagE
{
    // What both ways of counting look like to the engine.
    public sealed class Counter
    {
        public Action<string, long, long> OnUse;    // program, bytes down, bytes up
        public Action<string> OnProblem;

        // ---- in the window's process ----
        NamedPipeServerStream pipe;
        volatile bool closing;

        // False = the person said No to the admin box.
        public bool StartHelper()
        {
            string name = "lag-e-" + Guid.NewGuid().ToString("N");
            pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            Process helper;
            try
            {
                helper = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--count " + name + " " + Process.GetCurrentProcess().Id)
                { UseShellExecute = true, Verb = "runas" });
            }
            catch (System.ComponentModel.Win32Exception) { pipe.Dispose(); return false; }
            new Thread(() => Read(helper)) { IsBackground = true, Name = "pipe" }.Start();
            return true;
        }

        void Read(Process helper)
        {
            try
            {
                var wait = pipe.BeginWaitForConnection(null, null);
                if (!wait.AsyncWaitHandle.WaitOne(20000)) { OnProblem?.Invoke("The counting helper didn't start. Close Lag-E and open it again."); return; }
                pipe.EndWaitForConnection(wait);
                using (var r = new StreamReader(pipe, Encoding.UTF8))
                    for (string l; (l = r.ReadLine()) != null;)
                    {
                        var p = l.Split('\t');
                        long d, u;
                        if (p[0] == "!" && p.Length > 1) OnProblem?.Invoke(p[1]);
                        else if (p.Length == 3 && long.TryParse(p[1], out d) && long.TryParse(p[2], out u)) OnUse?.Invoke(p[0], d, u);
                    }
            }
            catch { }
            if (!closing) OnProblem?.Invoke("The counting helper stopped. Close Lag-E and open it again.");
        }

        public void Stop() { closing = true; try { if (pipe != null) pipe.Dispose(); } catch { } if (local != null) local.Dispose(); }

        // ---- counting itself ----
        EtwNet local;

        static string Problem(int code)
        {
            return code == 5 ? "Lag-E isn't running as admin, so it can't see which program uses the net."
                             : "Windows wouldn't share its per-program counters (code " + code + "). Restarting the PC may help.";
        }

        static EtwNet Open(Dictionary<int, Use> acc, out string problem)
        {
            var etw = new EtwNet();
            etw.OnBytes = (pid, bytes, recv, lan) =>
            {
                lock (acc) { Use u; if (!acc.TryGetValue(pid, out u)) Names.Of(pid); if (recv) u.Down += bytes; else u.Up += bytes; acc[pid] = u; }
            };
            etw.OnProcess = Names.Started;
            problem = etw.Start() ? null : Problem(etw.LastError);
            return etw;
        }

        static void Drain(Dictionary<int, Use> acc, Action<string, long, long> to)
        {
            KeyValuePair<int, Use>[] got;
            lock (acc) { got = new List<KeyValuePair<int, Use>>(acc).ToArray(); acc.Clear(); }
            foreach (var g in got) to(Names.Of(g.Key), g.Value.Down, g.Value.Up);
        }

        // Tests that already run as admin count directly.
        public void StartDirect()
        {
            var acc = new Dictionary<int, Use>(); string problem;
            local = Open(acc, out problem);
            if (problem != null) { OnProblem?.Invoke(problem); return; }
            new Thread(() => { while (local != null && !closing) { Thread.Sleep(250); Drain(acc, (n, d, u) => OnUse?.Invoke(n, d, u)); } }) { IsBackground = true }.Start();
        }
        public int EventsLost() { return local == null ? 0 : local.EventsLost(); }

        // ---- in the admin copy ----
        public static void Run(string name, int parent)
        {
            using (var c = new NamedPipeClientStream(".", name, PipeDirection.Out))
            {
                try { c.Connect(10000); } catch { return; }
                var w = new StreamWriter(c, new UTF8Encoding(false));
                var acc = new Dictionary<int, Use>(); string problem;
                var etw = Open(acc, out problem);
                try
                {
                    if (problem != null) { w.WriteLine("!\t" + problem); w.Flush(); }
                    Process p = null;
                    try { p = Process.GetProcessById(parent); } catch { return; }
                    while (!p.WaitForExit(250))
                    {
                        Drain(acc, (n, d, u) => w.WriteLine(n.Replace('\t', ' ') + "\t" + d + "\t" + u));
                        w.WriteLine(); w.Flush();       // fails as soon as the window is gone
                    }
                }
                catch { }
                finally { etw.Dispose(); }
            }
        }
    }
}
