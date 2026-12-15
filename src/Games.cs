// Game servers for the Gamer tab. To add a game: one more line in List, with each region's ping address.
// Only addresses the game company runs for pinging (Fortnite's ping-xx hosts answer ping). One tiny ping a second each.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LagE
{
    public sealed class GameRegion
    {
        public string Game, Region, Host;
        public readonly Pinger Ping = new Pinger();
        public readonly List<int> Last = new List<int>();     // ms per second, -1 lost; up to 10 minutes
        public void Add(int ms) { lock (Last) { Last.Add(ms); if (Last.Count > 600) Last.RemoveRange(0, Last.Count - 600); } }
        public int[] Window(int secs) { lock (Last) return Last.Skip(Math.Max(0, Last.Count - secs)).ToArray(); }
    }

    public static class Games
    {
        public static readonly string[][] List =
        {
            new[] { "Fortnite", "NA-East", "ping-nae.ds.on.epicgames.com" },
            new[] { "Fortnite", "NA-Central", "ping-nac.ds.on.epicgames.com" },
            new[] { "Fortnite", "NA-West", "ping-naw.ds.on.epicgames.com" },
            new[] { "Fortnite", "Europe", "ping-eu.ds.on.epicgames.com" },
        };

        public static List<GameRegion> Make(bool europe)
        {
            return List.Where(x => europe || x[1] != "Europe").Select(x => new GameRegion { Game = x[0], Region = x[1], Host = x[2] }).ToList();
        }

        // usual (median), worst, lost, jitter over a window; -1 when nothing answered
        public static void Stats(int[] w, out int usual, out int worst, out int lost, out int jitter)
        {
            var ok = w.Where(x => x >= 0).ToList();
            lost = w.Count(x => x == -1);
            usual = worst = jitter = -1;
            if (ok.Count == 0) return;
            var s = ok.OrderBy(x => x).ToList();
            usual = s[s.Count / 2]; worst = s[s.Count - 1];
            if (ok.Count >= 2) { double j = 0; for (int i = 1; i < ok.Count; i++) j += Math.Abs(ok[i] - ok[i - 1]); jitter = (int)Math.Round(j / (ok.Count - 1)); }
        }
    }
}
