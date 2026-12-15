using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LagE
{
    static class Look
    {
        public static readonly Color Night = Color.FromArgb(18, 17, 42), Panel = Color.FromArgb(28, 26, 58), Line = Color.FromArgb(62, 58, 104), Cream = Color.FromArgb(255, 253, 249),
            Soft = Color.FromArgb(190, 182, 222), Down = Color.FromArgb(57, 135, 229), Up = Color.FromArgb(217, 89, 38), Ping = Color.FromArgb(25, 158, 112),
            Good = Color.FromArgb(12, 163, 12), Warn = Color.FromArgb(250, 178, 25), Bad = Color.FromArgb(224, 80, 80), Accent = Color.FromArgb(233, 138, 107), Lilac = Color.FromArgb(217, 200, 255);
        public static float S = 1;
        public static int P(double v) { return (int)Math.Round(v * S); }
        public static readonly Font Text = new Font("Segoe UI", 9.5f), Small = new Font("Segoe UI", 8.5f), Bold = new Font("Segoe UI", 9.5f, FontStyle.Bold), Big = new Font("Segoe UI", 17f, FontStyle.Bold);
        public static Bitmap Art(string name) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) return s == null ? null : new Bitmap(s); }
        public static void T(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags extra = 0)
        { TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | extra); }
        public static Button Btn(string text, EventHandler click, bool main = false)
        {
            var b = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = main ? Bold : Text, ForeColor = main ? Night : Cream, BackColor = main ? Accent : Panel, Margin = new Padding(0, 0, P(6), 0), Padding = new Padding(P(4), P(1), P(4), P(1)), UseMnemonic = false };
            b.FlatAppearance.BorderColor = main ? Accent : Line;
            b.Click += click;
            return b;
        }
    }

    class Canvas : Control
    {
        public Action<Graphics, Rectangle> Draw;
        public Canvas() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = Look.Night; Dock = DockStyle.Fill; Margin = new Padding(0); }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(BackColor); Draw?.Invoke(e.Graphics, ClientRectangle); }
    }

    // A painted list that scrolls.
    class Rows : Control
    {
        public string Title = ""; public string Empty = "";
        public Func<int> Count; public Func<int, int, int> HeightOf; public Action<Graphics, int, Rectangle> DrawRow; public Action<int> Picked; public Action<Graphics, Rectangle> DrawHead;
        readonly VScrollBar bar = new VScrollBar { Dock = DockStyle.Right, Visible = false };
        public Rows()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Look.Panel; Dock = DockStyle.Fill; Margin = new Padding(0); Controls.Add(bar); bar.Scroll += (s, e) => Invalidate();
        }
        int Head { get { return Look.P(30); } }
        int W { get { return ClientSize.Width - (bar.Visible ? bar.Width : 0); } }
        public void Fit()
        {
            int total = 0, n = Count(), view = Math.Max(1, ClientSize.Height - Head);
            for (int i = 0; i < n; i++) total += HeightOf(i, W);
            bool need = total > view;
            if (need != bar.Visible) bar.Visible = need;
            bar.Maximum = Math.Max(0, total); bar.LargeChange = view; bar.SmallChange = Look.P(30);
            int max = Math.Max(0, total - view);
            if (bar.Value > max) bar.Value = max;
            Invalidate();
        }
        public void Top0() { bar.Value = 0; }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (Count != null) Fit(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (Form.ActiveForm != null) Focus(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!bar.Visible) return;
            bar.Value = Math.Max(0, Math.Min(Math.Max(0, bar.Maximum - bar.LargeChange), bar.Value - e.Delta / 2)); Invalidate();
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int y = Head - bar.Value;
            if (e.Y < Head) return;
            for (int i = 0; i < Count(); i++) { int h = HeightOf(i, W); if (e.Y >= y && e.Y < y + h) { Picked?.Invoke(i); return; } y += h; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor);
            int y = Head - bar.Value, n = Count();
            g.SetClip(new Rectangle(0, Head, W, ClientSize.Height - Head));
            for (int i = 0; i < n; i++) { int h = HeightOf(i, W); if (y + h > Head && y < ClientSize.Height) DrawRow(g, i, new Rectangle(0, y, W, h)); y += h; }
            g.ResetClip();
            if (n == 0) TextRenderer.DrawText(g, Empty, Look.Text, new Rectangle(Look.P(10), Head + Look.P(6), W - Look.P(20), Look.P(120)), Look.Soft, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var head = new Rectangle(0, 0, ClientSize.Width, Head);
            if (DrawHead != null) DrawHead(g, head); else Look.T(g, Title, Look.Bold, Look.Lilac, new Rectangle(Look.P(10), 0, W - Look.P(12), Head), TextFormatFlags.VerticalCenter);
        }
    }

    public class MainForm : Form
    {
        readonly Engine eng;
        readonly Canvas head = new Canvas(), graph = new Canvas { BackColor = Look.Panel };
        readonly Rows progs = new Rows(), events = new Rows { Title = "WHAT HAPPENED (click one to see it on the graph)", Empty = "Nothing yet. When your net slows down or a program gets greedy, I write it here." };
        readonly Bitmap mochiHi = Look.Art("pose-hi.png"), mochiIdle = Look.Art("pose-idle.png");
        readonly FlowLayoutPanel bar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoSize = true, Margin = new Padding(0), BackColor = Look.Night };
        readonly List<Button> rangeBtns = new List<Button>();
        static readonly double[] Ranges = { 5, 60, 1440, 10080 };       // minutes
        int range; DateTime? end; DateTime? picked; int hover = -1;
        List<Row> shown = new List<Row>(); DateTime from, to;
        List<KeyValuePair<string, Use>> list = new List<KeyValuePair<string, Use>>(); double listSecs = 1; string listTitle = "";
        List<NetEvent> evs = new List<NetEvent>();
        Button live;
        readonly List<Button> tabBtns = new List<Button>();
        WeekPage week; GamerPage gamer; Control[] pages; int tab;
        bool redraw;

        [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, int mod, int key);
        [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h, int id);

        public MainForm(Engine e)
        {
            eng = e;
            using (var g = CreateGraphics()) Look.S = g.DpiX / 96f;
            Text = "E-Dustries Lag-E"; BackColor = Look.Night; ForeColor = Look.Cream; Font = Look.Text;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            var wa = Screen.PrimaryScreen.WorkingArea;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(Math.Min(wa.Width, Look.P(1180)), Math.Min(wa.Height, Look.P(690)));
            MinimumSize = new Size(Math.Min(wa.Width, Look.P(860)), Math.Min(wa.Height, Look.P(560)));
            StartPosition = FormStartPosition.CenterScreen;
            Padding = new Padding(Look.P(10));

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Look.Night };
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, Look.P(118)));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(outer);
            var tabsRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0), Padding = new Padding(0, 0, 0, Look.P(8)), BackColor = Look.Night };
            string[] tn = { "Now", "Week", "Gamer" };
            for (int i = 0; i < 3; i++) { int k = i; var b = Look.Btn(tn[i], (s, x) => ShowTab(k)); b.Font = Look.Bold; b.MinimumSize = new Size(Look.P(90), 0); tabBtns.Add(b); tabsRow.Controls.Add(b); }
            tabsRow.Controls.Add(new Label { Text = "", Width = Look.P(24), Margin = new Padding(0) });
            tabsRow.Controls.Add(Look.Btn("That was lag! (Ctrl+Alt+L)", (s, x) => DoMark(), true));
            tabsRow.Controls.Add(Look.Btn("Report", (s, x) => ShowReport()));
            tabsRow.Controls.Add(Look.Btn("What it can't see", (s, x) => ShowLimits()));
            var host = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Look.Night };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Look.Night, Margin = new Padding(0) };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 54));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            week = new WeekPage(eng) { Visible = false }; gamer = new GamerPage(eng) { Visible = false };
            host.Controls.Add(t); host.Controls.Add(week); host.Controls.Add(gamer);
            pages = new Control[] { t, week, gamer };
            outer.Controls.Add(head, 0, 0); outer.Controls.Add(tabsRow, 0, 1); outer.Controls.Add(host, 0, 2);

            bar.Padding = new Padding(0, 0, 0, Look.P(8));
            bar.Controls.Add(new Label { Text = "Show:", AutoSize = true, ForeColor = Look.Soft, Margin = new Padding(0, Look.P(7), Look.P(4), 0) });
            string[] rn = { "5 min", "1 hour", "1 day", "7 days" };
            for (int i = 0; i < 4; i++) { int k = i; var b = Look.Btn(rn[i], (s, x) => { range = k; picked = null; Rebuild(); }); rangeBtns.Add(b); bar.Controls.Add(b); }
            bar.Controls.Add(Look.Btn("◄ Earlier", (s, x) => Move(-1)));
            bar.Controls.Add(Look.Btn("Later ►", (s, x) => Move(1)));
            live = Look.Btn("Live", (s, x) => { end = null; picked = null; Rebuild(); });
            bar.Controls.Add(live);

            var two = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, Look.P(10), 0, 0) };
            two.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46)); two.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            two.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            progs.Margin = new Padding(0, 0, Look.P(10), 0);
            two.Controls.Add(progs, 0, 0); two.Controls.Add(events, 1, 0);
            t.Controls.Add(bar, 0, 0); t.Controls.Add(graph, 0, 1); t.Controls.Add(two, 0, 2);

            head.Draw = DrawHead; graph.Draw = DrawGraph;
            graph.Cursor = Cursors.Cross;
            graph.MouseMove += (s, x) => { hover = x.X; graph.Invalidate(); };
            graph.MouseLeave += (s, x) => { hover = -1; graph.Invalidate(); };
            graph.MouseClick += (s, x) => { picked = At(x.X); Rebuild(); };
            graph.MouseWheel += (s, x) => Move(x.Delta > 0 ? -1 : 1);

            progs.Empty = "Nothing is using the net right now.";
            progs.Count = () => list.Count; progs.HeightOf = (i, w) => Look.P(26);
            progs.DrawHead = (g, r) =>
            {
                int c = Look.P(86), w = r.Width - Look.P(20);
                Look.T(g, listTitle, Look.Bold, Look.Lilac, new Rectangle(Look.P(10), 0, w - 2 * c - Look.P(10), r.Height), TextFormatFlags.VerticalCenter);
                Look.T(g, "▼ Down", Look.Small, Look.Soft, new Rectangle(w - 2 * c, 0, c, r.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                Look.T(g, "▲ Up", Look.Small, Look.Soft, new Rectangle(w - c, 0, c, r.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            };
            progs.DrawRow = (g, i, r) =>
            {
                var p = list[i]; int c = Look.P(86), w = r.Width - Look.P(4);
                if (progs.Width - r.Width < 5) w -= Look.P(16);
                double d = Detector.Mbps(p.Value.Down / listSecs), u = Detector.Mbps(p.Value.Up / listSecs);
                double max = Math.Max(0.5, list.Max(x => Detector.Mbps(Math.Max(x.Value.Down, x.Value.Up) / listSecs)));
                int full = w - Look.P(10);
                using (var b = new SolidBrush(Color.FromArgb(70, Look.Down))) g.FillRectangle(b, Look.P(6), r.Y + Look.P(3), (int)(full * Math.Min(1, d / max)), Look.P(12));
                using (var b = new SolidBrush(Color.FromArgb(90, Look.Up))) g.FillRectangle(b, Look.P(6), r.Y + Look.P(17), (int)(full * Math.Min(1, u / max)), Look.P(6));
                Look.T(g, p.Key, Look.Text, Look.Cream, new Rectangle(Look.P(10), r.Y, w - 2 * c - Look.P(12), r.Height), TextFormatFlags.VerticalCenter);
                Look.T(g, Amount(p.Value.Down, d), Look.Text, Look.Cream, new Rectangle(w - 2 * c, r.Y, c, r.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                Look.T(g, Amount(p.Value.Up, u), Look.Text, Look.Cream, new Rectangle(w - c, r.Y, c, r.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            };

            events.Count = () => evs.Count;
            events.HeightOf = (i, w) =>
            {
                var sz = TextRenderer.MeasureText(evs[i].Text, Look.Text, new Size(Math.Max(50, w - Look.P(46)), 9999), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                return sz.Height + Look.P(30);
            };
            events.DrawRow = (g, i, r) =>
            {
                var v = evs[i];
                Color c = v.Kind == Kind.Lag ? Look.Bad : v.Kind == Kind.Mark ? Look.Warn : Look.Down;
                string tag = v.Kind == Kind.Lag ? "! SLOW" : v.Kind == Kind.Mark ? "★ YOU MARKED LAG" : "▼ BUSY";
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(c)) g.FillRectangle(b, Look.P(10), r.Y + Look.P(6), Look.P(4), r.Height - Look.P(12));
                Look.T(g, (v.Open ? "Now, since " : "") + When(v.Start) + "   " + tag, Look.Small, Look.Soft, new Rectangle(Look.P(22), r.Y + Look.P(3), r.Width - Look.P(30), Look.P(18)));
                TextRenderer.DrawText(g, v.Text, Look.Text, new Rectangle(Look.P(22), r.Y + Look.P(21), r.Width - Look.P(46) + Look.P(10), r.Height - Look.P(20)), Look.Cream, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            };
            events.Picked = i =>
            {
                var v = evs[i]; double m = (DateTime.Now - v.Start).TotalMinutes;
                range = m < 58 ? 0 : 1;
                picked = v.Start; end = v.End.AddMinutes(Ranges[range] * 0.4);
                if (end > DateTime.Now) end = null;
                Rebuild();
            };

            ShowTab(0);
            eng.Ticked = () => { if (IsHandleCreated && !redraw) { redraw = true; try { BeginInvoke((Action)(() => { redraw = false; if (WindowState != FormWindowState.Minimized && Visible) Rebuild(); })); } catch { } } };
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); RegisterHotKey(Handle, 1, 0x4003, (int)Keys.L); }
        protected override void OnFormClosed(FormClosedEventArgs e) { UnregisterHotKey(Handle, 1); eng.Ticked = null; eng.Dispose(); base.OnFormClosed(e); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x312) DoMark(); base.WndProc(ref m); }

        static string When(DateTime t) { return t.Date == DateTime.Today ? t.ToString("h:mm:ss tt", CultureInfo.InvariantCulture) : t.ToString("ddd h:mm tt", CultureInfo.InvariantCulture); }
        string Amount(long bytes, double mbps)
        {
            if (listSecs < 30) return bytes == 0 ? "-" : Detector.Rate(mbps);
            double mb = bytes / 1e6;
            return mb >= 1000 ? (mb / 1000).ToString("0.0") + " GB" : mb >= 1 ? mb.ToString("0") + " MB" : mb >= 0.001 ? (mb * 1000).ToString("0") + " KB" : "-";
        }

        public void ShowTab(int k)
        {
            tab = k;
            for (int i = 0; i < pages.Length; i++) { pages[i].Visible = i == k; tabBtns[i].BackColor = i == k ? Look.Lilac : Look.Panel; tabBtns[i].ForeColor = i == k ? Look.Night : Look.Cream; }
            if (k == 1) week.Refresh(true);
            Rebuild();
        }

        void DoMark() { eng.Mark(); Rebuild(); events.Top0(); System.Media.SystemSounds.Asterisk.Play(); }

        new void Move(int dir)
        {
            double step = Ranges[range] / 2;
            DateTime e = (end ?? DateTime.Now).AddMinutes(dir * step);
            end = e >= DateTime.Now ? (DateTime?)null : e < DateTime.Now.AddDays(-7) ? DateTime.Now.AddDays(-7) : e;
            Rebuild();
        }

        DateTime? At(int x)
        {
            var r = Plot(); if (r.Width < 10 || to <= from) return null;
            double f = Math.Max(0, Math.Min(1, (x - r.Left) / (double)r.Width));
            return from.AddTicks((long)((to - from).Ticks * f));
        }

        static int Find(List<Row> l, DateTime t)
        {
            int lo = 0, hi = l.Count - 1, best = -1;
            while (lo <= hi) { int m = (lo + hi) / 2; if (l[m].T <= t) { best = m; lo = m + 1; } else hi = m - 1; }
            return best;
        }

        public void Rebuild()
        {
            lock (eng.Gate)
            {
                to = end ?? DateTime.Now; from = to.AddMinutes(-Ranges[range]);
                bool secs = range <= 1 && eng.Seconds.Count > 0 && (from >= eng.Seconds[0].T || end == null && range == 0);
                var src = secs ? eng.Seconds : eng.Store.Minutes;
                // Live past hour before an hour has been watched: minutes saved earlier, then seconds.
                if (!secs && range <= 1)
                {
                    DateTime s0 = eng.Seconds.Count > 0 ? eng.Seconds[0].T : DateTime.MaxValue;
                    shown = eng.Store.Minutes.Where(x => x.T >= from && x.T <= to && x.T < s0).Concat(eng.Seconds.Where(x => x.T >= from && x.T <= to)).ToList();
                }
                else { int a = Math.Max(0, Find(src, from)), b = Find(src, to); shown = b >= a && src.Count > 0 ? src.GetRange(a, b - a + 1).Where(x => x.T >= from).ToList() : new List<Row>(); }

                if (picked != null)
                {
                    int i = Find(shown, picked.Value);
                    var w = i < 0 ? new List<Row>() : shown.GetRange(Math.Max(0, i - 1), Math.Min(3, shown.Count - Math.Max(0, i - 1)));
                    if (i >= 0 && Minute(shown[i])) w = new List<Row> { shown[i] };
                    listSecs = Math.Max(1, w.Sum(x => x.Count)); list = Store.Sum(w).ToList();
                    listTitle = "WHO USED IT AT " + When(picked.Value);
                }
                else if (end == null && range == 0)
                {
                    var w = eng.Seconds.Skip(Math.Max(0, eng.Seconds.Count - 3)).ToList();
                    listSecs = Math.Max(1, w.Count); list = Store.Sum(w).ToList(); listTitle = "WHO IS USING IT NOW";
                }
                else
                {
                    listSecs = Math.Max(30, shown.Sum(x => x.Count)); list = Store.Sum(shown).ToList();
                    listTitle = "TOTAL FOR THIS STRETCH";
                }
                list = list.Where(x => x.Value.Down + x.Value.Up > 0).Take(60).ToList();
                // Anything the adapter carried that no program accounts for (virtual machines, drivers)
                if (listSecs < 30 && picked == null && eng.EtwProblem == null)
                {
                    var w = eng.Seconds.Skip(Math.Max(0, eng.Seconds.Count - 5)).ToList();
                    double tot = w.Count == 0 ? 0 : w.Average(x => x.Down), named = w.Count == 0 ? 0 : w.Average(x => x.Top.Sum(y => Detector.Mbps(y.Value.Down)));
                    if (tot - named > 1 && named < 0.6 * tot) list.Insert(0, new KeyValuePair<string, Use>("Something Windows can't name", new Use { Down = (long)((tot - named) * 1e6 / 8 * listSecs) }));
                }
                evs = eng.Det.Events.Where(x => x.Start >= DateTime.Now.AddDays(-7)).Reverse().Take(300).ToList();
            }
            for (int i = 0; i < 4; i++) { rangeBtns[i].BackColor = i == range ? Look.Lilac : Look.Panel; rangeBtns[i].ForeColor = i == range ? Look.Night : Look.Cream; }
            live.Visible = end != null || picked != null;
            head.Invalidate();
            if (tab == 0) { graph.Invalidate(); progs.Fit(); events.Fit(); }
            else if (tab == 1) week.Refresh(false);
            else gamer.Invalidate();
        }

        static bool Minute(Row r) { return r.Count > 1; }

        void DrawHead(Graphics g, Rectangle r)
        {
            string h, d; int lv; Sample s; int lost, sent, jit;
            lock (eng.Gate)
            {
                h = eng.Det.Headline; d = eng.Det.Detail; lv = eng.Det.Level; s = eng.Now; jit = eng.Jitter;
                var w = eng.Seconds.Skip(Math.Max(0, eng.Seconds.Count - 60)).ToList();
                lost = w.Sum(q => q.Lost); sent = w.Count(q => q.Ping != -2);
            }
            if (eng.EtwProblem != null) d = eng.EtwProblem + " " + d;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var box = new Rectangle(0, 0, r.Width - 1, r.Height - Look.P(10));
            using (var b = new SolidBrush(Look.Panel)) g.FillRectangle(b, box);
            Color c = lv == 1 ? Look.Good : lv == 2 ? Look.Warn : lv == 3 ? Look.Bad : Look.Soft;
            using (var b = new SolidBrush(c)) g.FillRectangle(b, 0, 0, Look.P(6), box.Height);
            int x = Look.P(16);
            var m = lv == 3 ? mochiHi : mochiIdle;
            if (m != null) { int mh = box.Height - Look.P(8), mw = m.Width * mh / m.Height; g.DrawImage(m, new Rectangle(x, Look.P(4), mw, mh)); x += Look.P(90); }
            int right = Look.P(300);
            int tw = box.Width - x - right - Look.P(12);
            string icon = lv == 1 ? "✔ " : lv == 2 ? "● " : lv == 3 ? "! " : "… ";
            Look.T(g, icon + h, Look.Big, Look.Cream, new Rectangle(x, Look.P(8), tw, Look.P(38)));
            TextRenderer.DrawText(g, d, Look.Text, new Rectangle(x, Look.P(48), tw, box.Height - Look.P(50)), Look.Soft, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            int cw = right / 3; x = box.Width - right;
            Tile(g, x, 0, cw, "PING", s.Net >= 0 ? s.Net + " ms" : s.Net == -1 ? "lost" : "-");
            Tile(g, x + cw, 0, cw, "PING JUMPS BY", jit >= 0 ? jit + " ms" : "-");
            Tile(g, x + 2 * cw, 0, cw, "LOST (1 MIN)", sent > 0 ? lost + " of " + sent : "-");
            Tile(g, x, 1, cw, "▼ DOWN", Detector.Rate(Detector.Mbps(s.Down)));
            Tile(g, x + cw, 1, cw, "▲ UP", Detector.Rate(Detector.Mbps(s.Up)));
            Tile(g, x + 2 * cw, 1, cw, s.Wifi ? "WI-FI SIGNAL" : s.Vpn ? "CONNECTION" : "ROUTER PING", s.Wifi ? (s.Signal >= 0 ? s.Signal + "%" : "unknown") : s.Vpn ? "VPN" : s.Router >= 0 ? s.Router + " ms" : s.Router == -1 ? "lost" : "hidden");
        }

        static void Tile(Graphics g, int x, int row, int w, string cap, string val)
        {
            int y = Look.P(8 + row * 49);
            Look.T(g, cap, Look.Small, Look.Soft, new Rectangle(x, y, w, Look.P(18)));
            Look.T(g, val, Look.Bold, Look.Cream, new Rectangle(x, y + Look.P(18), w, Look.P(22)));
        }

        Rectangle Plot() { return new Rectangle(Look.P(64), Look.P(24), Math.Max(10, graph.Width - Look.P(78)), Math.Max(10, graph.Height - Look.P(46))); }

        static double Nice(double v) { double p = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(0.1, v)))); foreach (double k in new[] { 1.0, 2, 5, 10 }) if (v <= k * p) return k * p; return 10 * p; }

        void DrawGraph(Graphics g, Rectangle r)
        {
            var p = Plot();
            int gap = Look.P(30), h1 = (p.Height - gap) / 2;
            var a = new Rectangle(p.Left, p.Top, p.Width, h1);
            var b = new Rectangle(p.Left, p.Top + h1 + gap, p.Width, p.Height - h1 - gap);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // legend for the top lane
            int lx = p.Left;
            Look.T(g, "SPEED", Look.Small, Look.Lilac, new Rectangle(lx, Look.P(4), Look.P(60), Look.P(18)));
            Key(g, lx + Look.P(60), Look.Down, "down"); Key(g, lx + Look.P(124), Look.Up, "up");
            Look.T(g, "PING (lower is better)", Look.Small, Look.Lilac, new Rectangle(lx, b.Top - Look.P(22), Look.P(150), Look.P(18)));
            Key(g, lx + Look.P(160), b.Top - Look.P(26) + Look.P(4), Look.Ping, "ping"); Key(g, lx + Look.P(224), b.Top - Look.P(26) + Look.P(4), Look.Bad, "lost");

            double maxS = Nice(Math.Max(1, shown.Count == 0 ? 1 : shown.Max(x => Math.Max(x.PeakDown, x.PeakUp))));
            double maxP = Nice(Math.Max(50, shown.Count == 0 ? 50 : Math.Min(1000, shown.Max(x => x.Worst))));
            Grid(g, a, maxS, "Mbps"); Grid(g, b, maxP, "ms");

            double span = (to - from).TotalSeconds;
            Func<DateTime, float> X = t => p.Left + (float)((t - from).TotalSeconds / span * p.Width);

            // where something was recorded
            foreach (var v in evs)
            {
                if (v.Start > to || v.End < from) continue;
                float x1 = Math.Max(p.Left, X(v.Start)), x2 = Math.Min(p.Right, X(v.End));
                if (v.Kind == Kind.Lag) using (var br = new SolidBrush(Color.FromArgb(60, Look.Bad))) g.FillRectangle(br, x1, p.Top, Math.Max(3, x2 - x1), p.Height);
                if (v.Kind == Kind.Mark) using (var pen = new Pen(Look.Warn, 2)) { g.DrawLine(pen, x1, p.Top, x1, p.Bottom); Look.T(g, "★", Look.Small, Look.Warn, new Rectangle((int)x1 - Look.P(7), p.Top - Look.P(2), Look.P(18), Look.P(16))); }
            }

            // Squeeze to one point per pixel column, keeping the worst value, so a short spike never disappears.
            int n = p.Width;
            var dn = new float[n]; var up = new float[n]; var pg = new float[n]; var ls = new bool[n]; var has = new bool[n];
            foreach (var s in shown)
            {
                float w = Minute(s) ? Math.Max(1, (float)(60 / span * n)) : Math.Max(1, (float)(1 / span * n));
                int c0 = (int)((s.T - from).TotalSeconds / span * n), c1 = Math.Max(c0, (int)(c0 + w - 0.01f));
                for (int c = Math.Max(0, c0); c <= c1 && c < n; c++)
                {
                    has[c] = true;
                    dn[c] = Math.Max(dn[c], Minute(s) ? s.PeakDown : s.Down); up[c] = Math.Max(up[c], Minute(s) ? s.PeakUp : s.Up);
                    pg[c] = Math.Max(pg[c], Math.Max(0, s.Worst)); if (s.Lost > 0) ls[c] = true;
                }
            }
            Lane(g, a, dn, has, maxS, Look.Down, true); Lane(g, a, up, has, maxS, Look.Up, false); var hasPing = new bool[n]; for (int c = 0; c < n; c++) hasPing[c] = has[c] && pg[c] > 0;
            Lane(g, b, pg, hasPing, maxP, Look.Ping, false);
            using (var br = new SolidBrush(Look.Bad)) for (int c = 0; c < n; c++) if (ls[c]) g.FillRectangle(br, b.Left + c, b.Bottom - Look.P(8), 2, Look.P(8));

            string fmt = range == 3 ? "ddd h tt" : range == 2 ? "h tt" : range == 1 ? "h:mm tt" : "h:mm:ss tt";
            for (int i = 0; i <= 4; i++)
            {
                DateTime t = from.AddSeconds(span * i / 4); int w = Look.P(90), x = p.Left + p.Width * i / 4 - w / 2;
                x = Math.Max(Look.P(2), Math.Min(graph.Width - w - 2, x));
                Look.T(g, i == 4 && end == null ? "now" : t.ToString(fmt, CultureInfo.InvariantCulture), Look.Small, Look.Soft, new Rectangle(x, p.Bottom + Look.P(3), w, Look.P(18)), i == 4 ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter);
            }
            if (shown.Count == 0) Look.T(g, "Nothing was recorded in this stretch.", Look.Text, Look.Soft, a, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            if (picked != null && picked >= from && picked <= to) using (var pen = new Pen(Look.Lilac, 2)) { float x = X(picked.Value); g.DrawLine(pen, x, p.Top, x, p.Bottom); }
            if (hover >= p.Left && hover <= p.Right)
            {
                DateTime t = At(hover).Value; int i = Find(shown, t);
                using (var pen = new Pen(Color.FromArgb(120, Look.Cream))) g.DrawLine(pen, hover, p.Top, hover, p.Bottom);
                if (i >= 0 && (t - shown[i].T).TotalSeconds < Math.Max(shown[i].Count, span / n) * 1.5 + 1)
                {
                    var s = shown[i];
                    string top = s.Top.Length > 0 ? s.Top[0].Key : "nobody";
                    string tip = When(s.T) + "\n▼ " + Detector.Rate(s.Down) + "   ▲ " + Detector.Rate(s.Up) + "\nPing " + (s.Worst >= 0 ? s.Worst + " ms" + (Minute(s) ? " at worst" : "") : s.Worst == -1 ? "lost" : "not known") + "\nMost: " + top + "\n(click to see everyone)";
                    var sz = TextRenderer.MeasureText(tip, Look.Small); int w = sz.Width + Look.P(14), hh = sz.Height + Look.P(10);
                    int x = hover + Look.P(12) + w > graph.Width ? hover - w - Look.P(12) : hover + Look.P(12), y = p.Top + Look.P(4);
                    using (var br = new SolidBrush(Look.Night)) g.FillRectangle(br, x, y, w, hh);
                    using (var pen = new Pen(Look.Lilac)) g.DrawRectangle(pen, x, y, w, hh);
                    TextRenderer.DrawText(g, tip, Look.Small, new Rectangle(x + Look.P(7), y + Look.P(5), w, hh), Look.Cream, TextFormatFlags.NoPrefix);
                }
            }
        }

        static void Key(Graphics g, int x, Color c, string s) { Key(g, x, Look.P(4), c, s); }
        static void Key(Graphics g, int x, int y, Color c, string s)
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y + Look.P(6), Look.P(14), Look.P(4));
            Look.T(g, s, Look.Small, Look.Soft, new Rectangle(x + Look.P(18), y, Look.P(50), Look.P(18)));
        }

        static void Grid(Graphics g, Rectangle r, double max, string unit)
        {
            using (var pen = new Pen(Look.Line))
                for (int i = 0; i <= 2; i++)
                {
                    int y = r.Bottom - r.Height * i / 2;
                    g.DrawLine(pen, r.Left, y, r.Right, y);
                    if (i == 0) continue;
                    Look.T(g, (max * i / 2).ToString("0.##") + " " + unit, Look.Small, Look.Soft, new Rectangle(0, y - Look.P(9), r.Left - Look.P(4), Look.P(18)), TextFormatFlags.Right);
                }
        }

        static void Lane(Graphics g, Rectangle r, float[] v, bool[] has, double max, Color c, bool fill)
        {
            var pts = new List<PointF>();
            int gapAllowed = 4 + r.Width / 250, lastC = -1;
            Action flush = () =>
            {
                if (pts.Count >= 2)
                {
                    if (fill)
                    {
                        var q = new List<PointF>(pts); q.Add(new PointF(pts[pts.Count - 1].X, r.Bottom)); q.Add(new PointF(pts[0].X, r.Bottom));
                        using (var b = new SolidBrush(Color.FromArgb(60, c))) g.FillPolygon(b, q.ToArray());
                    }
                    using (var pen = new Pen(c, 2f * Look.S) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts.ToArray());
                }
                else if (pts.Count == 1) using (var b = new SolidBrush(c)) g.FillEllipse(b, pts[0].X - 2, pts[0].Y - 2, 4, 4);
                pts.Clear();
            };
            for (int i = 0; i < v.Length; i++)
            {
                if (!has[i]) continue;
                if (lastC >= 0 && i - lastC > gapAllowed) flush();
                pts.Add(new PointF(r.Left + i, r.Bottom - (float)(Math.Min(1, v[i] / max) * r.Height)));
                lastC = i;
            }
            flush();
        }

        // ---- small windows ----
        void ShowReport()
        {
            using (var f = new TextWin("Report for a friend", BuildReport(), true)) f.ShowDialog(this);
        }

        public string BuildReport()
        {
            var o = new System.Text.StringBuilder();
            lock (eng.Gate)
            {
                DateTime cut = DateTime.Now.AddDays(-1);
                var rows = eng.Store.Minutes.Where(x => x.T >= cut).ToList();
                var ping = rows.Where(x => x.Ping >= 0).Select(x => x.Ping).OrderBy(x => x).ToList();
                o.AppendLine("E-Dustries Lag-E report, last 24 hours");
                o.AppendLine("(No addresses, Wi-Fi names, PC names or user names. Read it before you send it, and delete any line you like.)").AppendLine();
                o.AppendLine("Right now: " + eng.Det.Headline + ". " + eng.Det.Detail);
                o.AppendLine("Connection: " + (eng.Now.Vpn ? "VPN" : eng.Now.Wifi ? "Wi-Fi" + (eng.Now.Signal >= 0 ? ", signal " + eng.Now.Signal + "%" : "") : "cable") + (eng.Link.LinkMbps > 0 ? ", link " + eng.Link.LinkMbps + " Mbps" : ""));
                o.AppendLine("Fastest seen: " + Detector.Rate(eng.Det.CapDown) + " down, " + Detector.Rate(eng.Det.CapUp) + " up");
                int cnt = rows.Sum(x => x.Count), lost = rows.Sum(x => x.Lost);
                if (ping.Count > 0) o.AppendLine("Ping: usually " + ping[ping.Count / 2] + " ms, worst " + rows.Max(x => x.Worst) + " ms, lost " + lost + " of " + cnt + " seconds watched");
                var router = rows.Where(x => x.Router >= 0).Select(x => x.Router).OrderBy(x => x).ToList();
                if (router.Count > 0) o.AppendLine("Router ping: usually " + router[router.Count / 2] + " ms");
                var ev = eng.Det.Events.Where(x => x.Start >= cut).ToList();
                var slow = ev.Where(x => x.Kind == Kind.Lag).ToList();
                o.AppendLine().AppendLine("Slow moments: " + slow.Count);
                foreach (var q in slow.GroupBy(x => x.Cause).OrderByDescending(x => x.Count()))
                    o.AppendLine("  " + q.Count() + " x " + (q.Key == Cause.Program ? "a program on this PC" : q.Key == Cause.Pc ? "this PC itself" : q.Key == Cause.Home ? "router, cable or Wi-Fi" : q.Key == Cause.Isp ? "internet company or another device at home" : q.Key == Cause.Dns ? "website names (DNS)" : q.Key == Cause.Far ? "farther out on the internet" : "connection dropped"));
                o.AppendLine().AppendLine("What happened (newest first, up to 60):");
                foreach (var x in Enumerable.Reverse(ev).Take(60)) o.AppendLine("  " + When(x.Start) + ": " + x.Text);
            }
            return Store.Scrub(o.ToString(), Environment.UserName, Environment.MachineName, Environment.UserDomainName);
        }

        void ShowLimits()
        {
            string o = "WHAT LAG-E CAN SEE\r\nHow much each program on THIS PC sends and receives, and how fast a few places answer. Never what's inside.\r\n\r\n"
                + "WHAT IT CAN'T SEE\r\n- Other devices on your Wi-Fi. A phone, TV or console can slow everything down, and Lag-E can only say \"probably\".\r\n"
                + "- Your game's real match server. Games often hide it.\r\n- Which website a browser tab is using. A browser counts as one program.\r\n- Anything from before you opened it. It only watches while open.\r\n"
                + "- With a VPN on, your traffic can show up twice: once for the program, once for the VPN.\r\n\r\n"
                + "WHAT IT SENDS\r\nOne tiny ping a second to your router, your internet company's first stop, 1.1.1.1 and 8.8.8.8, and every 15 seconds a name lookup for a test site (example.com, .org or .net). Nothing else leaves your PC.\r\n\r\n"
                + "WHERE IT SAVES\r\n7 days of numbers and sentences, on this PC only:\r\n" + eng.Store.Dir;
            using (var f = new TextWin("What can't it see?", o, false)) f.ShowDialog(this);
        }
    }

    class TextWin : Form
    {
        readonly TextBox box;
        public TextWin(string title, string text, bool report)
        {
            Text = "Lag-E: " + title; BackColor = Look.Night; ForeColor = Look.Cream; Font = Look.Text; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Look.P(report ? 700 : 560), Look.P(440)); Padding = new Padding(Look.P(12));
            box = new TextBox { Multiline = true, ReadOnly = !report, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = Look.Panel, ForeColor = Look.Cream, BorderStyle = BorderStyle.None, Text = text, Font = new Font("Segoe UI", 10f) };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, Look.P(10), 0, 0) };
            if (report)
            {
                bar.Controls.Add(Look.Btn("Copy", (s, e) => { try { Clipboard.SetText(box.Text); ((Button)s).Text = "Copied!"; } catch { ((Button)s).Text = "Couldn't copy, try again"; } }, true));
                bar.Controls.Add(Look.Btn("Save as a file", (s, e) =>
                {
                    using (var d = new SaveFileDialog { FileName = "Lag-E report.txt", Filter = "Text|*.txt" })
                        if (d.ShowDialog(this) == DialogResult.OK) try { File.WriteAllText(d.FileName, box.Text); } catch (Exception x) { MessageBox.Show(this, x.Message); }
                }));
            }
            bar.Controls.Add(Look.Btn("Close", (s, e) => Close()));
            Controls.Add(box); Controls.Add(bar);
            Shown += (s, e) => { box.SelectionStart = 0; box.SelectionLength = 0; };
        }
    }
}
