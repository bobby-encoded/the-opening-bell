using System.Globalization;

const long StartCash = 5_000_00;
const string BustTime = "11:20";
var buy = new Trade("X-1001", "09:31", "buy", 200, 18_40);
var sell = new Trade("X-1002", "09:44", "sell", 200, 24_10);
var cover = new Trade("X-1003", "11:52", "buy", 200, 23_90);
var clearingCash = StartCash + sell.Qty * sell.Price;
const long ClearingShares = -200;

string Money(long cents) =>
    (cents < 0 ? "-" : "") + "$" + (Math.Abs(cents) / 100m).ToString("N2", CultureInfo.InvariantCulture);

string Signed(long n) => n.ToString("+0;-0", CultureInfo.InvariantCulture);

long Realised(Books books, bool knowsAboutShorts)
{
    if (!books.Has(sell.Id)) return 0;
    var proceeds = sell.Qty * sell.Price;
    if (books.Has(buy.Id) && !books.Cancelled(buy.Id)) return proceeds - buy.Qty * buy.Price;
    return knowsAboutShorts ? 0 : proceeds;
}

void Show(Books books, bool knowsAboutShorts, string note)
{
    long cash = books.Total("leo", "CAD"), shares = books.Total("leo", "KTWK");
    var gaps = books.Gaps();
    var missing = gaps.Count == 0 ? "none" : "[" + string.Join(", ", gaps) + "]";
    Console.WriteLine($"  our books: cash {Money(cash)}, KTWK {Signed(shares)}; realised gain {Money(Realised(books, knowsAboutShorts))}");
    Console.WriteLine($"  against the clearing firm: cash off by {Money(cash - clearingCash)}, shares off by {Signed(shares - ClearingShares)}");
    Console.WriteLine($"  journal: {books.Journal.Count} transactions, missing numbers {missing}, " +
                      $"assets that don't add to zero: {books.Unbalanced()}");
    Console.WriteLine($"  {note}\n");
}

Books Morning()
{
    var books = new Books(StartCash);
    books.Fill(buy);
    books.Fill(sell);
    return books;
}

void IgnoreTheBust()
{
    Console.WriteLine("1. a fill is final: the cancel message has no handler and is dropped");
    Show(Morning(), false, "found the next morning, by the reconciliation");
}

void DeleteTheFill()
{
    Console.WriteLine("2. undo it: delete the buy from the journal");
    var books = Morning();
    books.Journal.RemoveAll(tx => tx.Ref == buy.Id);
    Show(books, false, $"confirmation for {buy.Id} was sent at {buy.Time} and now refers to nothing");
}

void BustAsAnEvent()
{
    Console.WriteLine("3. a cancel is a new event: reverse the buy with new entries, keep everything");
    var books = Morning();
    var value = buy.Qty * buy.Price;
    books.Post("fill_cancelled", buy.Id,
    [
        ("leo", "KTWK", -buy.Qty), ("street", "KTWK", buy.Qty),
        ("leo", "CAD", value), ("street", "CAD", -value),
    ]);
    var shortShares = -books.Total("leo", "KTWK");
    Show(books, true, $"leo is short {shortShares} KTWK: account restricted to buying them back, cancel notice sent");
    books.Fill(cover);
    var gain = sell.Qty * sell.Price - cover.Qty * cover.Price;
    Console.WriteLine($"  {cover.Time} leo buys back {cover.Qty} at {Money(cover.Price)}: KTWK {Signed(books.Total("leo", "KTWK"))}, " +
                      $"cash {Money(books.Total("leo", "CAD"))}, realised gain {Money(gain)}");
    Console.WriteLine($"  the gain he saw at {sell.Time}: {Money(sell.Qty * (sell.Price - buy.Price))}\n");
}

void AcrossTheFirm()
{
    var rng = new Lcg(2101);
    const int accounts = 340;
    long soldSome = 0, sharesShort = 0, cashAlreadyOut = 0;
    for (var i = 0; i < accounts; i++)
    {
        var bought = 10 * (1 + rng.Next(40));
        var sold = rng.Next(10) < 4 ? bought * rng.Next(5) / 4 : 0;
        sold = Math.Min(sold, bought);
        if (sold > 0)
        {
            soldSome++;
            sharesShort += sold;
            if (rng.Next(4) == 0) cashAlreadyOut++;
        }
    }
    Console.WriteLine($"Across the firm: {accounts} accounts bought KTWK between 09:30 and 09:36");
    Console.WriteLine($"  had already sold some or all by {BustTime}: {soldSome}");
    Console.WriteLine($"  shares those accounts are now short: {sharesShort.ToString("N0", CultureInfo.InvariantCulture)}");
    Console.WriteLine($"  of those, accounts that had also spent the proceeds: {cashAlreadyOut}");
}

Console.WriteLine($"leo, TB-2002. {buy.Time} buys {buy.Qty} KTWK at {Money(buy.Price)}. " +
                  $"{sell.Time} sells {sell.Qty} at {Money(sell.Price)}.");
Console.WriteLine($"{BustTime}: the exchange cancels every KTWK trade made between 09:30 and 09:36. The sale stands.\n");
IgnoreTheBust();
DeleteTheFill();
BustAsAnEvent();
AcrossTheFirm();

record Trade(string Id, string Time, string Side, long Qty, long Price);

record Transaction(int Seq, string Kind, string Ref, List<(string Account, string Asset, long Amount)> Entries);

class Books
{
    private int nextSeq = 1;
    public List<Transaction> Journal { get; } = [];

    public Books(long startCash) =>
        Post("deposit", "opening", [("leo", "CAD", startCash), ("street", "CAD", -startCash)]);

    public void Post(string kind, string reference, List<(string, string, long)> entries) =>
        Journal.Add(new Transaction(nextSeq++, kind, reference, entries));

    public void Fill(Trade trade)
    {
        var sign = trade.Side == "buy" ? 1 : -1;
        var value = trade.Qty * trade.Price;
        Post("fill", trade.Id,
        [
            ("leo", "KTWK", sign * trade.Qty), ("street", "KTWK", -sign * trade.Qty),
            ("leo", "CAD", -sign * value), ("street", "CAD", sign * value),
        ]);
    }

    public long Total(string account, string asset)
    {
        long total = 0;
        foreach (var tx in Journal)
            foreach (var (acct, a, amount) in tx.Entries)
                if (acct == account && a == asset) total += amount;
        return total;
    }

    public int Unbalanced()
    {
        var count = 0;
        foreach (var asset in new[] { "CAD", "KTWK" })
        {
            long total = 0;
            foreach (var tx in Journal)
                foreach (var (_, a, amount) in tx.Entries)
                    if (a == asset) total += amount;
            if (total != 0) count++;
        }
        return count;
    }

    public List<int> Gaps() => Enumerable.Range(1, nextSeq - 1).Where(n => Journal.All(tx => tx.Seq != n)).ToList();
    public bool Has(string reference) => Journal.Any(tx => tx.Ref == reference && tx.Kind == "fill");
    public bool Cancelled(string reference) => Journal.Any(tx => tx.Ref == reference && tx.Kind == "fill_cancelled");
}

class Lcg(long seed)
{
    private long state = seed;

    public long Next(long n)
    {
        state = (state * 1664525 + 1013904223) % 4294967296;
        return (state >> 8) % n;
    }
}
