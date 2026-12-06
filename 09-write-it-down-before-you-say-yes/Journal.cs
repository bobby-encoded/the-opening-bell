using System.Globalization;
using System.Text;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var liveQuotes = new Dictionary<string, long> { ["KTWK"] = 23_80 };
var laterQuotes = new Dictionary<string, long> { ["KTWK"] = 24_10 };

Ev[] commands =
[
    new("11:46:58.120", "order", "O-7101", "TB-2002", "buy", 50, "XNAM", 52_45),
    new("11:46:58.410", "order", "O-7102", "TB-1001", "sell", 5, "XNAM", 52_45),
    new("11:46:58.902", "fill", "O-7101", Qty: 50, Price: 52_41),
    new("11:46:59.315", "order", "O-7103", "TB-2002", "buy", 100, "KTWK", null),
    new("11:46:59.870", "order", "O-7104", "TB-2002", "buy", 20, "LDLM", 41_50),
    new("11:47:00.240", "order", "O-7105", "TB-1001", "sell", 5, "XNAM", 52_50),
];
var lateFill = new Ev("11:47:52.004", "fill", "O-7104", Qty: 20, Price: 41_45);

Console.WriteLine("partition 17, six events, then a restart at 11:47:00.300");
var (live, journal, _) = JournalFirst(commands.Length);
foreach (var e in journal) Console.WriteLine($"  {e.Seq} {e.T}  {Describe(e)}");
Console.WriteLine();

var (acked, saved, lost, live1, after) = WriteBehind(saveEvery: 4, restartAfter: 6);
var leo = after.Accounts["TB-2002"];
var maya = after.Accounts["TB-1001"];
Console.WriteLine("ack first, save to the database every 4 events");
Console.WriteLine($"  orders acked {acked.Count}, events saved {saved}, lost after the restart: {string.Join(", ", lost)}");
Console.WriteLine($"  leo's cash on hold {Money(leo.HeldCash)} (should be {Money(live1.Accounts["TB-2002"].HeldCash)}),"
                + $" maya's XNAM on hold {maya.HeldShares.GetValueOrDefault("XNAM")} (should be {live1.Accounts["TB-1001"].HeldShares["XNAM"]})");
Console.WriteLine($"  11:47:52 {Apply(after, lateFill)}");
(acked, saved, lost, _, _) = WriteBehind(saveEvery: 2, restartAfter: 5);
Console.WriteLine("ack first, save every 2 events (the first fix), a restart after event 5");
Console.WriteLine($"  orders acked {acked.Count}, events saved {saved}, lost after the restart: {string.Join(", ", lost)}");
Console.WriteLine();

(live, journal, acked) = JournalFirst(commands.Length);
var rebuilt = Replay(journal);
Console.WriteLine("journal first: append, then ack");
Console.WriteLine($"  orders acked {acked.Count}, events in the journal {journal.Count}, lost: none");
string same = rebuilt.Fingerprint() == live.Fingerprint() ? "same" : "different";
Console.WriteLine($"  state before the restart {live.Fingerprint()}, after replay {rebuilt.Fingerprint()}: {same}");
Console.WriteLine($"  11:47:52 {Apply(rebuilt, lateFill)}");
Console.WriteLine();

var wrong = Replay(journal, laterQuotes);
same = wrong.Fingerprint() == live.Fingerprint() ? "same" : "different";
Console.WriteLine("a replay at 11:52 that asks the market again (KTWK is now $24.10)");
Console.WriteLine($"  O-7103's hold: {Money(wrong.Orders["O-7103"].Hold)} instead of {Money(live.Orders["O-7103"].Hold)}");
Console.WriteLine($"  state {wrong.Fingerprint()} vs {live.Fingerprint()}: {same}");
Console.WriteLine();

var (offset, rows, skipped) = SlowPath(journal);
Console.WriteLine("the slow path: the database writer reads the journal from its own offset");
Console.WriteLine($"  offset {offset} saved, event 5 written, restarted before saving offset 5");
Console.WriteLine($"  read again from {offset + 1}: {skipped} already written (skipped by seq), rows {rows}, none written twice");

Ev Decide(Ev cmd, Dictionary<string, long> quotes)
{
    if (cmd.Type == "order" && cmd.Side == "buy")
    {
        long price = cmd.Limit ?? quotes[cmd.Symbol!] * 105 / 100;
        return cmd with { Hold = cmd.Qty * price };
    }
    if (cmd.Type == "order") return cmd with { Hold = cmd.Qty };
    return cmd;
}

string Apply(State state, Ev e, Dictionary<string, long>? quotes = null)
{
    if (e.Type == "order")
    {
        long hold = e.Hold;
        if (quotes is not null && e.Side == "buy" && e.Limit is null)
            hold = e.Qty * quotes[e.Symbol!] * 105 / 100;
        var acct = state.Accounts[e.Acct!];
        if (e.Side == "buy") acct.HeldCash += hold;
        else acct.HeldShares[e.Symbol!] = acct.HeldShares.GetValueOrDefault(e.Symbol!) + hold;
        state.Orders[e.Order] = new OrderState(e.Acct!, hold);
        return "";
    }
    if (!state.Orders.TryGetValue(e.Order, out var order)) return $"fill for {e.Order}: unknown order";
    var a = state.Accounts[order.Acct];
    a.HeldCash -= order.Hold;
    a.Paid += e.Qty * e.Price;
    order.Filled += e.Qty;
    order.Status = "filled";
    return $"fill for {e.Order}: applied, {State.Names[order.Acct]}'s cash on hold {Money(a.HeldCash)}";
}

string Describe(Ev e)
{
    if (e.Type == "fill") return $"{e.Order} fill {e.Qty} at {Money(e.Price)}";
    string who = State.Names[e.Acct!];
    string price = e.Limit is long l ? $"limit {Money(l)}" : "at market";
    string held = e.Side == "sell" ? $"hold {e.Hold} {e.Symbol}" : $"hold {Money(e.Hold)}";
    return $"{e.Order} {who,-4} {e.Side,-4} {e.Qty} {e.Symbol} {price}, {held}";
}

(List<string> acked, int saved, List<string> lost, State live, State after) WriteBehind(int saveEvery, int restartAfter)
{
    State live = new(), database = new();
    int saved = 0;
    var acked = new List<string>();
    for (int i = 1; i <= restartAfter; i++)
    {
        var e = Decide(commands[i - 1], liveQuotes);
        Apply(live, e);
        if (e.Type == "order") acked.Add(e.Order);
        if (i % saveEvery == 0) { database = live.Copy(); saved = i; }
    }
    var after = database;
    var lost = acked.Where(o => !after.Orders.ContainsKey(o)).ToList();
    return (acked, saved, lost, live, after);
}

(State live, List<Ev> journal, List<string> acked) JournalFirst(int restartAfter)
{
    State live = new();
    var journal = new List<Ev>();
    var acked = new List<string>();
    for (int seq = 1; seq <= restartAfter; seq++)
    {
        var e = Decide(commands[seq - 1], liveQuotes) with { Seq = seq };
        journal.Add(e);
        Apply(live, e);
        if (e.Type == "order") acked.Add(e.Order);
    }
    return (live, journal, acked);
}

State Replay(List<Ev> journal, Dictionary<string, long>? quotes = null)
{
    var state = new State();
    foreach (var e in journal) Apply(state, e, quotes);
    return state;
}

(int offset, int rows, int skipped) SlowPath(List<Ev> journal)
{
    var database = new Dictionary<int, Ev>();
    foreach (var e in journal.Take(4)) database[e.Seq] = e;
    int savedOffset = 4;
    database[journal[4].Seq] = journal[4];
    int skipped = 0;
    foreach (var e in journal.Skip(savedOffset))
    {
        if (database.ContainsKey(e.Seq)) { skipped++; continue; }
        database[e.Seq] = e;
    }
    return (savedOffset, database.Count, skipped);
}

static string Money(long cents) => (cents < 0 ? "-" : "") + $"${Math.Abs(cents) / 100:N0}.{Math.Abs(cents) % 100:D2}";

record Ev(string T, string Type, string Order, string? Acct = null, string? Side = null, long Qty = 0, string? Symbol = null,
          long? Limit = null, long Price = 0, long Hold = 0, int Seq = 0);

class AccountState
{
    public long Paid, HeldCash;
    public Dictionary<string, long> HeldShares = [];
}

class OrderState(string acct, long hold)
{
    public string Acct = acct, Status = "accepted";
    public long Filled, Hold = hold;
}

class State
{
    public static readonly Dictionary<string, string> Names = new() { ["TB-2002"] = "leo", ["TB-1001"] = "maya" };
    public SortedDictionary<string, AccountState> Accounts = new(StringComparer.Ordinal);
    public SortedDictionary<string, OrderState> Orders = new(StringComparer.Ordinal);

    public State()
    {
        foreach (var a in Names.Keys) Accounts[a] = new AccountState();
    }

    public string Fingerprint()
    {
        var parts = new List<string>();
        foreach (var (a, s) in Accounts)
        {
            string shares = string.Join(",", s.HeldShares.Where(kv => kv.Value != 0).OrderBy(kv => kv.Key, StringComparer.Ordinal)
                                                          .Select(kv => $"{kv.Key}={kv.Value}"));
            parts.Add($"{a}:{s.Paid}:{s.HeldCash}:{shares}");
        }
        foreach (var (o, s) in Orders) parts.Add($"{o}:{s.Status}:{s.Filled}:{s.Hold}");
        return Fnv1a(string.Join("|", parts));
    }

    public State Copy()
    {
        var c = new State();
        foreach (var (a, s) in Accounts)
            c.Accounts[a] = new AccountState { Paid = s.Paid, HeldCash = s.HeldCash, HeldShares = new(s.HeldShares) };
        foreach (var (o, s) in Orders)
            c.Orders[o] = new OrderState(s.Acct, s.Hold) { Status = s.Status, Filled = s.Filled };
        return c;
    }

    static string Fnv1a(string text)
    {
        uint h = 0x811C9DC5;
        foreach (byte b in Encoding.UTF8.GetBytes(text)) h = unchecked((h ^ b) * 0x01000193);
        return h.ToString("x8");
    }
}
