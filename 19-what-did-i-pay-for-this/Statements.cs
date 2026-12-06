using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const long CloseMarch31 = 22_10;

List<Event> journal =
[
    new(1, "fill", Side: "buy", Qty: 40, Price: 41_20),
    new(2, "fill", Side: "buy", Qty: 40, Price: 41_20),
    new(3, "fill", Side: "buy", Qty: 25, Price: 41_05),
    new(4, "fill", Side: "buy", Qty: 15, Price: 41_20),
    new(5, "fill", Side: "buy", Qty: 24, Price: 41_00),
    new(6, "fill", Side: "buy", Qty: 20, Price: 47_00),
    new(7, "split", Ratio: 2, Action: "CA-0311"),
    new(8, "fill", Side: "sell", Qty: 48, Price: 22_50),
];

Console.WriteLine("maya's LDLM journal (TB-1001), as the account partition wrote it");
foreach (var e in journal) Console.WriteLine($"  #{e.Seq}  {Fmt.Describe(e)}");
Console.WriteLine();

var (qtyV1, totalV1, realizedV1, skipped) = Projections.CostTableV1(journal);
long sharesNow = 280;
long bookV1 = totalV1 * sharesNow / qtyV1;
long value = sharesNow * CloseMarch31;
Console.WriteLine("statement v1: a cost table that skips events it doesn't know; shares from the positions service");
Console.WriteLine("  skipped: " + string.Join(", ", skipped.Select(e => $"#{e.Seq} {e.Type}")));
Console.WriteLine($"  LDLM  {sharesNow} shares  average cost {Fmt.PerShare(totalV1, qtyV1)}  book cost {Fmt.Money(bookV1)}");
Console.WriteLine($"  realized this year {Fmt.Money(realizedV1)}   market value at {Fmt.Money(CloseMarch31)}: {Fmt.Money(value)}" +
                  $"   unrealized {Fmt.Money(value - bookV1)}");
Console.WriteLine();

Console.WriteLine("statement v2: one projection, rebuilt from the journal (#1 to #8)");
foreach (var (label, method) in new[] { ("average cost (Canada)", "average"), ("FIFO lots (US)       ", "fifo") })
{
    var (lots, realized) = Projections.Project(journal, method);
    var (qty, total) = Fmt.Totals(lots);
    Console.WriteLine($"  {label}  {qty} shares  {Fmt.PerShare(total, qty)} a share  book cost {Fmt.Money(total)}" +
                      $"  realized {Fmt.Money(realized)}  unrealized {Fmt.Money(qty * CloseMarch31 - total)}");
    if (method == "fifo")
        Console.WriteLine("    lots left: " + string.Join(", ", lots.Select(l => $"{l.Qty} @ {Fmt.PerShare(l.Total, l.Qty)}")));
}
Console.WriteLine();

Console.WriteLine("as of a date (replay up to that event, average cost)");
foreach (var (label, upto) in new[] { ("end of February (#1-#6)", 6), ("end of March    (#1-#8)", 8) })
{
    var (lots, _) = Projections.Project(journal, "average", upto);
    var (qty, total) = Fmt.Totals(lots);
    Console.WriteLine($"  {label}:  {qty} shares, book cost {Fmt.Money(total)}, {Fmt.PerShare(total, qty)} a share");
}
Console.WriteLine();

List<Event> future = [.. journal, new(9, "spinoff")];
try
{
    Projections.Project(future, "average");
}
catch (UnknownEventException err)
{
    Console.WriteLine("a projection that meets an event type it doesn't know stops and says so");
    Console.WriteLine($"  {err.Message} (teach the projection, then rebuild from #1)");
}

record Event(int Seq, string Type, string Side = "", long Qty = 0, long Price = 0, int Ratio = 1, string Action = "");
record Lot(long Qty, long Total);
class UnknownEventException(string message) : Exception(message);

static class Projections
{
    public static (long Qty, long Total, long Realized, List<Event> Skipped) CostTableV1(List<Event> journal)
    {
        long qty = 0, total = 0, realized = 0;
        var skipped = new List<Event>();
        foreach (var e in journal)
        {
            if (e.Type == "fill" && e.Side == "buy")
            {
                qty += e.Qty;
                total += e.Qty * e.Price;
            }
            else if (e.Type == "fill" && e.Side == "sell")
            {
                long removed = total * e.Qty / qty;
                realized += e.Qty * e.Price - removed;
                qty -= e.Qty;
                total -= removed;
            }
            else
            {
                skipped.Add(e);
            }
        }
        return (qty, total, realized, skipped);
    }

    public static (List<Lot> Lots, long Realized) Project(List<Event> journal, string method, int? upto = null, bool strict = true)
    {
        var lots = new List<Lot>();
        long realized = 0;
        foreach (var e in journal)
        {
            if (upto is int u && e.Seq > u) break;
            if (e.Type == "fill" && e.Side == "buy")
            {
                if (method == "average" && lots.Count > 0)
                    lots[0] = new Lot(lots[0].Qty + e.Qty, lots[0].Total + e.Qty * e.Price);
                else
                    lots.Add(new Lot(e.Qty, e.Qty * e.Price));
            }
            else if (e.Type == "fill" && e.Side == "sell")
            {
                long left = e.Qty;
                while (left > 0)
                {
                    var (q, c) = lots[0];
                    long take = Math.Min(q, left);
                    long removed = c * take / q;
                    realized += take * e.Price - removed;
                    lots[0] = new Lot(q - take, c - removed);
                    if (lots[0].Qty == 0) lots.RemoveAt(0);
                    left -= take;
                }
            }
            else if (e.Type == "split")
            {
                lots = lots.Select(l => new Lot(l.Qty * e.Ratio, l.Total)).ToList();
            }
            else if (strict)
            {
                throw new UnknownEventException($"stopped at #{e.Seq}: unknown event type '{e.Type}'");
            }
        }
        return (lots, realized);
    }
}

static class Fmt
{
    public static (long Qty, long Total) Totals(List<Lot> lots) => (lots.Sum(l => l.Qty), lots.Sum(l => l.Total));

    public static string Describe(Event e) => e.Type switch
    {
        "fill" => $"fill    {e.Side,-4} {e.Qty} @ {Money(e.Price)}",
        "split" => $"split   {e.Ratio}-for-1 ({e.Action})",
        _ => e.Type,
    };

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
