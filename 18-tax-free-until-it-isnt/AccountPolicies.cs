using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const int Year = Data.Year;

long contributed = Data.Total("TB-1002", Year, "contribution", Data.Ledger);
Console.WriteLine("maya's tax-free savings account TB-1002: room at Tally & Bell this year $1,000.00");
Console.WriteLine($"  contributions {Data.Money(contributed)}, withdrawal {Data.Money(Data.Total("TB-1002", Year, "withdrawal", Data.Ledger))}");
Console.WriteLine($"  room left: {Data.Money(1_000_00 - contributed)} (a withdrawal adds room back next January, not now)");
Console.WriteLine();

long amount = 900_00;
(string Name, Func<string, long, List<Entry>, string> Path, string Kind)[] paths =
[
    ("deposit screen", Scattered.DepositScreen, "contribution"),
    ("move money", Scattered.MoveMoney, "contribution"),
    ("support tool", Scattered.SupportTool, "contribution"),
    ("transfer from a TFSA", Scattered.TransferIn, "tfsa_transfer"),
];
Console.WriteLine($"{Data.Money(amount)} into TB-1002, scattered checks (each path tried alone, same account)");
foreach (var (name, path, _) in paths)
{
    string note = name == "transfer from a TFSA" ? "   <- wrong: a direct transfer uses no room" : "";
    Console.WriteLine($"  {name,-22} {path("TB-1002", amount, [.. Data.Ledger])}{note}");
}
Console.WriteLine();

Console.WriteLine($"{Data.Money(amount)} into TB-1002, one policy per account type (every path calls money_in)");
foreach (var (name, _, kind) in paths)
    Console.WriteLine($"  {name,-22} {Policies.MoneyIn("TB-1002", amount, kind, [.. Data.Ledger])}");
Console.WriteLine();

Console.WriteLine($"the same {Data.Money(amount)}, other account types, same call");
foreach (var (label, account, year) in new[] { ("cash      TB-1001", "TB-1001", Year), ("margin    TB-2002", "TB-2002", Year),
                                               ("RRSP      example", "RRSP-EX", Year), ("IRA (US)  example", "IRA-EX", Year - 1) })
    Console.WriteLine($"  {label,-22} {Policies.MoneyIn(account, amount, "contribution", [.. Data.Ledger], year)}");
Console.WriteLine();

List<Entry> scattered = [.. Data.Ledger, new("TB-1002", Year, "contribution", amount)];
List<Entry> fixedLedger = [.. Data.Ledger];
Policies.MoneyIn("TB-1002", amount, "contribution", fixedLedger);
var overScattered = Policies.RoomReport(scattered);
Console.WriteLine("nightly room report (rebuilt from the ledger)");
Console.WriteLine($"  scattered checks: {overScattered.Count} account over room: {string.Join(", ", overScattered)}" +
                  " (taxed 1% a month while it stays)");
Console.WriteLine($"  one policy:       {Policies.RoomReport(fixedLedger).Count} accounts over room");

record Entry(string Account, int Year, string Kind, long Amount);
record Account(string Type, Dictionary<int, long>? Room = null, Dictionary<int, long>? Limit = null);

static class Data
{
    public const int Year = 2025;

    public static readonly List<Entry> Ledger =
    [
        new("TB-1002", Year, "contribution", 500_00),
        new("TB-1002", Year, "withdrawal", 400_00),
        new("RRSP-EX", Year, "contribution", 9_500_00),
        new("IRA-EX", Year - 1, "contribution", 4_000_00),
    ];

    public static readonly Dictionary<string, Account> Accounts = new()
    {
        ["TB-1001"] = new("cash"),
        ["TB-1002"] = new("tfsa", Room: new() { [Year] = 1_000_00 }),
        ["TB-2002"] = new("margin"),
        ["RRSP-EX"] = new("rrsp", Room: new() { [Year] = 10_000_00 }),
        ["IRA-EX"] = new("ira", Limit: new() { [Year - 1] = 7_000_00, [Year] = 7_000_00 }),
    };

    public static long Total(string account, int year, string kind, List<Entry> ledger) =>
        ledger.Where(e => e.Account == account && e.Year == year && e.Kind == kind).Sum(e => e.Amount);

    public static string Money(long cents)
    {
        string sign = cents < 0 ? "-" : "";
        cents = Math.Abs(cents);
        return $"{sign}${cents / 100:N0}.{cents % 100:D2}";
    }
}

static class Scattered
{
    public static string DepositScreen(string account, long amount, List<Entry> ledger)
    {
        var acct = Data.Accounts[account];
        if (acct.Type == "tfsa")
        {
            long left = acct.Room![Data.Year] - Data.Total(account, Data.Year, "contribution", ledger);
            if (amount > left) return $"rejected: over room by {Data.Money(amount - left)}";
        }
        return "accepted";
    }

    public static string MoveMoney(string account, long amount, List<Entry> ledger)
    {
        var acct = Data.Accounts[account];
        if (acct.Type == "tfsa")
        {
            long net = Data.Total(account, Data.Year, "contribution", ledger) - Data.Total(account, Data.Year, "withdrawal", ledger);
            long left = acct.Room![Data.Year] - net;
            if (amount > left) return $"rejected: over room by {Data.Money(amount - left)}";
            return $"accepted (its check: {Data.Money(acct.Room[Data.Year])} - net {Data.Money(net)} = {Data.Money(left)} room)";
        }
        return "accepted";
    }

    public static string SupportTool(string account, long amount, List<Entry> ledger) =>
        "accepted (no check)";

    public static string TransferIn(string account, long amount, List<Entry> ledger) =>
        DepositScreen(account, amount, ledger);
}

interface IAccountPolicy
{
    (bool Ok, string Message) Check(string account, long amount, string kind, List<Entry> ledger, int taxYear);
}

class NoLimit : IAccountPolicy
{
    public (bool, string) Check(string account, long amount, string kind, List<Entry> ledger, int taxYear) =>
        (true, "accepted (no yearly limit)");
}

class Tfsa : IAccountPolicy
{
    public (bool, string) Check(string account, long amount, string kind, List<Entry> ledger, int taxYear)
    {
        if (kind == "tfsa_transfer") return (true, "accepted (direct transfer, uses no room)");
        long left = Data.Accounts[account].Room![Data.Year] - Data.Total(account, Data.Year, "contribution", ledger);
        if (amount > left) return (false, $"rejected: over room by {Data.Money(amount - left)} (room left {Data.Money(left)})");
        return (true, $"accepted (room left {Data.Money(left - amount)})");
    }
}

class Rrsp : IAccountPolicy
{
    const long Cushion = 2_000_00;
    public (bool, string) Check(string account, long amount, string kind, List<Entry> ledger, int taxYear)
    {
        long left = Data.Accounts[account].Room![Data.Year] - Data.Total(account, Data.Year, "contribution", ledger);
        if (amount <= left) return (true, $"accepted (room left {Data.Money(left - amount)})");
        if (amount - left <= Cushion) return (true, $"accepted with a warning: {Data.Money(amount - left)} over room, inside the cushion");
        return (false, $"rejected: over room by {Data.Money(amount - left)}");
    }
}

class Ira : IAccountPolicy
{
    public (bool, string) Check(string account, long amount, string kind, List<Entry> ledger, int taxYear)
    {
        long left = Data.Accounts[account].Limit![taxYear] - Data.Total(account, taxYear, "contribution", ledger);
        string label = taxYear == Data.Year - 1 ? "last year" : "this year";
        if (amount > left) return (false, $"rejected: over {label}'s limit by {Data.Money(amount - left)}");
        return (true, $"accepted for {label} (limit left {Data.Money(left - amount)})");
    }
}

static class Policies
{
    static readonly Dictionary<string, IAccountPolicy> ByType = new()
    {
        ["cash"] = new NoLimit(), ["margin"] = new NoLimit(), ["tfsa"] = new Tfsa(), ["rrsp"] = new Rrsp(), ["ira"] = new Ira(),
    };

    public static string MoneyIn(string account, long amount, string kind, List<Entry> ledger, int taxYear = Data.Year)
    {
        var policy = ByType[Data.Accounts[account].Type];
        var (ok, message) = policy.Check(account, amount, kind, ledger, taxYear);
        if (ok) ledger.Add(new(account, taxYear, kind, amount));
        return message;
    }

    public static List<string> RoomReport(List<Entry> ledger)
    {
        var over = new List<string>();
        foreach (var (account, acct) in Data.Accounts)
        {
            if (acct.Type != "tfsa") continue;
            long left = acct.Room![Data.Year] - Data.Total(account, Data.Year, "contribution", ledger);
            if (left < 0) over.Add($"{account} by {Data.Money(-left)}");
        }
        return over;
    }
}
