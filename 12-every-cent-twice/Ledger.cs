using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const long Deposit = 15_000_00;
const int FixDate = 304;
const string CashAcct = "customer:TB-2002:cash", Clearing = "firm:clearing", Fees = "firm:fees", Bank = "firm:bank";

var orders = MakeOrders();
int sells = orders.Count(o => o.Side == "sell");
int fills = orders.Sum(o => o.Fills.Count);
Console.WriteLine($"leo's account TB-2002, Jan 02 to Mar 03: {orders.Count} orders, {sells} sells, {fills} fills");
Console.WriteLine();

Console.WriteLine("1. no ledger: the balance is rebuilt from trades with today's code");
foreach (var upto in new[] { 131, 228 })
{
    long sent = BalanceFromTrades(orders, upto, FeeOld);
    long today = BalanceFromTrades(orders, upto, FeeNew);
    Console.WriteLine($"  {Label(upto)} statement, as sent:     {Money(sent),11}");
    Console.WriteLine($"  {Label(upto)}, shown after the fix:   {Money(today),11}   moved {Signed(today - sent)}, no entry explains it");
}
Console.WriteLine();

Console.WriteLine("2. double-entry ledger: written once, as charged, never edited");
var (book, overcharged) = RunLedger(orders);
foreach (var upto in new[] { 131, 228 })
    Console.WriteLine($"  {Label(upto)} balance, before and after the fix: {Money(book.Balance(CashAcct, upto)),11}  (unchanged)");
long before = book.Balance(CashAcct);
book.Post(FixDate, "fee refund: rounding, Jan 02 to Mar 03", [(CashAcct, overcharged), (Fees, -overcharged)]);
Console.WriteLine("  Mar 04 correction, a new entry:  fee refund: rounding, Jan 02 to Mar 03");
Console.WriteLine($"      {CashAcct,-24}{Signed(overcharged),8}");
Console.WriteLine($"      {Fees,-24}{Signed(-overcharged),8}");
Console.WriteLine($"  balance now: {Money(before)} + {Money(overcharged)} = {Money(book.Balance(CashAcct))}");
Console.WriteLine($"  {book.Txns} transactions, {book.Entries.Count} entries; all entries add to {Money(book.Total())}");
Console.WriteLine();

Console.WriteLine("3. someone edits one entry in place (UPDATE ledger SET amount = ...)");
book.Entries[40] = book.Entries[40] with { Amount = book.Entries[40].Amount + 25 };
Console.WriteLine($"  all entries add to {Money(book.Total())}   <- the nightly check that every entry adds to zero catches it");

static string Money(long cents) => (cents < 0 ? "-" : "") + $"${Math.Abs(cents) / 100.0:N2}";
static string Signed(long cents) => (cents >= 0 ? "+" : "-") + $"${Math.Abs(cents) / 100.0:N2}";
static string Label(int date) => $"{new[] { "", "Jan", "Feb", "Mar" }[date / 100]} {date % 100:00}";

static List<Order> MakeOrders()
{
    var rng = new Lcg(1002);
    var orders = new List<Order>();
    for (int i = 0; i < 52; i++)
    {
        int date = i < 24 ? 100 + 2 + i * 29 / 24
                 : i < 48 ? 200 + 2 + (i - 24) * 26 / 24
                 : 300 + 2 + (i - 48) / 2;
        string side = rng.Next(5) < 3 ? "sell" : "buy";
        long qty = 20 + rng.Next(181);
        long price = 38_00 + rng.Next(14_01);
        long n = 1 + rng.Next(3);
        var fills = new List<(long Qty, long Price)>();
        for (int f = 0; f < n - 1; f++) fills.Add((qty / n, price));
        fills.Add((qty - qty / n * (n - 1), price));
        orders.Add(new Order(date, side, fills));
    }
    return orders;
}

static long FeeOld(List<(long Qty, long Price)> fills) =>
    fills.Sum(f => (f.Qty * f.Price * 278 + 10_000_000 - 1) / 10_000_000);

static long FeeNew(List<(long Qty, long Price)> fills)
{
    long total = fills.Sum(f => f.Qty * f.Price) * 278;
    return (total * 2 + 10_000_000) / (2 * 10_000_000);
}

static long BalanceFromTrades(List<Order> orders, int upto, Func<List<(long Qty, long Price)>, long> feeRule)
{
    long cash = Deposit;
    foreach (var o in orders.Where(o => o.Date <= upto))
    {
        long value = o.Fills.Sum(f => f.Qty * f.Price);
        cash += o.Side == "sell" ? value - feeRule(o.Fills) : -value;
    }
    return cash;
}

static (Ledger book, long overcharged) RunLedger(List<Order> orders)
{
    var book = new Ledger();
    book.Post(102, "deposit", [(CashAcct, Deposit), (Bank, -Deposit)]);
    long overcharged = 0;
    foreach (var o in orders)
    {
        foreach (var (q, p) in o.Fills)
        {
            long value = q * p;
            if (o.Side == "buy") book.Post(o.Date, "buy fill", [(CashAcct, -value), (Clearing, value)]);
            else book.Post(o.Date, "sell fill", [(CashAcct, value), (Clearing, -value)]);
        }
        if (o.Side == "sell")
        {
            long charged = o.Date < FixDate ? FeeOld(o.Fills) : FeeNew(o.Fills);
            book.Post(o.Date, "regulatory fee", [(CashAcct, -charged), (Fees, charged)]);
            overcharged += charged - FeeNew(o.Fills);
        }
    }
    return (book, overcharged);
}

record Order(int Date, string Side, List<(long Qty, long Price)> Fills);
record Entry(int Txn, int Date, string Account, long Amount, string Memo);

class Ledger
{
    public readonly List<Entry> Entries = [];
    public int Txns;

    public void Post(int date, string memo, (string Account, long Amount)[] legs)
    {
        if (legs.Sum(l => l.Amount) != 0) throw new InvalidOperationException($"unbalanced transaction: {memo}");
        Txns++;
        foreach (var (account, amount) in legs) Entries.Add(new Entry(Txns, date, account, amount, memo));
    }

    public long Balance(string account, int upto = 9999) =>
        Entries.Where(e => e.Account == account && e.Date <= upto).Sum(e => e.Amount);

    public long Total() => Entries.Sum(e => e.Amount);
}

class Lcg(uint seed)
{
    uint state = seed;
    public long Next(long n)
    {
        state = unchecked(state * 1664525u + 1013904223u);
        return (state >> 8) % n;
    }
}
