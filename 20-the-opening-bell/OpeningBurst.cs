using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine("partition 17, 9:30:00 to 9:30:30, one writer at 500 orders a second");
Console.WriteLine($"  {"",-28}{"accepted",9}{"busy",7}{"limited",9}{"p99 wait",11}{"worst",11}{"leo cancel",11}");
var first = Burst.Run();
Show("one queue (as it ran)", first);
Show("+ split partitions at 9:00", Burst.Run(split: true));
Show("+ per-account rate limit", Burst.Run(split: true, rateLimit: true));
Show("+ admission control", Burst.Run(split: true, rateLimit: true, admission: true));
Show("+ cancels first", Burst.Run(split: true, rateLimit: true, admission: true, cancelsFirst: true));
Console.WriteLine();
Console.WriteLine($"CPU autoscaler: new servers ready at {Burst.AutoscalerReady}; partition 17 had drained by {Burst.Clock(first.LastDone)}");

static void Show(string label, Result r) =>
    Console.WriteLine($"  {label,-28}{r.Accepted,9:N0}{r.Busy,7:N0}{r.Limited,9:N0}{r.P99,8:N0} ms{r.Worst,8:N0} ms{r.Leo,8:N0} ms");

record Result(int Accepted, int Busy, int Limited, int P99, int Worst, int Leo, int LastDone);

static class Burst
{
    const int ServiceMs = 2;
    static readonly int[] CustomersPerSecond =
        [1_400, 1_000, 700, .. Enumerable.Repeat(500, 7), .. Enumerable.Repeat(150, 20)];
    static readonly int[] ScriptPerSecond = Enumerable.Repeat(400, 20).ToArray();
    const int LeoCancelAt = 1_000;
    const int RatePerSecond = 10, BurstSize = 20;
    const int BudgetMs = 50;
    public const string AutoscalerReady = "9:35:40";

    record Arrival(int T, int Who, string Account, string Kind);
    record Waiting(int Arrived, string Account, string Kind);

    static IEnumerable<int> Spread(int[] perSecond)
    {
        for (int second = 0; second < perSecond.Length; second++)
            for (int i = 0; i < perSecond[second]; i++)
                yield return second * 1_000 + (i * 1_000) / perSecond[second];
    }

    static List<Arrival> Arrivals(bool splitBeforeOpen)
    {
        var customers = splitBeforeOpen ? CustomersPerSecond.Select(n => n / 2).ToArray() : CustomersPerSecond;
        var events = new List<Arrival>();
        int cid = 0;
        foreach (var t in Spread(customers)) events.Add(new(t, 0, $"C{++cid}", "new"));
        foreach (var t in Spread(ScriptPerSecond)) events.Add(new(t, 1, "TB-3070", "new"));
        events.Add(new(LeoCancelAt, 2, "TB-2002", "cancel"));
        return events.Select((e, i) => (e, i)).OrderBy(x => x.e.T).ThenBy(x => x.e.Who).ThenBy(x => x.i).Select(x => x.e).ToList();
    }

    public static string Clock(int ms) => $"9:30:{ms / 1_000:00}.{ms % 1_000 / 100}";

    public static Result Run(bool split = false, bool rateLimit = false, bool admission = false, bool cancelsFirst = false)
    {
        var events = Arrivals(split);
        var main = new Queue<Waiting>();
        var cancelLane = new Queue<Waiting>();
        var buckets = new Dictionary<string, (long tokens, int last)>();
        int busyUntil = 0, limited = 0, busyRejects = 0, lastDone = 0, leoWait = -1;
        var waits = new List<int>();
        int i = 0, t = 0;
        while (i < events.Count || main.Count > 0 || cancelLane.Count > 0 || busyUntil > t)
        {
            while (i < events.Count && events[i].T == t)
            {
                var e = events[i++];
                if (rateLimit)
                {
                    var (tokens, last) = buckets.TryGetValue(e.Account, out var b) ? b : (BurstSize * 1_000L, t);
                    tokens = Math.Min(BurstSize * 1_000L, tokens + (long)(t - last) * RatePerSecond);
                    if (tokens < 1_000)
                    {
                        buckets[e.Account] = (tokens, t);
                        limited++;
                        continue;
                    }
                    buckets[e.Account] = (tokens - 1_000, t);
                }
                if (e.Kind == "cancel" && cancelsFirst)
                {
                    cancelLane.Enqueue(new(t, e.Account, e.Kind));
                    continue;
                }
                if (admission && e.Kind == "new")
                {
                    int inService = Math.Max(0, busyUntil - t);
                    int expectedWait = inService + main.Count * ServiceMs;
                    if (expectedWait > BudgetMs)
                    {
                        busyRejects++;
                        continue;
                    }
                }
                main.Enqueue(new(t, e.Account, e.Kind));
            }
            if (busyUntil <= t && (cancelLane.Count > 0 || main.Count > 0))
            {
                var next = cancelLane.Count > 0 ? cancelLane.Dequeue() : main.Dequeue();
                int wait = t - next.Arrived;
                if (next.Kind == "cancel") leoWait = wait; else waits.Add(wait);
                busyUntil = t + ServiceMs;
                lastDone = busyUntil;
            }
            t++;
        }
        waits.Sort();
        int p99 = waits[(99 * waits.Count + 99) / 100 - 1];
        return new(waits.Count, busyRejects, limited, p99, waits[^1], leoWait, lastDone);
    }
}
