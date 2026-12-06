using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const int Workers = 256;
int[] Rates = [7_500, 5_000, 3_000, 2_000, 1_500, 1_200, 1_000, 900, 800, 750];
const long BudgetUs = 100_000;

const long Validate = 1_000, RiskReserve = 1_000, Journal = 6_000, Send = 3_000;
const long ReportDb = 20_000, Email = 60_000, Analytics = 10_000;
const long Enqueue = 2_000;
const int SlowPathWorkers = 64;

var times = Arrivals(Rates);
Console.WriteLine($"The open: {times.Count:N0} orders in the first 10 seconds ({Rates[0]:N0} in the first), {Workers} workers");
Console.WriteLine();

var (answer, toExchange) = EverythingInline(times);
Console.WriteLine($"1. everything on the order path ({Ms(Validate + RiskReserve + Journal + ReportDb + Send + Email + Analytics)} of work per order)");
Console.WriteLine(Line("tap to \"accepted\"", answer));
Console.WriteLine(Line("tap to the exchange", toExchange));
Console.WriteLine($"  slowest order reached the exchange after {Secs(toExchange.Max())}");
Console.WriteLine();

(answer, toExchange) = QueueEverything(times);
Console.WriteLine("2. put the orders on a queue, answer \"received\"");
Console.WriteLine(Line("tap to \"received\"", answer));
Console.WriteLine(Line("tap to the exchange", toExchange));
Console.WriteLine($"  slowest order reached the exchange after {Secs(toExchange.Max())}");
Console.WriteLine();

var (ans3, toEx3, email, _) = CriticalPathOnly(times, Journal, null);
Console.WriteLine($"3. critical path only ({Ms(Validate + RiskReserve + Journal + Send)}), the rest from the journal afterwards");
Console.WriteLine(Line("tap to \"accepted\"", ans3));
Console.WriteLine(Line("tap to the exchange", toEx3));
Console.WriteLine($"  confirmation emails: p50 {Secs(Pct(email, 50))} after the tap, p99 {Secs(Pct(email, 99))}, and nobody minds");
Console.WriteLine();

const long slowJournal = 40_000;
Console.WriteLine("4. the same fix on a bad second: the journal's replica slows to 40 ms");
var (ans4, _, _, _) = CriticalPathOnly(times, slowJournal, null);
Console.WriteLine(Line("no deadline", ans4));
var (ans5, _, _, rejected) = CriticalPathOnly(times, slowJournal, BudgetUs);
Console.WriteLine(Line("100 ms deadline, accepted", ans5));
Console.WriteLine($"  rejected fast (\"market busy, try again\"): {rejected:N0} of {times.Count:N0}, each answered in {Ms(Validate)}");

static List<long> Arrivals(int[] rates)
{
    var times = new List<long>();
    for (int second = 0; second < rates.Length; second++)
        for (long j = 0; j < rates[second]; j++)
            times.Add(second * 1_000_000L + j * 1_000_000 / rates[second]);
    return times;
}

static string Ms(long us) => $"{(us + 500) / 1000:N0} ms";

static string Secs(long us)
{
    long tenths = (us + 50_000) / 100_000;
    return $"{tenths / 10}.{tenths % 10} s";
}

static long Pct(List<long> values, int p)
{
    var ordered = values.OrderBy(v => v).ToList();
    return ordered[(p * ordered.Count + 99) / 100 - 1];
}

static List<long> RunWorkers(List<long> times, long serviceUs, int workers)
{
    var free = new PriorityQueue<long, long>();
    for (int i = 0; i < workers; i++) free.Enqueue(0, 0);
    var starts = new List<long>();
    foreach (var t in times)
    {
        long earliest = free.Dequeue();
        long start = Math.Max(t, earliest);
        free.Enqueue(start + serviceUs, start + serviceUs);
        starts.Add(start);
    }
    return starts;
}

static (List<long> answer, List<long> toExchange) EverythingInline(List<long> times)
{
    long service = Validate + RiskReserve + Journal + ReportDb + Send + Email + Analytics;
    var starts = RunWorkers(times, service, Workers);
    var answer = starts.Select((s, i) => s + service - times[i]).ToList();
    var toExchange = starts.Select((s, i) => s + Validate + RiskReserve + Journal + ReportDb + Send - times[i]).ToList();
    return (answer, toExchange);
}

static (List<long> answer, List<long> toExchange) QueueEverything(List<long> times)
{
    var answer = times.Select(_ => Enqueue).ToList();
    long service = Validate + RiskReserve + Journal + ReportDb + Send + Email + Analytics;
    var starts = RunWorkers(times.Select(t => t + Enqueue).ToList(), service, Workers);
    var toExchange = starts.Select((s, i) => s + Validate + RiskReserve + Journal + ReportDb + Send - times[i]).ToList();
    return (answer, toExchange);
}

static (List<long> answer, List<long> toExchange, List<long> emailAfterTap, int rejected) CriticalPathOnly(
    List<long> times, long journal, long? deadline)
{
    long service = Validate + RiskReserve + journal + Send;
    var free = new PriorityQueue<long, long>();
    for (int i = 0; i < Workers; i++) free.Enqueue(0, 0);
    var answer = new List<long>();
    var toExchange = new List<long>();
    var acceptedAt = new List<long>();
    int rejected = 0;
    foreach (var t in times)
    {
        long earliest = free.Peek();
        long start = Math.Max(t, earliest);
        if (deadline is long d && start + service - t > d)
        {
            rejected++;
            continue;
        }
        free.DequeueEnqueue(start + service, start + service);
        answer.Add(start + service - t);
        toExchange.Add(start + service - t);
        acceptedAt.Add(start + service);
    }
    var slow = RunWorkers(acceptedAt, ReportDb + Email + Analytics, SlowPathWorkers);
    var emailAfterTap = slow.Select((s, i) => s + ReportDb + Email - (acceptedAt[i] - service)).ToList();
    return (answer, toExchange, emailAfterTap, rejected);
}

static string Line(string label, List<long> values)
{
    int late = values.Count(v => v > BudgetUs);
    return $"  {label,-26}p50 {Ms(Pct(values, 50)),9}   p99 {Ms(Pct(values, 99)),9}   over 100 ms: {late:N0}";
}
