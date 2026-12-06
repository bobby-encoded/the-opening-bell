using System.Globalization;
using System.Threading.Channels;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const long Cash = 2_000_00;

long[] maya = [1_648_00, 1_000_00];

var (n, left) = CheckThenHold(maya);
Console.WriteLine("maya's two orders, $2,000 in a cash account");
Console.WriteLine($"  check, then hold:  {n} of 2 accepted, available after: {Money(left)}");
var (n2, left2, results) = await OneWriter(maya);
Console.WriteLine($"  one writer:        {n2} of 2 accepted, available after: {Money(left2)}");
Console.WriteLine($"                     the plan's order: {results[1]}");
Console.WriteLine();

long[] burst = Enumerable.Repeat(500_00L, 10).ToArray();
(n, left) = CheckThenHold(burst);
Console.WriteLine("ten $500 orders at the same moment");
Console.WriteLine($"  check, then hold:  {n} of 10 accepted, available after: {Money(left)}");
(n2, left2, _) = await OneWriter(burst);
Console.WriteLine($"  one writer:        {n2} of 10 accepted, available after: {Money(left2)}");

static string Money(long cents) => (cents < 0 ? "-" : "") + $"${Math.Abs(cents) / 100.0:N2}";

static (int accepted, long available) CheckThenHold(long[] costs)
{
    long reserved = 0;
    var barrier = new Barrier(costs.Length);
    var writeLock = new object();
    int accepted = 0;

    var threads = costs.Select(cost => new Thread(() =>
    {
        long available = Cash - Interlocked.Read(ref reserved);
        barrier.SignalAndWait();
        if (available >= cost)
        {
            lock (writeLock)
            {
                reserved += cost;
                accepted++;
            }
        }
    })).ToList();
    threads.ForEach(t => t.Start());
    threads.ForEach(t => t.Join());
    return (accepted, Cash - reserved);
}

static async Task<(int accepted, long available, List<string> results)> OneWriter(long[] costs)
{
    var writer = new AccountWriter(Cash);
    var results = new List<string>();
    foreach (var cost in costs) results.Add(await writer.Submit(cost));
    return (results.Count(r => r == "accepted"), writer.Cash - writer.Reserved, results);
}

class AccountWriter
{
    public readonly long Cash;
    public long Reserved;
    readonly Channel<(long cost, TaskCompletionSource<string> reply)> inbox =
        Channel.CreateUnbounded<(long, TaskCompletionSource<string>)>(new UnboundedChannelOptions { SingleReader = true });

    public AccountWriter(long cash)
    {
        Cash = cash;
        _ = Task.Run(Run);
    }

    public Task<string> Submit(long cost)
    {
        var reply = new TaskCompletionSource<string>();
        inbox.Writer.TryWrite((cost, reply));
        return reply.Task;
    }

    async Task Run()
    {
        await foreach (var (cost, reply) in inbox.Reader.ReadAllAsync())
        {
            if (Cash - Reserved >= cost)
            {
                Reserved += cost;
                reply.SetResult("accepted");
            }
            else
            {
                reply.SetResult("rejected: insufficient buying power");
            }
        }
    }
}
