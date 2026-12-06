using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Part1();
Console.WriteLine();
Part2();

static void Part1()
{
    int qty = 300;
    long limit = 52_4000;
    var book = Venues();
    Console.WriteLine("leo buys 300 XNAM, limit $52.40, at 10:40");
    Console.WriteLine("  venue  ask     shown  fee/share  ask + fee");
    foreach (var v in book)
        Console.WriteLine($"  {v.Name,-5}  {Fmt.Money(v.Ask)}  {v.Size,5}  {Fmt.Money(v.Fee, 4)}    {Fmt.Money(v.CostPerShare, 4)}");
    Console.WriteLine();
    var results = new Dictionary<string, long>();
    IRouter[] strategies = [new ListingOnly(), new LowestAsk(), new BestPrice()];
    foreach (var strategy in strategies)
    {
        var children = strategy.Route(qty, limit, book);
        var (filled, resting, paid) = Execute(children, limit, book);
        results[strategy.Name] = paid;
        Console.WriteLine($"  {strategy.Name,-12} sent {Describe(children),-26} filled {filled,3}, resting {resting,3}, paid {Fmt.Money(paid)}");
    }
    long saved = results["listing only"] - results["best price"];
    Console.WriteLine($"  best price saves {Fmt.Money(saved)} on this order against listing only");

    book = Venues();
    book[1].SessionUp = false;
    var kids = new BestPrice().Route(qty, limit, book);
    var (f, r, p) = Execute(kids, limit, book);
    Console.WriteLine($"  EXB down:    sent {Describe(kids),-26} filled {f,3}, resting {r,3}, paid {Fmt.Money(p)}");
    Console.WriteLine();

    book = Venues();
    string seen = string.Join(" ", book.Select(v => $"{v.Name} {Fmt.Money(v.Ask)[1..]}x{v.Size}"));
    string up = string.Join(" ", book.Where(v => v.SessionUp).Select(v => v.Name));
    Console.WriteLine($"  recorded with the order: strategy=best-price-v1, quotes seen {seen},");
    Console.WriteLine($"                           sessions up {up}, children {Describe(new BestPrice().Route(qty, limit, book))}");
}

static List<Venue> Venues() =>
[
    new("LIST", 52_3400, 500, 30),
    new("EXB", 52_3200, 100, 30),
    new("ATSC", 52_3300, 150, 10),
];

static (int filled, int resting, long paid) Execute(List<(string venue, int qty)> children, long limit, List<Venue> book)
{
    var byName = book.ToDictionary(v => v.Name);
    int filled = 0, resting = 0;
    long paid = 0;
    foreach (var (name, qty) in children)
    {
        var v = byName[name];
        int fill = v.Ask <= limit ? Math.Min(qty, v.Size) : 0;
        filled += fill;
        resting += qty - fill;
        paid += fill * (v.Ask + v.Fee);
    }
    return (filled, resting, paid);
}

static string Describe(List<(string venue, int qty)> children) => string.Join(", ", children.Select(c => $"{c.venue} {c.qty}"));

static void Part2()
{
    var missed = new Dictionary<int, ExecMsg>
    {
        [57] = new("EXB-E-913", "leo", 200, "fill 200 XNAM at $52.40 for leo"),
        [58] = new("EXB-E-914", "other", 0, "new-order ack for another customer"),
    };
    Console.WriteLine("11:02:00 the EXB session drops for 6 seconds; EXB sends seq 57 (leo's 200 fill) and 58 while it's down");

    var s = new Session(expected: 57);
    s.Expected = 1;
    Console.WriteLine("  reset to 1 on logon:  EXB's logon is seq 1, we expect 1: no gap seen");
    s.Receive(1, null);
    Console.WriteLine($"                        leo's order: filled {s.Filled}, open {s.Open}");
    Console.WriteLine("                        11:20 leo cancels the 200: EXB says too late to cancel, already filled");

    s = new Session(expected: 57);
    Console.WriteLine($"  keep the numbers:     {s.Receive(59, null)}");
    foreach (int seq in new[] { 57, 58 })
        Console.WriteLine($"                        {s.Receive(seq, missed[seq], possDup: true)}");
    Console.WriteLine($"                        {s.Receive(57, missed[57], possDup: true)}");
    Console.WriteLine($"                        leo's order: filled {s.Filled}, open {s.Open}");
}

static class Fmt
{
    const long Unit = 10_000;

    public static string Money(long units, int places = 2)
    {
        string sign = units < 0 ? "-" : "";
        units = Math.Abs(units);
        long whole = units / Unit, frac = units % Unit;
        return $"{sign}${whole:N0}.{frac.ToString("D4")[..places]}";
    }
}

class Venue(string name, long ask, int size, long fee)
{
    public string Name = name;
    public long Ask = ask, Fee = fee;
    public int Size = size;
    public bool SessionUp = true;
    public long CostPerShare => Ask + Fee;
}

interface IRouter
{
    string Name { get; }
    List<(string venue, int qty)> Route(int qty, long limit, List<Venue> book);
}

class ListingOnly : IRouter
{
    public string Name => "listing only";
    public List<(string venue, int qty)> Route(int qty, long limit, List<Venue> book) => [("LIST", qty)];
}

class LowestAsk : IRouter
{
    public string Name => "lowest ask";
    public List<(string venue, int qty)> Route(int qty, long limit, List<Venue> book)
    {
        var best = book.OrderBy(v => v.Ask).First();
        return [(best.Name, qty)];
    }
}

class BestPrice : IRouter
{
    public string Name => "best price";
    public List<(string venue, int qty)> Route(int qty, long limit, List<Venue> book)
    {
        var usable = book.Where(v => v.SessionUp && v.Ask <= limit)
                         .OrderBy(v => v.CostPerShare).ThenBy(v => v.Name, StringComparer.Ordinal)
                         .ToList();
        var children = new List<(string venue, int qty)>();
        int left = qty;
        foreach (var v in usable)
        {
            int take = Math.Min(v.Size, left);
            if (take > 0)
            {
                children.Add((v.Name, take));
                left -= take;
            }
        }
        if (left > 0) children.Add(("LIST", left));
        return children;
    }
}

record ExecMsg(string ExecId, string Order, int Qty, string Text);

class Session(int expected)
{
    public int Expected = expected;
    readonly Dictionary<int, ExecMsg?> held = [];
    readonly HashSet<string> seenExecIds = [];
    public int Filled = 100;
    public int Open = 200;

    public string Receive(int seq, ExecMsg? msg, bool possDup = false)
    {
        if (seq < Expected)
            return possDup ? $"seq {seq} again (PossDupFlag=Y): below {Expected}, ignored" : $"seq {seq}: too low, end the session";
        if (seq > Expected)
        {
            held[seq] = msg;
            return $"expected {Expected}, got {seq}: ResendRequest {Expected}-{seq - 1}";
        }
        string line = Apply(seq, msg, possDup);
        while (held.Remove(Expected, out var next)) Apply(Expected, next, false);
        return line;
    }

    string Apply(int seq, ExecMsg? msg, bool possDup)
    {
        Expected = seq + 1;
        if (msg is null) return $"seq {seq}: session message";
        if (!seenExecIds.Add(msg.ExecId)) return $"seq {seq}: {msg.ExecId} already applied";
        if (msg.Order == "leo")
        {
            Filled += msg.Qty;
            Open -= msg.Qty;
        }
        return $"seq {seq}{(possDup ? " (PossDupFlag=Y)" : "")}: {msg.Text}, applied";
    }
}
