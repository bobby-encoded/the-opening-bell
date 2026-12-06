using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine($"maya's order TB-88255: buy {K.Qty} LDLM, limit {K.Money(K.Limit)}, {K.Money(K.Qty * K.Limit)} held from {K.Money(K.Cash)}");
Console.WriteLine();
Console.WriteLine("naive handler (\"a fill means filled\")");
var (naiveLines, naive) = K.Run(a => new NaiveOrder(a));
naiveLines.ForEach(Console.WriteLine);
Console.WriteLine();
Console.WriteLine("state machine (the exchange's reports drive it)");
var (fixedLines, fixd) = K.Run(a => new Order(a));
fixedLines.ForEach(Console.WriteLine);
Console.WriteLine();
long paid = 25 * 41_05 + 15 * 41_20;
Console.WriteLine($"the exchange says: 40 LDLM bought for {K.Money(paid)}; cash should be {K.Money(K.Cash - paid)}");
Console.WriteLine($"  naive:          LDLM {naive.Ldlm}, cash {K.Money(naive.CashLeft)}");
Console.WriteLine($"  state machine:  LDLM {fixd.Ldlm}, cash {K.Money(fixd.CashLeft)}");

record Ev(string Time, string Kind, string? ExecId, int Qty, long Price, int Cum, int Leaves);

interface IOrder
{
    string Status { get; }
    string OnReport(string execId, int qty, long price, int cum, int leaves);
}

static class K
{
    public const long Limit = 41_20, Cash = 2_000_00;
    public const int Qty = 40;

    public static readonly Ev[] Events =
    [
        new("9:15:00.040", "report", "E1", 0, 0, 0, 40),
        new("9:30:00.120", "report", "E2", 25, 41_05, 25, 15),
        new("9:31:10.000", "maya buys", null, 17, 52_30, 0, 0),
        new("9:41:02.300", "report", "E2", 25, 41_05, 25, 15),
        new("9:52:30.500", "report", "E3", 15, 41_20, 40, 0),
    ];

    public static string Money(long cents) => (cents < 0 ? "-" : "") + $"${Math.Abs(cents) / 100.0:N2}";

    static string Row(string time, string what, string status, Account a) =>
        $"  {time,-13}{what,-29}{"status " + status,-26}LDLM {a.Ldlm,2}  cash {Money(a.CashLeft),-10} available {Money(a.Available)}";

    public static (List<string> lines, Account account) Run(Func<Account, IOrder> make)
    {
        var account = new Account();
        var order = make(account);
        var lines = new List<string> { Row("9:15:00.000", "sent to the exchange", order.Status, account) };
        for (int i = 0; i < Events.Length; i++)
        {
            var e = Events[i];
            if (e.Kind == "maya buys")
            {
                string buy = $"maya: buy {e.Qty} XNAM @ {e.Price / 100.0:F2}";
                lines.Add($"  {e.Time,-13}{buy,-29}{account.BuyXnam(e.Qty, e.Price)}");
                continue;
            }
            bool resent = Events.Take(i).Any(x => x.ExecId == e.ExecId);
            string what = e.Qty == 0 ? $"{e.ExecId}: new" : $"{e.ExecId}: trade {e.Qty} @ {e.Price / 100.0:F2}";
            if (resent) what = $"{e.ExecId} again (resent)";
            string result = order.OnReport(e.ExecId!, e.Qty, e.Price, e.Cum, e.Leaves);
            lines.Add(result != "ok" ? $"  {e.Time,-13}{what,-29}{result}" : Row(e.Time, what, order.Status, account));
        }
        return (lines, account);
    }
}

class Account
{
    public long CashLeft = K.Cash, Reserved = K.Qty * K.Limit;
    public int Ldlm;
    public long Available => CashLeft - Reserved;

    public string BuyXnam(int qty, long price)
    {
        long cost = qty * price;
        if (Available < cost) return "rejected: insufficient buying power";
        Reserved += cost;
        return $"accepted, {K.Money(cost)} held";
    }
}

class NaiveOrder(Account a) : IOrder
{
    long hold = K.Qty * K.Limit;
    public string Status { get; private set; } = "accepted";

    public string OnReport(string execId, int qty, long price, int cum, int leaves)
    {
        if (qty == 0) return "ok";
        Status = "filled";
        a.CashLeft -= qty * price;
        a.Ldlm += qty;
        a.Reserved -= hold;
        hold = 0;
        return "ok";
    }
}

class Order(Account a) : IOrder
{
    static readonly Dictionary<string, HashSet<string>> Allowed = new()
    {
        ["pending_new"] = ["new", "rejected"],
        ["new"] = ["partially_filled", "filled", "expired", "pending_cancel"],
        ["partially_filled"] = ["partially_filled", "filled", "expired", "pending_cancel"],
        ["filled"] = [], ["rejected"] = [], ["expired"] = [],
    };

    long hold = K.Qty * K.Limit;
    int filled;
    readonly HashSet<string> applied = [];
    public string Status { get; private set; } = "pending_new";

    public string OnReport(string execId, int qty, long price, int cum, int leaves)
    {
        if (applied.Contains(execId)) return $"ignored: {execId} already applied";
        string target = qty == 0 ? "new" : leaves == 0 ? "filled" : "partially_filled";
        if (!Allowed[Status].Contains(target)) return $"flagged: {Status} -> {target} is not allowed";
        if (filled + qty != cum) return $"flagged: we'd have {filled + qty} filled, the exchange says {cum}";
        if (qty > 0)
        {
            a.CashLeft -= qty * price;
            a.Ldlm += qty;
            a.Reserved -= qty * K.Limit;
            hold -= qty * K.Limit;
            filled += qty;
        }
        applied.Add(execId);
        Status = target;
        return "ok";
    }
}
