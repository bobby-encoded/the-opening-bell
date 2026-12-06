using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine("leo's order TB-88310: sell 150 LDLM, limit $42.00; he holds 200 LDLM");
Console.WriteLine("on the exchange: 100 filled at 10:12:00.008; the cancel arrived at 10:12:00.015; 50 cancelled");
var titles = new Dictionary<int, string>
{
    [1] = "1. \"cancel sent\" means cancelled",
    [2] = "2. the same, plus late fills applied",
    [3] = "3. pending_cancel until the exchange answers",
};
foreach (int v in new[] { 1, 2, 3 })
{
    Console.WriteLine();
    Console.WriteLine(titles[v]);
    var (lines, b, ts, tc) = Sim.Run(v, Sim.Events);
    lines.ForEach(Console.WriteLine);
    int brk = b.Shares - ts;
    string verdict = brk != 0 ? $"break: {Math.Abs(brk)} shares" : "no break";
    Console.WriteLine($"  books: LDLM {b.Shares}, cash {Sim.Money(b.Cash)}   exchange: LDLM {ts}, cash {Sim.Money(tc)}   {verdict}");
    if (ts < 0) Console.WriteLine($"  leo is short {-ts} LDLM he never meant to sell");
}
Console.WriteLine();
Console.WriteLine("what if all 150 had filled before the cancel arrived? (version 3)");
Sim.Run(3, Sim.TooLate).lines.ForEach(Console.WriteLine);

record Report(string OrderId, string ExecId, string Kind, int Qty, long Price);
record Ev(string Time, string Event, Report? Report = null, string? OrderId = null, int Qty = 0);

class Order(string id, int qty, long price)
{
    public string Id = id;
    public int Qty = qty, Filled;
    public long Price = price;
    public string Status = "new";
}

class Broker
{
    readonly int v;
    public int Shares = Sim.StartShares;
    public long Cash = Sim.StartCash;
    public readonly Dictionary<string, int> Held = new() { ["TB-88310"] = 150 };
    public readonly Dictionary<string, Order> Orders = new() { ["TB-88310"] = new("TB-88310", 150, Sim.Limit) { Status = "pending_new" } };
    int nextId = 88311;

    public Broker(int version) => v = version;
    public int Available => Shares - Held.Values.Sum();

    public string Sell(int qty, long price)
    {
        if (qty <= 0) return "nothing available";
        if (Available < qty) return $"rejected: only {Available} available";
        var order = new Order($"TB-{nextId++}", qty, price);
        Orders[order.Id] = order;
        Held[order.Id] = qty;
        return $"accepted {order.Id}";
    }

    public string? TapCancel(string oid)
    {
        var order = Orders[oid];
        if (v is 1 or 2)
        {
            order.Status = "cancelled";
            Held.Remove(oid);
        }
        else
        {
            order.Status = "pending_cancel";
        }
        return null;
    }

    public string? OnReport(string oid, string kind, int qty, long price)
    {
        var order = Orders[oid];
        if (kind == "new") { order.Status = "new"; return null; }
        bool final = order.Status is "cancelled" or "filled";
        if (kind == "trade")
        {
            if (final && v == 1) return $"ignored: {oid} is not open";
            if (final && v == 3) return $"flagged: a trade for closed {oid}";
            Shares -= qty;
            Cash += qty * price;
            order.Filled += qty;
            if (Held.ContainsKey(oid)) Held[oid] -= qty;
            if (final) return "late fill applied; still cancelled";
            if (order.Filled == order.Qty)
            {
                order.Status = "filled";
                Held.Remove(oid);
            }
            else if (order.Status != "pending_cancel")
            {
                order.Status = "partially_filled";
            }
            return null;
        }
        if (kind == "cancelled")
        {
            if (final) return $"ignored: {oid} is not open";
            order.Status = "cancelled";
            Held.Remove(oid);
            return null;
        }
        if (kind == "cancel rejected")
        {
            if (order.Status == "pending_cancel") order.Status = order.Filled > 0 ? "partially_filled" : "new";
            return $"too late to cancel: {oid} {order.Status}";
        }
        return null;
    }

    public Order? OpenSellAt4180() =>
        Orders.Values.FirstOrDefault(o => o.Price == 41_80 && o.Status is not ("filled" or "cancelled"));
}

static class Sim
{
    public const int StartShares = 200;
    public const long StartCash = 15_000_00, Limit = 42_00;

    public static readonly Ev[] Events =
    [
        new("10:11:58.030", "report", new("TB-88310", "E1", "new", 0, 0)),
        new("10:12:00.010", "leo taps cancel", OrderId: "TB-88310"),
        new("10:12:00.900", "leo sells", Qty: 200),
        new("10:12:01.150", "report", new("TB-88310", "E2", "trade", 100, 42_00)),
        new("10:12:01.160", "report", new("TB-88310", "E3", "cancelled", 50, 0)),
        new("10:12:01.500", "leo sells what's available"),
        new("10:12:03.000", "exchange fills $41.80 sell"),
    ];

    public static readonly Ev[] TooLate =
    [
        new("10:11:58.030", "report", new("TB-88310", "E1", "new", 0, 0)),
        new("10:12:00.010", "leo taps cancel", OrderId: "TB-88310"),
        new("10:12:01.150", "report", new("TB-88310", "E2", "trade", 150, 42_00)),
        new("10:12:01.160", "report", new("TB-88310", "E3", "cancel rejected", 0, 0)),
    ];

    public static string Money(long cents) => (cents < 0 ? "-" : "") + $"${Math.Abs(cents) / 100.0:N2}";

    static string Describe(Ev e)
    {
        if (e.Report is { } r)
            return r.Kind switch
            {
                "trade" => $"{r.ExecId}: {r.OrderId} trade {r.Qty} @ {r.Price / 100.0:F2}",
                "cancelled" => $"{r.ExecId}: {r.OrderId} cancelled, {r.Qty} open",
                _ => $"{r.ExecId}: {r.OrderId} {r.Kind}",
            };
        return e.Event switch
        {
            "leo sells" => $"leo: sell {e.Qty} @ 41.80",
            "leo sells what's available" => "leo: sell what's available",
            _ => e.Event,
        };
    }

    public static (List<string> lines, Broker b, int truthShares, long truthCash) Run(int version, Ev[] events)
    {
        var b = new Broker(version);
        int truthShares = StartShares;
        long truthCash = StartCash;
        var lines = new List<string>();
        foreach (var e in events)
        {
            string? note;
            string what = Describe(e);
            if (e.Report is { } r)
            {
                if (r.Kind == "trade")
                {
                    truthShares -= r.Qty;
                    truthCash += r.Qty * r.Price;
                }
                note = b.OnReport(r.OrderId, r.Kind, r.Qty, r.Price);
            }
            else if (e.Event == "leo taps cancel") note = b.TapCancel(e.OrderId!);
            else if (e.Event == "leo sells") note = b.Sell(e.Qty, 41_80);
            else if (e.Event == "leo sells what's available") note = b.Sell(b.Available, 41_80);
            else
            {
                var order = b.OpenSellAt4180();
                if (order is null) continue;
                int qty = order.Qty;
                what = $"E4: {order.Id} trade {qty} @ 41.80";
                truthShares -= qty;
                truthCash += qty * 41_80;
                note = b.OnReport(order.Id, "trade", qty, 41_80) ?? $"{order.Id} {order.Status}";
            }
            string state = $"TB-88310 {b.Orders["TB-88310"].Status}";
            string numbers = $"LDLM {b.Shares,4}  held {b.Held.Values.Sum(),3}  available {b.Available,4}";
            lines.Add($"  {e.Time,-14}{what,-33}{note ?? state,-40}{numbers}");
        }
        return (lines, b, truthShares, truthCash);
    }
}
