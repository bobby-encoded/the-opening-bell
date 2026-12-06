using System.Globalization;

const string EventId = "DIV-LDLM-0001";
const long PerShare = 30;
const int RecordDay = 3;
const int PayDay = 13;
const int SettlesAfter = 1;

var withholdingPercent = new Dictionary<string, long> { ["resident"] = 0, ["non-resident"] = 25 };
var dayNames = new Dictionary<int, string> { [1] = "Wed", [2] = "Thu", [3] = "Fri", [4] = "Mon", [8] = "Fri", [13] = "Fri" };

(string Id, string Who, long Opening, string Tax)[] accounts =
[
    ("TB-1001", "maya", 280, "resident"),
    ("TB-2002", "leo", 2000, "resident"),
    ("TB-4410", "bought on the record date", 0, "resident"),
    ("TB-4477", "sold a week later", 60, "resident"),
    ("TB-5120", "lives abroad", 300, "non-resident"),
];

(int Day, string Account, long Qty)[] trades =
[
    (2, "TB-1001", 40),
    (3, "TB-4410", 100),
    (3, "TB-2002", -150),
    (8, "TB-4477", -60),
];

string Money(long cents) =>
    (cents < 0 ? "-" : "") + "$" + (Math.Abs(cents) / 100m).ToString("N2", CultureInfo.InvariantCulture);

long Opening(string account) => accounts.First(a => a.Id == account).Opening;

long TradedPosition(string account, int day) =>
    Opening(account) + trades.Where(t => t.Account == account && t.Day <= day).Sum(t => t.Qty);

long SettledPosition(string account, int day) =>
    Opening(account) + trades.Where(t => t.Account == account && t.Day + SettlesAfter <= day).Sum(t => t.Qty);

long Owed(string account) => SettledPosition(account, RecordDay) * PerShare;

long ReceivedFromIssuer() => accounts.Sum(a => Owed(a.Id));

void Report(string title, Func<string, long> sharesFor)
{
    Console.WriteLine(title);
    long paidTotal = 0;
    var wrong = 0;
    foreach (var account in accounts)
    {
        var shares = sharesFor(account.Id);
        var paid = shares * PerShare;
        paidTotal += paid;
        var verdict = paid == Owed(account.Id) ? "" : $"   should be {Money(Owed(account.Id))}";
        if (paid != Owed(account.Id)) wrong++;
        Console.WriteLine($"  {account.Id}  {shares,4} shares  {Money(paid),8}{verdict}");
    }
    var received = ReceivedFromIssuer();
    Console.WriteLine($"  paid {Money(paidTotal)}, received from the issuer {Money(received)}, " +
                      $"difference {Money(paidTotal - received)}; accounts paid wrongly: {wrong}");
    var due = accounts.Sum(a => Owed(a.Id) * withholdingPercent[a.Tax] / 100);
    Console.WriteLine($"  tax withheld $0.00, tax due {Money(due)}\n");
}

List<Entitlement> TakeSnapshot() =>
    accounts.Where(a => SettledPosition(a.Id, RecordDay) > 0)
            .Select(a => new Entitlement(EventId, a.Id, SettledPosition(a.Id, RecordDay), a.Tax))
            .ToList();

int Pay(List<Entitlement> snapshot, HashSet<(string, string)> alreadyPaid, List<Payment> ledger)
{
    var paidNow = 0;
    foreach (var row in snapshot)
    {
        if (!alreadyPaid.Add((row.Event, row.Account))) continue;
        var gross = row.Shares * PerShare;
        var withheld = gross * withholdingPercent[row.Tax] / 100;
        ledger.Add(new Payment(row.Account, gross, withheld, gross - withheld));
        paidNow++;
    }
    return paidNow;
}

void EntitlementBySnapshot()
{
    Console.WriteLine("3. who had settled shares at the close of the record date, saved that night, paid from the saved rows");
    var snapshot = TakeSnapshot();
    var ledger = new List<Payment>();
    var alreadyPaid = new HashSet<(string, string)>();
    var firstRun = Pay(snapshot, alreadyPaid, ledger);
    foreach (var p in ledger)
    {
        var taxNote = p.Withheld > 0 ? $"   tax withheld {Money(p.Withheld)}, paid {Money(p.Net)}" : "";
        Console.WriteLine($"  {p.Account}  {p.Gross / PerShare,4} shares  {Money(p.Gross),8}{taxNote}");
    }
    long grossTotal = ledger.Sum(p => p.Gross), withheldTotal = ledger.Sum(p => p.Withheld), netTotal = ledger.Sum(p => p.Net);
    Console.WriteLine($"  owed {Money(grossTotal)}, received from the issuer {Money(ReceivedFromIssuer())}, " +
                      $"difference {Money(grossTotal - ReceivedFromIssuer())}");
    Console.WriteLine($"  to customers {Money(netTotal)} + to the tax authority {Money(withheldTotal)} = {Money(netTotal + withheldTotal)}");
    var secondRun = Pay(snapshot, alreadyPaid, ledger);
    Console.WriteLine($"  the job runs again by mistake: {firstRun} payments the first time, {secondRun} the second");
}

Console.WriteLine($"LDLM pays {Money(PerShare)} a share. Record date: {dayNames[RecordDay]} (day {RecordDay}). " +
                  $"Paid: day {PayDay}. Trades settle one business day later.");
foreach (var (day, account, qty) in trades)
    Console.WriteLine($"  day {day,2} ({dayNames[day]})  {account}  {(qty > 0 ? "buys" : "sells")} {Math.Abs(qty)}");
Console.WriteLine();
Report("1. pay whoever holds the shares on the day the dividend is paid", account => TradedPosition(account, PayDay));
Report("2. pay whoever had bought by the record date, settled or not", account => TradedPosition(account, RecordDay));
EntitlementBySnapshot();

record Entitlement(string Event, string Account, long Shares, string Tax);

record Payment(string Account, long Gross, long Withheld, long Net);
