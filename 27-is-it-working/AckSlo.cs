using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var log = OrderLog();
var sentOrders = log.Where(o => !o.Rejected).ToList();
Console.WriteLine($"10:00-11:30: {log.Count:N0} orders, {sentOrders.Count:N0} accepted and routed\n");

var accept = log.Select(o => o.AcceptMs).OrderBy(x => x).ToList();
long p99 = accept[accept.Count * 99 / 100];
int rejects = log.Count - sentOrders.Count;
int heartbeats = 3 * (End - Start) / 30;
double fast = accept.Count(ms => ms <= 100) * 100.0 / accept.Count;
Console.WriteLine("1. What the dashboard watched");
Console.WriteLine($"  accepted or rejected within 100 ms   {fast:F2}%   p99 {p99} ms");
Console.WriteLine($"  reject rate                          {rejects * 100.0 / log.Count:F2}%   (normal: about 2%)");
Console.WriteLine("  order service errors (5xx)           0");
Console.WriteLine($"  FIX sessions                         3 of 3 logged on, {heartbeats} of {heartbeats} heartbeats on time\n");

Console.WriteLine("2. What customers needed (SLI = orders the venue acknowledged within 1 s; SLO 99.9%)");
foreach (int v in Venues)
{
    var orders = sentOrders.Where(o => o.Venue == v).ToList();
    int good = orders.Count(o => o.AckMs is long a && a <= AckDeadlineMs);
    Console.WriteLine($"  {Names[v],-4}  {orders.Count,7:N0} orders  {orders.Count - good,5:N0} late or missing  {good * 100.0 / orders.Count,7:F2}%");
}
Console.WriteLine("  ATSC, minute by minute:");
for (int minute = StallFrom / 60 - 2; minute < StallTo / 60 + 2; minute++)
{
    var orders = sentOrders.Where(o => o.Venue == 3 && o.SentMs / 60_000 == minute).ToList();
    int bad = orders.Count(o => IsLate(o.AckMs));
    string flag = (long)bad * 10_000 > SloBadPer10K * orders.Count ? "   <- below SLO" : "";
    Console.WriteLine($"    {minute / 60:D2}:{minute % 60:D2}  {orders.Count,4} orders  {bad,4} not acknowledged{flag}");
}
var stuck = sentOrders.Where(o => o.AckMs is null).ToList();
var waited = stuck.Select(o => StallTo * 1000L - o.SentMs).ToList();
Console.WriteLine($"  stuck at the restart: {stuck.Count:N0} orders, oldest {waited.Max() / 1000}s, average {waited.Sum() / waited.Count / 1000}s old\n");

Console.WriteLine("3. Alert rules on the same log");
Console.WriteLine($"  {"rule",-40}{"pages",6}{"false",7}   {"caught the stall",-20}clears");
var never = new bool[End - Start + 1];
Evaluate("order service error rate > 1%", never);
Evaluate("a FIX session logged off", never);

var late = sentOrders.Select(o => (o.SentMs + LateAckSeconds * 1000L, PendingUntil(o.SentMs, o.AckMs))).ToList();
Evaluate($"any order unacknowledged after {LateAckSeconds}s", SecondsWhere(late));

var total = Venues.ToDictionary(v => v, _ => new long[End - Start + 2]);
var badAt = Venues.ToDictionary(v => v, _ => new long[End - Start + 2]);
foreach (var o in sentOrders)
{
    long due = (o.SentMs + AckDeadlineMs + 999) / 1000;
    if (due <= End)
    {
        total[o.Venue][due - Start]++;
        if (IsLate(o.AckMs)) badAt[o.Venue][due - Start]++;
    }
}
var burning = new bool[End - Start + 1];
for (int t = Start; t <= End; t++)
{
    bool hot = false;
    foreach (int v in Venues)
    {
        bool all = true;
        foreach (int window in new[] { 300, 30 })
        {
            int lo = Math.Max(Start, t - window + 1);
            long n = 0, b = 0;
            for (int i = lo; i <= t; i++) { n += total[v][i - Start]; b += badAt[v][i - Start]; }
            all &= n > 0 && b * 10_000 * 10 > PageBurnX10 * SloBadPer10K * n;
        }
        hot |= all;
    }
    burning[t - Start] = hot;
}
Evaluate("ack burn rate, 5 min AND 30 s > 14.4", burning);

var synthetic = new bool[End - Start + 1];
bool failing = false;
for (int t = Start; t <= End; t++)
{
    int sent = t - SyntheticWait;
    if (sent >= Start && sent % SyntheticEvery == SyntheticAt)
    {
        var acks = Venues.Select(v => AckLatency(v, sent * 1000L)).ToArray();
        failing = acks.Any(a => a is null || a > SyntheticWait * 1000);
    }
    synthetic[t - Start] = failing;
}
Evaluate($"synthetic order, no ack in {SyntheticWait}s", synthetic);

var stale = sentOrders.Select(o => (o.SentMs + StaleSeconds * 1000L, PendingUntil(o.SentMs, o.AckMs))).ToList();
Evaluate($"oldest pending order > {StaleSeconds}s", SecondsWhere(stale));

static bool IsLate(long? ack) => ack is null || ack > AckDeadlineMs;

static string Clock(int s) => $"{s / 3600:D2}:{s / 60 % 60:D2}:{s % 60:D2}";

static long? AckLatency(int venue, long sentMs)
{
    if (venue == 3 && StallFrom * 1000L <= sentMs && sentMs < StallTo * 1000L)
        return null;
    if (Rng.Next(20_000) == 0)
        return 2_000 + Rng.Next(2_001);
    return 3 + Rng.Next(38);
}

static List<Order> OrderLog()
{
    var log = new List<Order>();
    for (int second = Start; second < End; second++)
    {
        long count = 40 + Rng.Next(51);
        for (long i = 0; i < count; i++)
        {
            long sent = second * 1000L + Rng.Next(1000);
            long acceptMs = 8 + Rng.Next(50);
            if (Rng.Next(100) < 2)
            {
                log.Add(new Order(sent, 0, acceptMs, null, true));
                continue;
            }
            long roll = Rng.Next(100);
            int venue = roll < 50 ? 1 : roll < 90 ? 2 : 3;
            log.Add(new Order(sent, venue, acceptMs, AckLatency(venue, sent), false));
        }
    }
    return log;
}

static long PendingUntil(long sent, long? ack) => ack is long a ? sent + a : StallTo * 1000L;

static bool[] SecondsWhere(List<(long start, long end)> intervals)
{
    var hit = new bool[End - Start + 1];
    foreach (var (startMs, endMs) in intervals)
    {
        long first = Math.Max(Start, (startMs + 999) / 1000);
        long last = Math.Min(End, (endMs - 1) / 1000);
        for (long t = first; t <= last; t++) hit[t - Start] = true;
    }
    return hit;
}

static void Evaluate(string name, bool[] firing)
{
    int pages = 0, falsePages = 0;
    int? caught = null, clears = null;
    bool was = false;
    for (int t = Start; t <= End; t++)
    {
        bool now = firing[t - Start];
        if (now && !was)
        {
            pages++;
            if (!(StallFrom <= t && t <= StallTo + 60))
                falsePages++;
        }
        if (now && caught is null && t >= StallFrom) caught = t;
        if (!now && was && clears is null && t >= StallTo) clears = t;
        was = now;
    }
    string found = caught is int c ? $"{Clock(c)} (+{c - StallFrom}s)" : "never";
    Console.WriteLine($"  {name,-40}{pages,6}{falsePages,7}   {found,-20}{(clears is int x ? Clock(x) : "-")}");
}

record Order(long SentMs, int Venue, long AcceptMs, long? AckMs, bool Rejected);

static class Rng
{
    static ulong state = 2002;
    public static long Next(long n)
    {
        state = state * 6364136223846793005UL + 1442695040888963407UL;
        return (long)((state >> 33) % (ulong)n);
    }
}

partial class Program
{
    const int Start = 10 * 3600, End = 11 * 3600 + 30 * 60;
    const int StallFrom = 10 * 3600 + 42 * 60, StallTo = 10 * 3600 + 48 * 60;
    static readonly int[] Venues = [1, 2, 3];
    static readonly Dictionary<int, string> Names = new() { [1] = "LIST", [2] = "EXB", [3] = "ATSC" };
    const long AckDeadlineMs = 1_000;
    const long SloBadPer10K = 10;
    const long PageBurnX10 = 144;
    const int SyntheticEvery = 30, SyntheticAt = 15, SyntheticWait = 2;
    const int StaleSeconds = 10;
    const int LateAckSeconds = 2;
}
