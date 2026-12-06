using System.Globalization;

const int HoldDays = 5;
const long NewAccountTrust = 250_00;
string[] honest = ["TB-1001", "TB-2002", "TB-3108"];

var returnWindowDays = new Dictionary<string, int> { ["pull"] = 90, ["wire"] = 0, ["instant"] = 0 };
var clearedHistory = new SortedDictionary<string, long>(StringComparer.Ordinal)
{
    ["TB-1001"] = 2_000_00, ["TB-2002"] = 0, ["TB-3107"] = 0, ["TB-3108"] = 0,
};

(int Day, string Kind, string Account, long Cents, string? Rail)[] events =
[
    (0, "deposit", "TB-1001", 1_000_00, "pull"),
    (0, "deposit", "TB-2002", 5_000_00, "wire"),
    (0, "deposit", "TB-3107", 2_400_00, "pull"),
    (0, "deposit", "TB-3108", 800_00, "pull"),
    (1, "withdraw", "TB-2002", 5_000_00, null),
    (7, "withdraw", "TB-1001", 600_00, null),
    (9, "withdraw", "TB-3107", 2_400_00, null),
    (10, "withdraw", "TB-3108", 300_00, null),
    (41, "return", "TB-3107", 2_400_00, "pull"),
    (92, "withdraw", "TB-3108", 500_00, null),
];

string Money(long cents) =>
    (cents < 0 ? "-" : "") + "$" + (Math.Abs(cents) / 100m).ToString("N2", CultureInfo.InvariantCulture);

long HeldFor(Ledger ledger, string account, int day, int days) =>
    ledger.Deposits(account).Where(e => day < e.Day + days).Sum(e => e.Cents);

long StillReturnable(Ledger ledger, string account, int day) =>
    ledger.Deposits(account).Where(e => !e.Returned && day < e.Day + returnWindowDays[e.Rail!]).Sum(e => e.Cents);

long CanWithdraw(int design, Ledger ledger, string account, int day)
{
    var balance = ledger.Balance(account);
    if (design == 1) return Math.Max(0, balance - HeldFor(ledger, account, day, HoldDays));
    if (design == 2) return Math.Max(0, balance - HeldFor(ledger, account, day, returnWindowDays["pull"]));
    var returnable = StillReturnable(ledger, account, day);
    var finalMoney = Math.Max(0, balance - returnable);
    var atRiskAlready = Math.Max(0, returnable - balance);
    var trustLeft = Math.Max(0, Math.Max(clearedHistory[account], NewAccountTrust) - atRiskAlready);
    return finalMoney + Math.Min(balance - finalMoney, trustLeft);
}

string OnReturn(int design, Ledger ledger, string account, long cents, int day)
{
    if (design == 1) return "no pending deposit to return: sent to a manual queue, written off";
    if (design == 3) ledger.Deposits(account).First(e => e.Cents == cents && !e.Returned).Returned = true;
    ledger.Entries.Add(new Entry(day, account, "deposit_returned", -cents, null));
    return design == 2 ? "reversed with a new entry" : "reversed with a new entry, account restricted";
}

(Ledger Ledger, int RefusedHonest) Play(int design, int until, Action<string> say)
{
    var ledger = new Ledger();
    var refusedHonest = 0;
    foreach (var (day, kind, account, cents, rail) in events)
    {
        if (day > until) break;
        if (kind == "deposit")
        {
            ledger.Entries.Add(new Entry(day, account, "deposit", cents, rail));
        }
        else if (kind == "return")
        {
            say($"  day {day,2}  {account}  bank takes back {Money(cents)}: {OnReturn(design, ledger, account, cents, day)}");
        }
        else
        {
            var allowed = CanWithdraw(design, ledger, account, day);
            var paid = cents <= allowed ? cents : allowed;
            if (paid > 0) ledger.Entries.Add(new Entry(day, account, "withdraw", -paid, null));
            if (paid == cents)
            {
                say($"  day {day,2}  {account}  asks for {Money(cents),10}  paid");
            }
            else
            {
                if (honest.Contains(account)) refusedHonest++;
                var offer = allowed > 0 ? $"takes the {Money(allowed)} on offer" : "nothing available";
                say($"  day {day,2}  {account}  asks for {Money(cents),10}  refused, {offer}");
            }
        }
    }
    return (ledger, refusedHonest);
}

void Run(int design, string name)
{
    Console.WriteLine(name);
    var (ledger, refusedHonest) = Play(design, 999, Console.WriteLine);
    var lost = Math.Min(ledger.PaidOut("TB-3107"), 2_400_00);
    Console.WriteLine($"  the firm is out {Money(lost)}; honest withdrawals refused: {refusedHonest}\n");
}

void ExposureReport(int day)
{
    var (ledger, _) = Play(3, day, _ => { });
    Console.WriteLine($"Money that can still come back, day {day} (design 3)");
    long totalReturnable = 0, totalAtRisk = 0;
    foreach (var account in clearedHistory.Keys)
    {
        var returnable = StillReturnable(ledger, account, day);
        var atRisk = Math.Max(0, returnable - ledger.Balance(account));
        totalReturnable += returnable;
        totalAtRisk += atRisk;
        Console.WriteLine($"  {account}  can come back {Money(returnable),10}   already paid out against it {Money(atRisk),8}");
    }
    Console.WriteLine($"  total    can come back {Money(totalReturnable),10}   the most the firm can lose   {Money(totalAtRisk),8}");
}

Console.WriteLine("Four accounts, one quarter. TB-3107 will dispute its own deposit on day 41.\n");
Run(1, "1. hold five days, then the deposit is final");
Run(2, "2. hold every deposit for 90 days");
Run(3, "3. finality by rail, a limit on money that can still come back");
ExposureReport(10);

class Entry(int day, string account, string kind, long cents, string? rail)
{
    public int Day { get; } = day;
    public string Account { get; } = account;
    public string Kind { get; } = kind;
    public long Cents { get; } = cents;
    public string? Rail { get; } = rail;
    public bool Returned { get; set; }
}

class Ledger
{
    public List<Entry> Entries { get; } = [];
    public IEnumerable<Entry> Of(string account) => Entries.Where(e => e.Account == account);
    public long Balance(string account) => Of(account).Sum(e => e.Cents);
    public IEnumerable<Entry> Deposits(string account) => Of(account).Where(e => e.Kind == "deposit");
    public long PaidOut(string account) => -Of(account).Where(e => e.Kind == "withdraw").Sum(e => e.Cents);
}
