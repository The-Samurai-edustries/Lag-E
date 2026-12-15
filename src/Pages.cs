// The Week and Gamer tabs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace LagE
{
    class WeekPage : TableLayoutPanel
    {
        public const int Split = 6;      // a night ends at 6 AM (Bard's pick, 2026-12-14)
        static readonly Color[] GroupColor = { Color.FromArgb(217, 89, 38), Color.FromArgb(57, 135, 229), Color.FromArgb(25, 158, 112), Color.FromArgb(155, 111, 224), Color.FromArgb(140, 138, 168) };
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        readonly Engine eng;
        readonly Canvas canvas = new Canvas { BackColor = Look.Panel };
        readonly Label summary = new Label { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Look.Cream, Font = Look.Text, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        List<Night> nights = new List<Night>();
        DateTime built = DateTime.MinValue;
        Point mouse = new Point(-1, -1);
        Rectangle grid;

        public WeekPage(Engine e)
        {
            eng = e;
            Dock = DockStyle.Fill; ColumnCount = 2; RowCount = 2; Margin = new Padding(0); BackColor = Look.Night;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            RowStyles.Add(new RowStyle(SizeType.Absolute, Look.P(52))); RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var btn = Look.Btn("Copy for an internet company complaint", (s, x) => Complaint(), true);
            btn.Anchor = AnchorStyles.Right; btn.Margin = new Padding(Look.P(10), 0, 0, 0);
            Controls.Add(summary, 0, 0); Controls.Add(btn, 1, 0);
            Controls.Add(canvas, 0, 1); SetColumnSpan(canvas, 2);
            canvas.Draw = Draw;
            canvas.MouseMove += (s, x) => { mouse = x.Location; canvas.Invalidate(); };
            canvas.MouseLeave += (s, x) => { mouse = new Point(-1, -1); canvas.Invalidate(); };
        }

        // Rebuilding a week of rows every second would be wasteful: once a minute, or when shown.
        public void Refresh(bool force)
        {
            if (!force && (DateTime.Now - built).TotalSeconds < 60) return;
            built = DateTime.Now;
            lock (eng.Gate) nights = Week.Build(eng.Det.Events.ToList(), eng.Store.Minutes, DateTime.Now, Split);
            summary.Text = Week.Summary(nights);
            canvas.Invalidate();
        }

        void Complaint()
        {
            string t;
            lock (eng.Gate) t = Week.Complaint(nights, eng.Det.Events.ToList(), Split);
            t = Store.Scrub(t, Environment.UserName, Environment.MachineName, Environment.UserDomainName);
            using (var f = new TextWin("For your internet company", t, true)) f.ShowDialog(FindForm());
        }

        static string Hr(int h) { h = (h + 24) % 24; return (h % 12 == 0 ? 12 : h % 12) + (h < 12 ? "a" : "p"); }

        void Draw(Graphics g, Rectangle r)
        {
            g.SmoothingMode = SmoothingMode.None;
            int pad = Look.P(12), rowH = 0;
            int leftW = (int)(r.Width * 0.52);
            // legend
            int lx = pad, ly = Look.P(27);
            Look.T(g, "SLOW MOMENTS EACH NIGHT (6 AM to 6 AM)", Look.Small, Look.Lilac, new Rectangle(pad, Look.P(6), leftW, Look.P(18)));
            for (int i = 0; i < Week.Groups.Length; i++)
            {
                var sz = TextRenderer.MeasureText(Week.Groups[i], Look.Small);
                if (lx + Look.P(18) + sz.Width > leftW && lx > pad) { lx = pad; ly += Look.P(18); }
                using (var b = new SolidBrush(GroupColor[i])) g.FillRectangle(b, lx, ly + Look.P(3), Look.P(12), Look.P(12));
                Look.T(g, Week.Groups[i], Look.Small, Look.Soft, new Rectangle(lx + Look.P(16), ly, sz.Width + 4, Look.P(18)));
                lx += Look.P(28) + sz.Width;
            }
            int top = ly + Look.P(25), max = Math.Max(1, nights.Count == 0 ? 1 : nights.Max(n => n.Count));
            rowH = Math.Max(Look.P(20), (r.Height - top - Look.P(22)) / 7);
            bool roomy = rowH >= Look.P(36);     // too small for a detail line: it shows on hover instead
            int labelW = Look.P(84), barW = leftW - labelW - pad * 2;
            string tip = null;
            for (int i = 0; i < nights.Count; i++)
            {
                var n = nights[nights.Count - 1 - i];      // newest on top
                int y = top + i * rowH;
                Look.T(g, i == 0 ? "Tonight" : n.Day.ToString("ddd MMM d", C), Look.Bold, Look.Cream, new Rectangle(pad, y, labelW, Look.P(20)));
                int x = pad + labelW;
                for (int k = 0; k < Week.Groups.Length; k++)
                {
                    int w = (int)Math.Round(barW * (double)n.ByGroup[k] / max);
                    if (w <= 0) continue;
                    var cell = new Rectangle(x, y + Look.P(3), Math.Max(2, w - 2), Look.P(14));
                    using (var b = new SolidBrush(GroupColor[k])) g.FillRectangle(b, cell);
                    if (cell.Contains(mouse)) tip = n.ByGroup[k] + " x " + Week.Groups[k].ToLowerInvariant();
                    x += w;
                }
                string line = n.Count == 0 ? (n.Watched == 0 ? "Lag-E wasn't open" : "No slow moments") :
                    n.Count + " slow · " + Math.Round(n.SlowMinutes) + " min" + (n.WorstPing >= 0 ? " · worst " + n.WorstPing + " ms at " + n.WorstAt.ToString("h:mm tt", C) : "") + " · " + n.LostSeconds + " s lost";
                if (n.Count > 0) Look.T(g, n.Count.ToString(), Look.Small, Look.Cream, new Rectangle(x + Look.P(4), y, Look.P(40), Look.P(20)));
                if (roomy) Look.T(g, line, Look.Small, Look.Soft, new Rectangle(pad + labelW, y + Look.P(17), barW + Look.P(30), Look.P(18)));
                else if (new Rectangle(pad, y, leftW, rowH).Contains(mouse) && tip == null) tip = line;
            }

            // hours: 7 nights x 24 hours, 6 AM on the left
            int gx = leftW + Look.P(20), gw = r.Width - gx - pad;
            Look.T(g, "WHEN (slow moments per hour, darker = more)", Look.Small, Look.Lilac, new Rectangle(gx, Look.P(6), gw, Look.P(18)));
            int cw = Math.Max(4, gw / 24);
            grid = new Rectangle(gx, top, cw * 24, rowH * 7);
            int hmax = Math.Max(1, nights.Count == 0 ? 1 : nights.Max(n => n.ByHour.Max()));
            for (int i = 0; i < nights.Count; i++)
            {
                var n = nights[nights.Count - 1 - i];
                for (int c = 0; c < 24; c++)
                {
                    int h = (c + Split) % 24, v = n.ByHour[h];
                    var cell = new Rectangle(gx + c * cw, top + i * rowH + Look.P(2), cw - 2, rowH - Look.P(8));
                    int a = v == 0 ? 0 : 60 + (int)(195.0 * v / hmax);
                    using (var b = new SolidBrush(v == 0 ? Color.FromArgb(36, 34, 70) : Color.FromArgb(a, 217, 89, 38))) g.FillRectangle(b, cell);
                    if (cell.Contains(mouse)) tip = (i == 0 ? "Tonight" : n.Day.ToString("ddd", C)) + " " + Hr(h) + " to " + Hr(h + 1) + ": " + v + " slow";
                }
            }
            for (int c = 0; c < 24; c += 3)
                Look.T(g, Hr(c + Split), Look.Small, Look.Soft, new Rectangle(gx + c * cw - Look.P(4), top + 7 * rowH, Look.P(40), Look.P(18)));

            if (tip != null)
            {
                var sz = TextRenderer.MeasureText(tip, Look.Small);
                int tx = Math.Min(mouse.X + Look.P(12), r.Width - sz.Width - Look.P(16)), ty = mouse.Y + Look.P(14);
                using (var b = new SolidBrush(Look.Night)) g.FillRectangle(b, tx, ty, sz.Width + Look.P(12), sz.Height + Look.P(8));
                using (var p = new Pen(Look.Lilac)) g.DrawRectangle(p, tx, ty, sz.Width + Look.P(12), sz.Height + Look.P(8));
                Look.T(g, tip, Look.Small, Look.Cream, new Rectangle(tx + Look.P(6), ty + Look.P(4), sz.Width + 4, sz.Height));
            }
        }
    }

    class GamerPage : Canvas
    {
        readonly Engine eng;
        public GamerPage(Engine e) { eng = e; BackColor = Look.Panel; Draw = DrawPage; }

        void DrawPage(Graphics g, Rectangle r)
        {
            int pad = Look.P(14);
            var regions = eng.GameRegions;
            int best = -1, bestMs = int.MaxValue;
            for (int i = 0; i < regions.Count; i++)
            {
                int u, w, l, j; Games.Stats(regions[i].Window(60), out u, out w, out l, out j);
                if (u >= 0 && u < bestMs) { bestMs = u; best = i; }
            }
            int net; lock (eng.Gate) net = eng.Det.Base;
            string head = best < 0 ? "Waiting for Fortnite's servers to answer..." : "Fortnite: " + regions[best].Region + " is your closest region (" + bestMs + " ms)." + (net >= 0 ? " Your line on its own: about " + net + " ms." : "");
            Look.T(g, head, Look.Bold, Look.Cream, new Rectangle(pad, Look.P(8), r.Width - 2 * pad, Look.P(22)));
            Look.T(g, "One tiny ping a second to Epic's ping servers. Your actual match server can be a different one.", Look.Small, Look.Soft, new Rectangle(pad, Look.P(30), r.Width - 2 * pad, Look.P(18)));

            int top = Look.P(56), h = Math.Max(Look.P(70), (r.Height - top - pad) / Math.Max(1, regions.Count));
            int infoW = Look.P(360), gx = pad + infoW, gw = r.Width - gx - pad;
            // one scale for every region, so they can be compared at a glance
            int top5 = regions.SelectMany(x => x.Window(300)).Where(x => x >= 0).DefaultIfEmpty(40).Max();
            double scale = top5 <= 40 ? 50 : top5 <= 80 ? 100 : top5 <= 160 ? 200 : top5 <= 400 ? 500 : 1000;
            for (int i = 0; i < regions.Count; i++)
            {
                var reg = regions[i]; int y = top + i * h;
                int[] five = reg.Window(300), one = reg.Window(60);
                int u, w, l, j; Games.Stats(one, out u, out w, out l, out j);
                int now = one.Length > 0 ? one[one.Length - 1] : -2;
                using (var p = new Pen(Look.Line)) g.DrawLine(p, pad, y, r.Width - pad, y);
                Look.T(g, reg.Game + " " + reg.Region, Look.Bold, Look.Lilac, new Rectangle(pad, y + Look.P(8), infoW, Look.P(20)));
                Look.T(g, now >= 0 ? now + " ms" : now == -1 ? "lost" : "-", Look.Big, now == -1 ? Look.Bad : Look.Cream, new Rectangle(pad, y + Look.P(28), Look.P(130), Look.P(36)));
                Look.T(g, "Last minute: usual " + (u >= 0 ? u + " ms" : "-") + ", worst " + (w >= 0 ? w + " ms" : "-"), Look.Small, Look.Soft, new Rectangle(pad + Look.P(120), y + Look.P(30), infoW - Look.P(124), Look.P(17)));
                Look.T(g, "Lost " + l + " of " + one.Length + ", jumps by " + (j >= 0 ? j + " ms" : "-"), Look.Small, l > 0 ? Look.Bad : Look.Soft, new Rectangle(pad + Look.P(120), y + Look.P(47), infoW - Look.P(124), Look.P(17)));
                // last 5 minutes, newest at the right
                var box = new Rectangle(gx, y + Look.P(22), gw, h - Look.P(46));
                using (var p = new Pen(Look.Line)) { g.DrawLine(p, box.Left, box.Bottom, box.Right, box.Bottom); g.DrawLine(p, box.Left, box.Top, box.Right, box.Top); }
                Look.T(g, scale + " ms", Look.Small, Look.Soft, new Rectangle(box.Right - Look.P(60), box.Top - Look.P(17), Look.P(60), Look.P(16)), TextFormatFlags.Right);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var pts = new List<PointF>();
                Action flush = () => { if (pts.Count >= 2) using (var pen = new Pen(Look.Ping, 2f * Look.S)) g.DrawLines(pen, pts.ToArray()); pts.Clear(); };
                for (int k = 0; k < five.Length; k++)
                {
                    float x = box.Right - (five.Length - 1 - k) * (box.Width / 300f);
                    if (five[k] < 0) { flush(); using (var b = new SolidBrush(Look.Bad)) g.FillRectangle(b, x - 1, box.Bottom - Look.P(8), 3, Look.P(8)); continue; }
                    pts.Add(new PointF(x, box.Bottom - (float)(Math.Min(1, five[k] / scale) * box.Height)));
                }
                flush();
                g.SmoothingMode = SmoothingMode.None;
                Look.T(g, "5 min ago", Look.Small, Look.Soft, new Rectangle(box.Left, box.Bottom + Look.P(2), Look.P(80), Look.P(16)));
                Look.T(g, "now", Look.Small, Look.Soft, new Rectangle(box.Right - Look.P(40), box.Bottom + Look.P(2), Look.P(40), Look.P(16)), TextFormatFlags.Right);
            }
        }
    }
}
