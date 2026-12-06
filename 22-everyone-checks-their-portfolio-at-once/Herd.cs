using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine("Thursday 9:30 to 9:45; account service handles 40,000 calls a second; price alerts at 9:31:00");
Console.WriteLine($"  {"",-32}{"peak load",11}{"fell over",11}{"opens failed",14}{"orders failed",15}");
(string, Options)[] morning =
[
    ("in-step retries (as it ran)", new()),
    ("+ bulkhead for orders", new() { Bulkhead = true }),
    ("+ coalescing, 1 call per open", new() { Bulkhead = true, Coalesce = true }),
];
foreach (var (label, opts) in morning)
{
    var r = Herd.Run(opts);
    Console.WriteLine($"  {label,-32}{r.Peak,11:N0}{r.Falls,11}{r.OpensFailed,14:N0}{r.OrdersFailed,15:N0}");
}
Console.WriteLine();
Console.WriteLine("and when it goes down anyway (a bad deploy, 9:33:00 to 9:34:00), with both fixes above:");
Console.WriteLine($"  {"",-32}{"fell over",11}{"opens failed",14}{"read-only",12}{"orders failed",15}");
var baseline = new Options { Bulkhead = true, Coalesce = true, Outage = (180, 240) };
(string, Options)[] deploy =
[
    ("in-step retries", baseline),
    ("+ jittered backoff, 4 tries", baseline with { Jitter = true }),
    ("+ orders don't call it", baseline with { Jitter = true, OrdersUseIt = false }),
    ("+ read-only portfolio", baseline with { Jitter = true, OrdersUseIt = false, ReadOnly = true }),
];
foreach (var (label, opts) in deploy)
{
    var r = Herd.Run(opts);
    Console.WriteLine($"  {label,-32}{r.Falls,11}{r.OpensFailed,14:N0}{r.OpensReadOnly,12:N0}{r.OrdersFailed,15:N0}");
}

record Options
{
    public bool Jitter { get; init; }
    public bool Bulkhead { get; init; }
    public bool Coalesce { get; init; }
    public (int from, int to)? Outage { get; init; }
    public bool OrdersUseIt { get; init; } = true;
    public bool ReadOnly { get; init; }
}

record Result(long Peak, int Falls, long OpensFailed, long OpensReadOnly, long OrdersFailed);

static class Herd
{
    const int End = 900;
    const long Capacity = 40_000;
    const long Orders = 1_500;
    const long AlertOpens = 12_000;

    static long OpensAt(int t) => t < 60 ? 3_000 : t < 65 ? 6_000 + AlertOpens : t < 480 ? 6_000 : 3_000;

    public static Result Run(Options o)
    {
        long callsPerOpen = o.Coalesce ? 1 : 6;
        int maxTries = o.Jitter ? 4 : 20;
        var retries = new long[End + 64, maxTries + 1];
        int downUntil = -1, coldUntil = -1, hotSeconds = 0, falls = 0;
        long peak = 0, opensFailed = 0, opensReadOnly = 0, ordersFailed = 0;
        for (int t = 0; t < End; t++)
        {
            bool forcedDown = o.Outage is { } w && w.from <= t && t < w.to;
            bool up = t >= downUntil && !forcedDown;
            long cap = t < coldUntil ? Capacity * 3 / 4 : Capacity;
            var groups = new List<(int k, long n)> { (1, OpensAt(t)) };
            for (int k = 2; k <= maxTries; k++) groups.Add((k, retries[t, k]));
            long load = groups.Sum(g => g.n) * callsPerOpen;
            if (o.OrdersUseIt && !o.Bulkhead) load += Orders;
            peak = Math.Max(peak, load);
            long okNum, okDen;
            if (!up) (okNum, okDen) = (0, 1);
            else if (load <= cap) (okNum, okDen) = (1, 1);
            else (okNum, okDen) = (cap * cap, load * load);
            if (o.OrdersUseIt)
            {
                if (o.Bulkhead)
                {
                    if (forcedDown) ordersFailed += Orders;
                }
                else ordersFailed += Orders - Orders * okNum / okDen;
            }
            foreach (var (k, n) in groups)
            {
                long failed = n - n * okNum / okDen;
                if (failed == 0) continue;
                if (o.ReadOnly)
                {
                    opensReadOnly += failed;
                    continue;
                }
                if (k >= maxTries) opensFailed += failed;
                else if (o.Jitter)
                {
                    int window = 1 << k;
                    for (int i = 0; i < window; i++)
                        retries[t + 1 + i, k + 1] += failed / window + (i < failed % window ? 1 : 0);
                }
                else retries[t + 1, k + 1] += failed;
            }
            if (up && load > cap * 3 / 2)
            {
                hotSeconds++;
                if (hotSeconds >= 5)
                {
                    falls++;
                    (downUntil, coldUntil, hotSeconds) = (t + 61, t + 91, 0);
                }
            }
            else hotSeconds = 0;
        }
        return new(peak, falls, opensFailed, opensReadOnly, ordersFailed);
    }
}
