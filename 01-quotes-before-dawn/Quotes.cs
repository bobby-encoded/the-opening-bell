using System.Globalization;
using Books = System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, System.Collections.Generic.SortedDictionary<long, long>>>;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string[] Symbols = ["LDLM", "KTWK", "XNAM"];
const int Messages = 2_000;
const int SecondsPerMessage = 6;
const int Lost = 600;
const int Duplicate = 1_200;
const int SnapshotDelay = 4;
const int CollarPct = 5;

var (feed, truth, history) = MakeFeed();
Console.WriteLine($"A toy feed for {Symbols.Length} symbols: {Messages:N0} messages from {Clock(0)[..^3]} to {Clock(Messages)[..^3]}, " +
                  $"one every {SecondsPerMessage} seconds");
Console.WriteLine($"Message {Lost} ({Clock(Lost)}) is lost on the way. It removed LDLM's $38.10 ask when the results came out.");
Console.WriteLine();

Console.WriteLine("1. apply every message that arrives");
var books = ApplyEverything(feed);
int n = Show(books, truth);
Console.WriteLine($"  books that match the exchange at {Clock(Messages)}: {n} of {Symbols.Length}, and no alert fired");
Console.WriteLine($"  maya's buy 40 LDLM at $41.20, {CollarPct}% price check: {CollarCheck(books, 4120)}");
Console.WriteLine();

Console.WriteLine("2. check sequence numbers, recover from a snapshot");
(books, var events) = ApplyWithRecovery(feed, history);
foreach (var e in events) Console.WriteLine(e);
n = Show(books, truth);
Console.WriteLine($"  books that match the exchange at {Clock(Messages)}: {n} of {Symbols.Length}");
Console.WriteLine($"  maya's buy 40 LDLM at $41.20, {CollarPct}% price check: {CollarCheck(books, 4120)}");

static string Money(long cents) => $"${cents / 100}.{cents % 100:D2}";

static string Clock(int seq)
{
    int t = 6 * 3600 + seq * SecondsPerMessage;
    return $"{t / 3600}:{t % 3600 / 60:D2}:{t % 60:D2}";
}

static Books OpeningBooks() => new()
{
    ["LDLM"] = new() { ["bid"] = new() { [3800] = 500 }, ["ask"] = new() { [3810] = 400 } },
    ["KTWK"] = new() { ["bid"] = new() { [1885] = 300 }, ["ask"] = new() { [1890] = 300 } },
    ["XNAM"] = new() { ["bid"] = new() { [5230] = 900 }, ["ask"] = new() { [5232] = 800 } },
};

static Books CopyBooks(Books books) =>
    books.ToDictionary(s => s.Key, s => s.Value.ToDictionary(side => side.Key, side => new SortedDictionary<long, long>(side.Value)));

static long Best(Dictionary<string, SortedDictionary<long, long>> book, string side) =>
    side == "bid" ? book[side].Keys.Last() : book[side].Keys.First();

static void Apply(Books books, Msg msg)
{
    if (msg.Qty == 0) books[msg.Symbol][msg.Side].Remove(msg.Price);
    else books[msg.Symbol][msg.Side][msg.Price] = msg.Qty;
}

static (List<Msg> feed, Books truth, Dictionary<int, Books> history) MakeFeed()
{
    string[] symbols = ["LDLM", "KTWK", "XNAM"];
    var scripted = new Dictionary<int, (string, string, long, long)>
    {
        [600] = ("LDLM", "ask", 3810, 0),
        [601] = ("LDLM", "ask", 4115, 500),
        [602] = ("LDLM", "bid", 3800, 0),
        [603] = ("LDLM", "bid", 4100, 600),
    };
    var books = OpeningBooks();
    var history = new Dictionary<int, Books>();
    var feed = new List<Msg>();
    long x = 20250801;
    for (int seq = 1; seq <= Messages; seq++)
    {
        (string symbol, string side, long price, long qty) body;
        if (scripted.TryGetValue(seq, out var s)) body = s;
        else
        {
            x = (x * 1103515245 + 12345) % 2147483648;
            string symbol = symbols[x % 3];
            string side = (x >> 8) % 2 == 0 ? "bid" : "ask";
            long qty = 100 + (x >> 16) % 20 * 100;
            body = (symbol, side, Best(books[symbol], side), qty);
        }
        var msg = new Msg(seq, body.symbol, body.side, body.price, body.qty);
        Apply(books, msg);
        history[seq] = CopyBooks(books);
        feed.Add(msg);
        if (seq == Duplicate) feed.Add(msg);
    }
    return (feed, books, history);
}

static Books ApplyEverything(List<Msg> feed)
{
    var books = OpeningBooks();
    foreach (var msg in feed)
    {
        if (msg.Seq == Lost) continue;
        Apply(books, msg);
    }
    return books;
}

static (Books books, List<string> events) ApplyWithRecovery(List<Msg> feed, Dictionary<int, Books> history)
{
    var books = OpeningBooks();
    int expected = 1, staleSince = 0, snapshotDue = 0;
    bool stale = false;
    var buffered = new List<Msg>();
    var events = new List<string>();
    foreach (var msg in feed)
    {
        int seq = msg.Seq;
        if (seq == Lost) continue;
        if (stale)
        {
            buffered.Add(msg);
            if (seq == snapshotDue)
            {
                int asOf = seq - 1;
                books = CopyBooks(history[asOf]);
                var replay = buffered.Where(m => m.Seq > asOf).ToList();
                foreach (var m in replay) Apply(books, m);
                events.Add($"  {Clock(seq)}  snapshot as of message {asOf:N0} arrives; " +
                           $"{replay.Count} buffered message replayed after it; channel live again");
                events.Add($"  stale for {(seq - staleSince) * SecondsPerMessage} seconds: " +
                           "quotes shown as stale, market orders paused");
                stale = false; buffered.Clear(); expected = seq + 1;
            }
            continue;
        }
        if (seq < expected)
        {
            events.Add($"  {Clock(seq)}  message {seq:N0} arrived twice; the second copy is ignored");
            continue;
        }
        if (seq > expected)
        {
            events.Add($"  {Clock(seq)}  expected message {expected:N0}, got {seq:N0}: gap, channel marked stale");
            stale = true; staleSince = seq; snapshotDue = seq + SnapshotDelay;
            buffered.Add(msg);
            continue;
        }
        Apply(books, msg);
        expected = seq + 1;
    }
    return (books, events);
}

int Show(Books books, Books truth)
{
    foreach (var s in Symbols)
    {
        var b = books[s];
        long bid = Best(b, "bid"), ask = Best(b, "ask");
        string flag = bid > ask ? "   <- crossed: the bid is above the ask" : "";
        string line = $"  {s}  bid {Money(bid)} x {b["bid"][bid],-5}  ask {Money(ask)} x {b["ask"][ask],-5}{flag}";
        Console.WriteLine(line.TrimEnd());
    }
    return Symbols.Count(s => Same(books[s], truth[s]));
}

static bool Same(Dictionary<string, SortedDictionary<long, long>> a, Dictionary<string, SortedDictionary<long, long>> b) =>
    a.All(side => side.Value.Count == b[side.Key].Count && side.Value.All(l => b[side.Key].TryGetValue(l.Key, out var q) && q == l.Value));

static string CollarCheck(Books books, long limit)
{
    long ask = Best(books["LDLM"], "ask");
    long tenths = ((limit - ask) * 1000 * 2 + ask) / (ask * 2);
    string verdict = tenths > CollarPct * 10 ? "rejected, too far from the market" : "accepted";
    return $"{verdict} ({tenths / 10}.{tenths % 10}% above the ${ask / 100}.{ask % 100:D2} ask)";
}

record Msg(int Seq, string Symbol, string Side, long Price, long Qty);
