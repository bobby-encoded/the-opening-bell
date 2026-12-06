using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var day = Orders();
int buys = day.Count(o => o.Side == "buy");
Console.WriteLine($"Tuesday, LDLM: {day.Count:N0} orders ({buys:N0} buys, {day.Count - buys:N0} sells), limit on net buys {Money(FirmLimit)}\n");

Report("1. No limit", Run(day, (m, a, side, v) => (true, "")));

Report("2. The hotfix (hard-coded block on LDLM, live at 9:52)", Run(day, (minute, account, side, value) =>
    minute >= HotfixLive
        ? (false, "Something went wrong. Please try again later.")
        : (true, "")));

var policy = new Dictionary<string, string> { ["LDLM"] = "closing_only" };
Report("3. Closing-only switch, flipped at 9:00", Run(day, (minute, account, side, value) =>
    side == "buy" && policy["LDLM"] == "closing_only"
        ? (false, "LDLM is closing-only today: you can sell or cancel, not buy. Why: tallyandbell.example/ldlm")
        : (true, "")));

long pool = FirmLimit;
var local = new long[Partitions];
int asks = 0;
var r4 = Run(day, (minute, account, side, value) =>
{
    int p = account % Partitions;
    if (side == "sell")
    {
        local[p] += value;
        return (true, "");
    }
    while (local[p] < value && pool > 0)
    {
        long take = Math.Min(Chunk, pool);
        pool -= take;
        local[p] += take;
        asks++;
    }
    if (local[p] < value)
        return (false, "LDLM buying is limited today: you can sell or cancel. Why: tallyandbell.example/ldlm");
    local[p] -= value;
    return (true, "");
});
Report("4. Firm limit, split across 64 partitions, closing-only when used up", r4);
Console.WriteLine($"  budget requests to the firm pool: {asks} (one per {Money(Chunk)} chunk), not one per buy ({r4.Buys:N0})");
Console.WriteLine($"  budget left idle in partitions at the close: {Money(local.Sum())}");

static string Money(long cents) => (cents < 0 ? "-" : "") + $"${(Math.Abs(cents) + 50) / 100:N0}";

static long Price(int minute)
{
    if (minute <= Open + 40) return 96_00 + (118_00 - 96_00) * (minute - Open) / 40;
    return 118_00 - (118_00 - 74_00) * (minute - Open - 40) / (Close - Open - 40);
}

static List<Order> Orders()
{
    var held = new long[Accounts];
    for (int i = 0; i < Accounts; i++) held[i] = Rng.Next(10) < 6 ? 10 * (1 + Rng.Next(10)) : 0;
    held[1001] = 40;
    held[2002] = 300;
    var day = new List<Order>();
    for (int minute = Open; minute < Close; minute++)
    {
        bool busy = minute < Open + 60;
        long count = (busy ? 900 : 300) + Rng.Next(101);
        for (long i = 0; i < count; i++)
        {
            int account = (int)Rng.Next(Accounts);
            if (account == 1001 || account == 2002)
                account += 2;
            long qty = 1 + Rng.Next(30);
            if (Rng.Next(100) < (busy ? 80 : 65))
                day.Add(new Order(minute, account, "buy", qty, Price(minute)));
            else if (held[account] > 0)
            {
                qty = Math.Min(qty, held[account]);
                held[account] -= qty;
                day.Add(new Order(minute, account, "sell", qty, Price(minute)));
            }
        }
        if (minute == Open + 11) day.Add(new Order(minute, 1001, "sell", 20, Price(minute)));
        if (minute == Open + 23) day.Add(new Order(minute, 2002, "sell", 300, Price(minute)));
    }
    return day;
}

static Result Run(List<Order> day, Func<int, int, string, long, (bool ok, string msg)> decide)
{
    var r = new Result();
    foreach (var (minute, account, side, qty, px) in day)
    {
        var (ok, msg) = decide(minute, account, side, qty * px);
        if (ok && side == "buy")
        {
            r.Buys++;
            r.BuyValue += qty * px;
            r.Net += qty * px;
        }
        else if (ok)
        {
            r.Sells++;
            r.Net -= qty * px;
        }
        else
        {
            if (side == "buy") r.BuysRejected++; else r.SellsBlocked++;
            if (r.Msg == "") r.Msg = msg;
            r.First ??= minute;
        }
        if ((account == 1001 || account == 2002) && side == "sell")
        {
            string who = account == 1001 ? "maya" : "leo";
            r.Notes.Add($"{who} sells {qty} at {minute / 60}:{minute % 60:D2}: {(ok ? "filled" : "blocked")}");
        }
    }
    return r;
}

static void Report(string name, Result r)
{
    long need = OtherCollateral + Math.Max(r.Net, 0) * LdlmRatePct / 100;
    Console.WriteLine(name);
    Console.WriteLine($"  buys accepted {r.Buys,7:N0} ({Money(r.BuyValue)})   buys rejected {r.BuysRejected,7:N0}");
    Console.WriteLine($"  sells filled  {r.Sells,7:N0}   sells blocked {r.SellsBlocked,7:N0}");
    Console.WriteLine($"  net LDLM buys {Money(r.Net)}   collateral tonight {Money(need)}   " +
                      (need > CanPost ? "OVER by " + Money(need - CanPost) : "within " + Money(CanPost)));
    if (r.Msg != "")
        Console.WriteLine($"  first rejection at {r.First / 60}:{r.First % 60:D2}; customers saw: \"{r.Msg}\"");
    foreach (var note in r.Notes) Console.WriteLine($"  {note}");
    Console.WriteLine();
}

record Order(int Minute, int Account, string Side, long Qty, long Price);

class Result
{
    public int Buys, BuysRejected, Sells, SellsBlocked;
    public long BuyValue, Net;
    public string Msg = "";
    public int? First;
    public List<string> Notes = [];
}

static class Rng
{
    static ulong state = 2525;
    public static long Next(long n)
    {
        state = state * 6364136223846793005UL + 1442695040888963407UL;
        return (long)((state >> 33) % (ulong)n);
    }
}

partial class Program
{
    const int Open = 9 * 60 + 30, Close = 16 * 60;
    const int Accounts = 40_000, Partitions = 64;
    const long OtherCollateral = 4_000_000_00;
    const long LdlmRatePct = 35;
    const long CanPost = 25_000_000_00;
    const long FirmLimit = 54_000_000_00;
    const long Chunk = 500_000_00;
    const int HotfixLive = Open + 22;
}
