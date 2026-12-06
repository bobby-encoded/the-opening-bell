using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

int total = Sim.Orders().Count(o => o.T >= Sim.PauseStart && o.T < Sim.PauseEnd);
Console.WriteLine($"part 1: KTWK paused 10:41:00 to 10:46:00, {total} market buys arrive during the pause");
var (bounced, queued, late, releaseAt, extra, leo) = Sim.CachedStatusAndQueue();
Console.WriteLine("  status cached for 60 s, queue until the reopen:");
Console.WriteLine($"    sent into the pause, bounced by the exchange: {bounced}");
Console.WriteLine($"    queued until the cache saw the reopen:        {queued} ({late} of them after it had reopened)");
Console.WriteLine($"    all sent at once at:                          {Sim.Clock(10, 41, releaseAt)}");
Console.WriteLine($"    paid {Sim.Money(Sim.ReopenCents)} a share, had seen {Sim.Money(Sim.ShownCents)}:         {Sim.Money(extra)} more in total");
Console.WriteLine($"    leo's 200 shares:                             {Sim.Money(leo * Sim.ReopenCents)} (he saw {Sim.Money(leo * Sim.ShownCents)})");
var (rejected, sent) = Sim.StatusEventAndReject();
Console.WriteLine("  status as an event, reject while halted:");
Console.WriteLine($"    rejected at once with \"KTWK halted\":          {rejected}");
Console.WriteLine("    sent into the pause or queued:                0");
Console.WriteLine($"    sent after the reopen, at the new price:      {sent}");
Console.WriteLine();

Console.WriteLine("part 2: market-wide circuit breakers (S&P 500 drop from yesterday's close)");
foreach (var (drop, hhmm) in new[] { (6.9, 1000), (7.2, 938), (7.6, 1531), (13.4, 1102), (13.1, 1540), (20.1, 1400) })
    Console.WriteLine($"  {drop,4:F1}% at {hhmm / 100,2}:{hhmm % 100:D2}  ->  {Sim.MarketWide(drop, hhmm)}");
Console.WriteLine();

Console.WriteLine("part 3: a market-wide halt reaching 64 account partitions");
var (worst, accepted) = Sim.PartitionLags(pushed: false);
Console.WriteLine($"  each partition refreshes a cached copy: slowest stops after {worst,2} s, {accepted:N0} orders accepted while halted");
(worst, accepted) = Sim.PartitionLags(pushed: true);
Console.WriteLine($"  halt applied as an event:               slowest stops after {worst,2} s, {accepted:N0} orders accepted while halted");

record Order(int T, string Account, long Shares);

static class Sim
{
    public const int PauseStart = 0, PauseEnd = 300;
    public const long ShownCents = 26_95, ReopenCents = 28_58;
    const int CacheRefresh = 60;
    const int LastRefresh = -35;

    public static List<Order> Orders()
    {
        long seed = 21;
        var list = new List<Order>();
        for (int k = 0; k < 110; k++)
        {
            int t = 3 * k;
            string account = t == 30 ? "TB-2002" : $"TB-{7000 + k}";
            long shares;
            if (account == "TB-2002") shares = 200;
            else
            {
                seed = (1103515245L * seed + 12345) % (1L << 31);
                shares = 10 + seed % 191;
            }
            list.Add(new Order(t, account, shares));
        }
        return list;
    }

    public static string Money(long cents) => $"${cents / 100.0:N2}";

    public static string Clock(int h, int m, int t)
    {
        int total = h * 3600 + m * 60 + t;
        return $"{total / 3600}:{total % 3600 / 60:D2}:{total % 60:D2}";
    }

    static int FloorDiv(int a, int b) => (int)Math.Floor((double)a / b);

    public static (int bounced, int queued, int late, int releaseAt, long extra, long leo) CachedStatusAndQueue()
    {
        static int SeenAt(int t) => LastRefresh + FloorDiv(t - LastRefresh, CacheRefresh) * CacheRefresh;

        int bounced = 0;
        var queued = new List<Order>();
        foreach (var o in Orders())
        {
            if (SeenAt(o.T) >= PauseStart && SeenAt(o.T) < PauseEnd)
                queued.Add(o);
            else if (o.T >= PauseStart && o.T < PauseEnd)
                bounced++;
        }

        int releaseAt = SeenAt(PauseEnd) + CacheRefresh;
        var inPause = queued.Where(o => o.T < PauseEnd).ToList();
        long extra = inPause.Sum(o => o.Shares * (ReopenCents - ShownCents));
        long leo = inPause.First(o => o.Account == "TB-2002").Shares;
        return (bounced, queued.Count, queued.Count - inPause.Count, releaseAt, extra, leo);
    }

    public static (int rejected, int sent) StatusEventAndReject()
    {
        var pending = new Queue<(int t, string symbol, string status)>([(PauseStart, "KTWK", "halted"), (PauseEnd, "KTWK", "trading")]);
        var status = new Dictionary<string, string> { ["KTWK"] = "trading" };
        int rejected = 0, sent = 0;
        foreach (var o in Orders())
        {
            while (pending.Count > 0 && pending.Peek().t <= o.T)
            {
                var (_, symbol, next) = pending.Dequeue();
                status[symbol] = next;
            }
            if (status["KTWK"] == "halted") rejected++;
            else sent++;
        }
        return (rejected, sent);
    }

    public static string MarketWide(double dropPct, int hhmm)
    {
        bool before325 = hhmm < 1525;
        if (dropPct >= 20) return "level 3: closed for the rest of the day";
        if (dropPct >= 13) return before325 ? "level 2: halt 15 minutes" : "level 2: after 15:25, no halt";
        if (dropPct >= 7) return before325 ? "level 1: halt 15 minutes" : "level 1: after 15:25, no halt";
        return "no halt";
    }

    public static (int worst, int accepted) PartitionLags(bool pushed)
    {
        var lags = Enumerable.Range(0, 64)
            .Select(i => pushed ? 0 : (CacheRefresh - (i * 37) % CacheRefresh) % CacheRefresh).ToList();
        return (lags.Max(), lags.Sum() * 6);
    }
}
