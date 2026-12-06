using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Order[] orders =
[
    new("app",     "maya",       "sell", 10,  "LDLM", "limit",  45_00,     "day"),
    new("website", "a customer", "buy",  5,   "LDLM", "limit",  4_120_00,  "day"),
    new("app",     "leo",        "buy",  100, "KTWK", "market", null,      "day"),
    new("app",     "maya",       "buy",  40,  "LDLM", "limit",  41_20,     "day"),
    new("website", "a customer", "buy",  10,  "XNAM", "limit",  52_35,     "day"),
    new("support", "leo",        "buy",  20,  "LDLM", "market", null,      "good-till-cancelled"),
];
HashSet<int> bad = [1, 2, 3, 6];

(string Name, Func<Order, Account, string?> Check)[] pipeline =
[
    ("shape", Rules.Shape), ("order type", Rules.OrderType), ("symbol status", Rules.SymbolStatus),
    ("price collar", Rules.PriceCollar), ("size", Rules.Size), ("holdings", Rules.Holdings),
    ("buying power", Rules.BuyingPower),
];

var clientChecks = new Dictionary<string, Func<Order, Account, string?>[]>
{
    ["app"] = [Rules.Shape, Rules.OrderType, Rules.PriceCollar],
    ["website"] = [Rules.Shape],
    ["support"] = [],
};

Console.WriteLine("Six orders before the open, from the app, the website and the support desk. KTWK halted since 8:50.");
Console.WriteLine();
var before = Scattered(orders, clientChecks);
var after = OnePipeline(orders, pipeline);
for (int i = 1; i <= orders.Length; i++)
{
    Console.WriteLine($"{i}. {Describe(orders[i - 1])}" + (bad.Contains(i) ? "   <- should never reach the market" : ""));
    Console.WriteLine($"     scattered checks: {before[i - 1]}");
    Console.WriteLine($"     one pipeline:     {after[i - 1]}");
}
Console.WriteLine();
foreach (var (label, results) in new[] { ("scattered checks", before), ("one pipeline", after) })
{
    int badThrough = results.Where((r, i) => bad.Contains(i + 1) && r.StartsWith("accepted")).Count();
    int goodOk = results.Where((r, i) => !bad.Contains(i + 1) && r.StartsWith("accepted")).Count();
    Console.WriteLine($"{label + ":",-18} bad orders let through {badThrough} of {bad.Count}, " +
                      $"good orders accepted {goodOk} of {orders.Length - bad.Count}");
}
Console.WriteLine("pipeline order: " + string.Join(" -> ", pipeline.Select(p => p.Name)));

static List<string> Scattered(Order[] orders, Dictionary<string, Func<Order, Account, string?>[]> clientChecks)
{
    var accounts = Rules.FreshAccounts();
    var results = new List<string>();
    foreach (var o in orders)
    {
        var acct = accounts[o.Who];
        string? reason = clientChecks[o.Source].Select(c => c(o, acct)).FirstOrDefault(r => r is not null);
        reason ??= Rules.BuyingPower(o, acct);
        if (reason is not null) results.Add("rejected, " + reason);
        else if (Rules.Status[o.Symbol] == "halted")
            results.Add($"accepted; the exchange gateway holds it until {o.Symbol} reopens");
        else results.Add("accepted");
    }
    return results;
}

static List<string> OnePipeline(Order[] orders, (string Name, Func<Order, Account, string?> Check)[] pipeline)
{
    var accounts = Rules.FreshAccounts();
    var results = new List<string>();
    foreach (var o in orders)
    {
        var acct = accounts[o.Who];
        string? reason = pipeline.Select(p => p.Check(o, acct)).FirstOrDefault(r => r is not null);
        results.Add(reason is null ? "accepted" : "rejected, " + reason);
    }
    return results;
}

static string Describe(Order o)
{
    string price = o.Kind == "limit" ? $"limit {Rules.Money(o.Limit!.Value)}" : "market";
    return $"{o.Source,-8} {o.Who,-11} {o.Side} {o.Qty} {o.Symbol}, {price}, {o.Tif}";
}

record Order(string Source, string Who, string Side, long Qty, string Symbol, string Kind, long? Limit, string Tif);

class Account
{
    public required string Type;
    public long Cash, Reserved;
    public Dictionary<string, long> Holds = [], Selling = [];
}

static class Rules
{
    public static readonly Dictionary<string, (long Bid, long Ask)> Quotes = new()
        { ["LDLM"] = (4100, 4115), ["KTWK"] = (1885, 1890), ["XNAM"] = (5230, 5232) };
    public static readonly Dictionary<string, string> Status = new()
        { ["LDLM"] = "trading", ["KTWK"] = "halted", ["XNAM"] = "trading" };
    const long CollarPct = 5;
    const long MaxOrderCents = 250_000_00;
    const long MarketGuardPct = 5;

    public static Dictionary<string, Account> FreshAccounts() => new()
    {
        ["maya"] = new() { Type = "cash", Cash = 2_000_00, Holds = new() { ["XNAM"] = 10 } },
        ["leo"] = new() { Type = "margin", Cash = 15_000_00, Holds = new() { ["LDLM"] = 200 } },
        ["a customer"] = new() { Type = "cash", Cash = 30_000_00 },
    };

    public static string Money(long cents) => $"${cents / 100:N0}.{cents % 100:D2}";

    static string PctThrough(long limit, long reference)
    {
        long tenths = (Math.Abs(limit - reference) * 1000 * 2 + reference) / (reference * 2);
        return $"{tenths / 10:N0}.{tenths % 10}%";
    }

    static long CostOf(Order o) =>
        o.Kind == "limit" ? o.Qty * o.Limit!.Value : o.Qty * (Quotes[o.Symbol].Ask * (100 + MarketGuardPct) / 100);

    public static string? Shape(Order o, Account a)
    {
        if ((o.Side != "buy" && o.Side != "sell") || o.Qty <= 0) return "shape: side must be buy or sell, quantity above zero";
        if (o.Kind == "limit" && (o.Limit is null || o.Limit <= 0)) return "shape: a limit order needs a price above zero";
        return null;
    }

    public static string? OrderType(Order o, Account a) =>
        o.Kind == "market" && o.Tif != "day" ? "order type: market orders are day orders only" : null;

    public static string? SymbolStatus(Order o, Account a)
    {
        string status = Status.GetValueOrDefault(o.Symbol, "unknown");
        return status != "trading" ? $"symbol status: {o.Symbol} is {status}; not queued, place it again when it reopens" : null;
    }

    public static string? PriceCollar(Order o, Account a)
    {
        if (o.Kind != "limit") return null;
        var (bid, ask) = Quotes[o.Symbol];
        long limit = o.Limit!.Value;
        if (o.Side == "buy" && limit * 100 > ask * (100 + CollarPct))
            return $"price collar: {Money(limit)} is {PctThrough(limit, ask)} above the {Money(ask)} ask";
        if (o.Side == "sell" && limit * 100 < bid * (100 - CollarPct))
            return $"price collar: {Money(limit)} is {PctThrough(limit, bid)} below the {Money(bid)} bid";
        return null;
    }

    public static string? Size(Order o, Account a) =>
        CostOf(o) > MaxOrderCents ? $"size: {Money(CostOf(o))} is over the {Money(MaxOrderCents)} limit for one order" : null;

    public static string? Holdings(Order o, Account a)
    {
        if (o.Side != "sell") return null;
        long held = a.Holds.GetValueOrDefault(o.Symbol), selling = a.Selling.GetValueOrDefault(o.Symbol);
        if (o.Qty > held - selling) return $"holdings: owns {held} {o.Symbol}, {selling} already promised to open sells";
        a.Selling[o.Symbol] = selling + o.Qty;
        return null;
    }

    public static string? BuyingPower(Order o, Account a)
    {
        if (o.Side != "buy") return null;
        long cost = CostOf(o);
        if (a.Cash - a.Reserved < cost) return $"buying power: needs {Money(cost)}, {Money(a.Cash - a.Reserved)} available";
        a.Reserved += cost;
        return null;
    }
}
