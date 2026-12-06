using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const long Micro = 1_000_000;
const int Orders = 20_000;
const long Low = 100, Target = 200, High = 300, Max = 400;
const int BatchMinutes = 5;

var (orders, maya) = MakeOrders();
int buys = orders.Count(o => o.Side == "buy");
long total = orders.Sum(o => o.Amount);
Console.WriteLine($"XNAM, one trading day: {Orders:N0} dollar orders ({buys:N0} buys, {Orders - buys:N0} sells), {Money(total * Micro)} in total");
Console.WriteLine($"price {Money(Price(0) * Micro)} at the open, {Money(Price(390) * Micro)} at the close");
Console.WriteLine();
var a = OneShareEach(orders);
Console.WriteLine("1. one whole share per buy order, the rest kept by the firm");
Console.WriteLine($"  orders sent to the exchange:          {a.Exchange:N0}");
Console.WriteLine($"  firm's own XNAM at the close:         {Shares(a.Firm)} shares ({Money(a.FirmValue)})");
Console.WriteLine($"  firm's result, XNAM valued at close:  {Money(a.Result)}");
Console.WriteLine($"  rounding in the customer's favour:    {Shares6(a.GivenAway)} shares handed out unpaid");
Console.WriteLine($"  records minus shares really held:     {Shares6(a.Break)} shares   <- the night's reconciliation break");
Console.WriteLine();
var b = InventoryBatches(orders);
Console.WriteLine($"2. inventory account, top-ups every {BatchMinutes} minutes, rounded down to 6 decimals, cap {Max} shares");
Console.WriteLine($"  orders sent to the exchange:          {b.Scheduled + b.Early:N0} ({b.Scheduled} on schedule, {b.Early} early)");
Console.WriteLine($"  firm's own XNAM, most at any time:    {Shares(b.Peak)} shares ({Money(b.PeakValue)})");
Console.WriteLine($"  firm's result, XNAM valued at close:  {Money(b.Result)}");
Console.WriteLine($"  rounding down, kept by the firm:      {Money(b.Kept)} over {Orders:N0} orders");
Console.WriteLine($"  records minus shares really held:     {Shares6(b.Break)} shares");
Console.WriteLine();
var (mqty, mprice) = b.Fills[maya];
Console.WriteLine($"maya, TB-1002: $26.00 of XNAM at {Clock(orders[maya].Minute)}");
Console.WriteLine($"  filled at once from inventory: {Shares6(mqty)[1..]} shares at {Money(mprice * Micro)}");

static long Price(int minute) => 52_30 - minute / 4 + (minute * 7919) % 7 - 3;
static string Clock(int minute) => $"{9 + (30 + minute) / 60}:{(30 + minute) % 60:00}";

static string Shares(long micro)
{
    long m = Math.Abs(micro);
    return $"{(micro < 0 ? "-" : "")}{m / Micro:N0}.{m % Micro / 10_000:00}";
}

static string Shares6(long micro)
{
    long m = Math.Abs(micro);
    return $"{(micro > 0 ? "+" : micro < 0 ? "-" : "")}{m / Micro}.{m % Micro:000000}";
}

static string Money(long microCents)
{
    long cents = (Math.Abs(microCents) + Micro / 2) / Micro;
    return $"{(microCents < 0 ? "-" : "")}${cents / 100:N0}.{cents % 100:00}";
}

static long CeilDiv(long x, long y) => (x + y - 1) / y;

static (List<Order>, int) MakeOrders()
{
    var rng = new Lcg(1302);
    var orders = new List<Order>();
    int maya = -1;
    for (int i = 0; i < Orders; i++)
    {
        int minute = i * 390 / Orders;
        string side = rng.Next(100) < 15 ? "sell" : "buy";
        long amount = 5_00 + rng.Next(45_01);
        if (maya < 0 && minute == 42) { side = "buy"; amount = 26_00; maya = i; }
        orders.Add(new Order(minute, side, amount));
    }
    return (orders, maya);
}

static ResultA OneShareEach(List<Order> orders)
{
    long held = 0, customers = 0, inventoryRecord = 0, cash = 0, givenAway = 0;
    int exchange = 0;
    foreach (var (minute, side, amount) in orders)
    {
        long p = Price(minute);
        long exact = amount * Micro / p;
        long alloc;
        if (side == "buy")
        {
            alloc = CeilDiv(amount * 10_000, p) * 100;
            held += Micro;
            exchange++;
            cash += amount * Micro - p * Micro;
            customers += alloc;
            inventoryRecord += Micro - exact;
        }
        else
        {
            alloc = amount * 10_000 / p * 100;
            cash -= amount * Micro;
            customers -= alloc;
            inventoryRecord += exact;
        }
        givenAway += Math.Abs(alloc - exact);
    }
    long close = Price(390), firm = held - customers;
    return new ResultA(exchange, firm, firm * close, cash + firm * close, givenAway, customers + inventoryRecord - held);
}

static ResultB InventoryBatches(List<Order> orders)
{
    long p0 = Price(0);
    long inventory = Target * Micro, held = Target * Micro;
    long cash = -Target * p0 * Micro;
    long customers = 0, kept = 0;
    int scheduled = 0, early = 0;
    long peak = inventory, peakValue = inventory * p0;
    var fills = new Dictionary<int, (long Qty, long Price)>();

    void Trade(long p)
    {
        if (inventory < Target * Micro)
        {
            long whole = CeilDiv(Target * Micro - inventory, Micro);
            inventory += whole * Micro; held += whole * Micro; cash -= whole * p * Micro;
        }
        else
        {
            long whole = (inventory - Target * Micro) / Micro;
            inventory -= whole * Micro; held -= whole * Micro; cash += whole * p * Micro;
        }
    }

    int nextBatch = BatchMinutes;
    for (int i = 0; i < orders.Count; i++)
    {
        var (minute, side, amount) = orders[i];
        while (minute >= nextBatch)
        {
            if (inventory < Low * Micro || inventory > High * Micro)
            {
                Trade(Price(nextBatch));
                scheduled++;
            }
            nextBatch += BatchMinutes;
        }
        long p = Price(minute);
        if (side == "buy")
        {
            long qty = amount * Micro / p;
            if (qty > inventory)
            {
                Trade(p);
                early++;
            }
            inventory -= qty;
            customers += qty;
            cash += amount * Micro;
            kept += amount * Micro - qty * p;
            fills[i] = (qty, p);
        }
        else
        {
            long qty = CeilDiv(amount * Micro, p);
            inventory += qty;
            customers -= qty;
            cash -= amount * Micro;
            kept += qty * p - amount * Micro;
            if (inventory > Max * Micro)
            {
                Trade(p);
                early++;
            }
        }
        if (inventory > peak) { peak = inventory; peakValue = inventory * p; }
    }
    long close = Price(390);
    return new ResultB(scheduled, early, peak, peakValue, cash + inventory * close, kept, customers + inventory - held, fills);
}

record Order(int Minute, string Side, long Amount);
record ResultA(int Exchange, long Firm, long FirmValue, long Result, long GivenAway, long Break);
record ResultB(int Scheduled, int Early, long Peak, long PeakValue, long Result, long Kept, long Break,
               Dictionary<int, (long Qty, long Price)> Fills);

class Lcg(uint seed)
{
    uint state = seed;
    public long Next(long n)
    {
        state = unchecked(state * 1664525u + 1013904223u);
        return (state >> 8) % n;
    }
}
