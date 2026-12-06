using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var ldlm = Book.Instruments["INS-0417"];
Console.WriteLine($"corporate action {Book.ActionId}: {ldlm.Name} splits {Book.Ratio}-for-1, effective at Monday's open");
Console.WriteLine($"  the file names ISIN {Book.ActionIsin} -> instrument INS-0417 ({ldlm.Ticker}, {ldlm.Exchange})");
Console.WriteLine();
Run(Jobs.Naive, "naive job: match on ticker, halve price per share, crash after 2 accounts, rerun from the start");
Console.WriteLine();
var (book, result) = Run(Jobs.Idempotent,
    "idempotent job: match on instrument ID, keep total cost, mark each account, same crash and rerun");
Console.WriteLine($"  the rerun: {result.Skipped} accounts skipped (already applied), {result.Applied} applied");
Console.WriteLine();

var lots = book.Positions["TB-1001"].Lots;
long change = book.Ledger.Where(e => e.Account == "TB-1001").Sum(e => e.Change);
Console.WriteLine("maya's LDLM by date (the split is a dated entry, not an edit)");
Console.WriteLine($"  Friday close:  {Fmt.Shares(lots) - change,3} shares, cost {Fmt.Money(Fmt.Cost(lots))}, " +
                  $"{Fmt.PerShare(Fmt.Cost(lots), Fmt.Shares(lots) - change)} a share");
Console.WriteLine($"  Monday open:   {Fmt.Shares(lots),3} shares, cost {Fmt.Money(Fmt.Cost(lots))}, " +
                  $"{Fmt.PerShare(Fmt.Cost(lots), Fmt.Shares(lots))} a share");
Console.WriteLine("  lots: " + string.Join(", ", lots.Select(l => $"{l.Qty} @ {Fmt.PerShare(l.Total, l.Qty)}")));

static (Book, (int Applied, int Skipped)) Run(Func<Book, int?, (int, int)> job, string label)
{
    var book = new Book();
    var before = book.Positions.ToDictionary(p => p.Key, p => p.Value.Lots.Select(l => l with { }).ToList());
    try { job(book, 2); } catch (CrashException) { }
    var result = job(book, null);
    Console.WriteLine(label);
    foreach (var (account, pos) in book.Positions)
    {
        var old = before[account];
        var r = Book.Instruments[pos.Instrument];
        string note = pos.Instrument != "INS-0417" ? $"   <- a different company ({r.Name})" : "";
        Console.WriteLine($"  {account}  {r.Ticker}  {Fmt.Shares(old),4} -> {Fmt.Shares(pos.Lots),4} shares" +
                          $"   cost {Fmt.Money(Fmt.Cost(old))} -> {Fmt.Money(Fmt.Cost(pos.Lots))}{note}");
    }
    var order = book.Orders["TB-2002"][0];
    Console.WriteLine($"  leo's {order.Tif} buy: 100 @ {Fmt.Money(38_00)} -> {order.Qty} @ {Fmt.Money(order.Limit)}");
    return (book, result);
}

record Instrument(string Name, string Ticker, string Exchange, string Isin);
record Lot(long Qty, long Total);
class Order { public long Qty; public long Limit; public string Tif = "good-till-cancelled"; }
class Position { public string Instrument = ""; public List<Lot> Lots = []; }
record LedgerEntry(string Account, string Effective, long Change, string Note);
class CrashException : Exception;

class Book
{
    public const string ActionId = "CA-0311", ActionIsin = "CA0000LDLM07", Effective = "Monday open";
    public const int Ratio = 2;

    public static readonly Dictionary<string, Instrument> Instruments = new()
    {
        ["INS-0417"] = new("Ladle & Loom", "LDLM", "main board", "CA0000LDLM07"),
        ["INS-2290"] = new("Lode Lime Mining", "LDLM", "venture board", "CA0000LLMX03"),
    };

    public Dictionary<string, Position> Positions = new()
    {
        ["TB-1001"] = new() { Instrument = "INS-0417", Lots = [new(40, 1_648_00), new(40, 1_648_00), new(25, 1_026_25), new(15, 618_00), new(24, 984_00), new(20, 940_00)] },
        ["TB-2002"] = new() { Instrument = "INS-0417", Lots = [new(1_000, 38_750_00)] },
        ["TB-3001"] = new() { Instrument = "INS-0417", Lots = [new(15, 660_00)] },
        ["TB-5150"] = new() { Instrument = "INS-2290", Lots = [new(500, 420_00)] },
    };
    public Dictionary<string, List<Order>> Orders = new() { ["TB-2002"] = [new Order { Qty = 100, Limit = 38_00 }] };
    public List<LedgerEntry> Ledger = [];
    public HashSet<(string, string)> Applied = [];
}

static class Jobs
{
    public static (int, int) Naive(Book book, int? crashAfter)
    {
        int done = 0;
        foreach (var (account, pos) in book.Positions)
        {
            if (Book.Instruments[pos.Instrument].Ticker != "LDLM") continue;
            pos.Lots = pos.Lots.Select(l =>
            {
                long price = l.Total / l.Qty;
                price /= Book.Ratio;
                return new Lot(l.Qty * Book.Ratio, price * l.Qty * Book.Ratio);
            }).ToList();
            foreach (var order in book.Orders.GetValueOrDefault(account, []))
            {
                order.Qty *= Book.Ratio;
                order.Limit /= Book.Ratio;
            }
            done++;
            if (crashAfter is int n && done == n) throw new CrashException();
        }
        return (0, 0);
    }

    public static (int, int) Idempotent(Book book, int? crashAfter)
    {
        string instrument = Book.Instruments.First(i => i.Value.Isin == Book.ActionIsin).Key;
        int done = 0, skipped = 0, applied = 0;
        foreach (var (account, pos) in book.Positions)
        {
            if (pos.Instrument != instrument) continue;
            if (book.Applied.Contains((Book.ActionId, account)))
            {
                skipped++;
                continue;
            }
            long before = Fmt.Shares(pos.Lots);
            pos.Lots = pos.Lots.Select(l => new Lot(l.Qty * Book.Ratio, l.Total)).ToList();
            foreach (var order in book.Orders.GetValueOrDefault(account, []))
            {
                order.Qty *= Book.Ratio;
                order.Limit /= Book.Ratio;
            }
            book.Ledger.Add(new(account, Book.Effective, Fmt.Shares(pos.Lots) - before, $"split {Book.ActionId}"));
            book.Applied.Add((Book.ActionId, account));
            done++;
            applied++;
            if (crashAfter is int n && done == n) throw new CrashException();
        }
        return (applied, skipped);
    }
}

static class Fmt
{
    public static long Shares(List<Lot> lots) => lots.Sum(l => l.Qty);
    public static long Cost(List<Lot> lots) => lots.Sum(l => l.Total);

    public static string Money(long cents)
    {
        string sign = cents < 0 ? "-" : "";
        cents = Math.Abs(cents);
        return $"{sign}${cents / 100:N0}.{cents % 100:D2}";
    }

    public static string PerShare(long totalCents, long qty)
    {
        long tenThousandths = (2 * totalCents * 100 + qty) / (2 * qty);
        return $"${tenThousandths / 10000}.{tenThousandths % 10000:D4}";
    }
}
