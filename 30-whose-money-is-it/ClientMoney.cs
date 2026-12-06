using System.Globalization;

const long Tolerance = 75_000_00;
const long Opening = 2_400_000_00;
const int StaleAfterDays = 1;

(int Day, string Ref, long Amount)[] ledger =
[
    (1, "DEP-501", 31_200_00), (1, "DEP-502", 80_000_00), (1, "DEP-506", 4_300_00), (1, "WD-301", -18_700_00), (1, "WD-302", -12_500_00),
    (2, "DEP-503", 22_000_00), (2, "DEP-504", 45_000_00), (2, "WD-303", -9_000_00),
    (3, "DEP-505", 27_500_00), (3, "WD-304", -30_000_00), (3, "WD-305", -6_400_00),
];

(int Day, string Ref, long Amount)[] bankStatement =
[
    (1, "DEP-502", 80_000_00), (1, "WD-302", -12_500_00), (1, "INV-7731", -40_000_00),
    (2, "DEP-501", 31_200_00), (2, "WD-301", -18_700_00), (2, "DEP-504", 45_000_00),
    (3, "DEP-503", 22_000_00), (3, "WD-303", -9_000_00), (3, "WD-304", -30_000_00),
];

long[] fullyPaid = [160, 100, 300];
long[] marginPledged = [200];
const long AtDepository = 760;
const long LentOut = 400;

string Money(long cents) =>
    (cents < 0 ? "-" : "") + "$" + (Math.Abs(cents) / 100m).ToString("N2", CultureInfo.InvariantCulture);

long Balance(IEnumerable<(int Day, string Ref, long Amount)> lines, int day) =>
    Opening + lines.Where(l => l.Day <= day).Sum(l => l.Amount);

void ByTotals(int day)
{
    long owed = Balance(ledger, day), held = Balance(bankStatement, day);
    var verdict = Math.Abs(held - owed) <= Tolerance ? "pass" : "FAIL";
    Console.WriteLine($"  day {day}  owed to customers {Money(owed)}   in the client bank account {Money(held)}   " +
                      $"difference {Money(held - owed),11}   {verdict}");
}

void ByItems()
{
    var bank = bankStatement.ToList();
    var explained = new HashSet<string>();
    foreach (var day in new[] { 1, 2, 3 })
    {
        long owed = Balance(ledger, day), held = Balance(bank, day);
        var ledgerSeen = ledger.Where(l => l.Day <= day).ToList();
        var bankSeen = bank.Where(l => l.Day <= day && !explained.Contains(l.Ref)).ToList();
        var oursOnly = ledgerSeen.Where(l => bankSeen.All(b => b.Ref != l.Ref)).ToList();
        var bankOnly = bankSeen.Where(b => ledgerSeen.All(l => l.Ref != b.Ref)).ToList();
        long inTransit = oursOnly.Sum(l => l.Amount), unexplained = bankOnly.Sum(b => b.Amount);
        Console.WriteLine($"  day {day}  difference {Money(held - owed)} = on its way {Money(-inTransit)} + unexplained {Money(unexplained)}");
        foreach (var (firstSeen, reference, amount) in oursOnly)
        {
            var age = day - firstSeen;
            var flag = age > StaleAfterDays ? "   <- older than a day: alert" : "";
            Console.WriteLine($"         {reference,-9} {Money(amount),11}  in our ledger, not at the bank, {age} day(s) old{flag}");
        }
        foreach (var (_, reference, amount) in bankOnly)
        {
            Console.WriteLine($"         {reference,-9} {Money(amount),11}  at the bank, not in our ledger   <- no customer behind it: alert now");
            var topUp = $"TOPUP-{reference}";
            bank.Add((day + 1, topUp, -amount));
            explained.Add(reference);
            explained.Add(topUp);
            Console.WriteLine($"         the firm pays {Money(-amount)} into the client account from its own money; it arrives tomorrow");
        }
    }
}

void Shares()
{
    long ownedOutright = fullyPaid.Sum(), onHand = AtDepository - LentOut, mayLend = marginPledged.Sum();
    Console.WriteLine("Shares of LDLM");
    Console.WriteLine($"  customers own outright: {ownedOutright}   pledged by margin customers, may be lent: {mayLend}");
    Console.WriteLine($"  at the depository in our name: {AtDepository}   of which lent out: {LentOut}   on hand: {onHand}");
    var missing = ownedOutright - onHand;
    Console.WriteLine($"  shares owned outright that we can't put our hands on: {Math.Max(0, missing)}" +
                      (missing > 0 ? $"   <- recall {missing} from the borrower today" : ""));
}

Console.WriteLine($"Client money over three days. The check passes if the totals agree within {Money(Tolerance)}.\n");
Console.WriteLine("1. compare two totals, with a tolerance for money in transit");
foreach (var day in new[] { 1, 2, 3 }) ByTotals(day);
Console.WriteLine("\n2. match every line by its reference, and explain what is left");
ByItems();
Console.WriteLine();
Shares();
