using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Step[] mayaWeek =
[
    new("Mon 19:40", "deposit", Amount: 1_000_00),
    new("Tue 09:31", "buy", Shares: 24, Price: 41_00),
    new("Wed 16:00", "settle", Day: "Tue"),
    new("Fri 10:00", "return"),
];

Step[] stolenWeek =
[
    new("Mon 20:05", "deposit", Amount: 3_000_00),
    new("Tue 09:35", "buy", Shares: 70, Price: 41_00),
    new("Tue 09:36", "buy", Shares: 24, Price: 41_00),
    new("Wed 09:40", "sell", Price: 41_10),
    new("Wed 16:00", "settle", Day: "Tue"),
    new("Thu 09:00", "withdraw"),
    new("Thu 16:00", "settle", Day: "Wed"),
    new("Fri 10:00", "return"),
];

Run("design 1: one cash number (as built), maya", new OneNumber(), mayaWeek);
Console.WriteLine();
var stolen1 = new OneNumber();
Run("design 1: one cash number, an account opened with stolen bank details", stolen1, stolenWeek);
Console.WriteLine($"  nothing left to sell; the firm is out {M.Money(stolen1.FirmLoss())}");
Console.WriteLine();
SecondCounter();
Console.WriteLine();
Run("design 3: one ledger, balances projected from it, maya", new Ledger(), mayaWeek);
Console.WriteLine("  her 24 LDLM stay in the account; she can sell them to cover, or deposit $984.00");
Console.WriteLine();
var stolen3 = new Ledger();
Run("design 3: one ledger, the stolen-details account", stolen3, stolenWeek);
Console.WriteLine($"  the firm is out {M.Money(stolen3.FirmLoss())}");

static void Run(string title, IAccount account, Step[] week)
{
    Console.WriteLine(title);
    foreach (var s in week)
    {
        string result = account.Do(s.When[..3], s);
        Console.WriteLine($"  {s.When}  {Label(s),-24} {result,-28} {account.Balances()}");
    }
}

static string Label(Step s) => s.Kind switch
{
    "deposit" => $"deposit {M.Money(s.Amount)}",
    "buy" => $"buy {s.Shares} LDLM at {M.Money(s.Price)}",
    "sell" => $"sell all at {M.Money(s.Price)}",
    "settle" => $"{s.Day}'s trades settle",
    "withdraw" => "withdraw it all",
    _ => "deposit returned",
};

static void SecondCounter()
{
    Console.WriteLine("design 2: a second counter, kept in step by hand");
    long cash = 0, withdrawable = 0, settled = 0;
    (string text, long dCash, long dWithdrawable, long dSettled, string note)[] steps =
    [
        ("deposit $500.00 (pending)",  500_00,   0,            0,      ""),
        ("the deposit clears",         0,        500_00,       500_00, ""),
        ("dividend $3.10",             3_10,     0,            3_10,   "the dividend job only knows about cash"),
        ("deposit $200.00 (pending)",  200_00,   0,            0,      ""),
        ("that deposit is returned",   -200_00,  -200_00,      0,      "subtracted from a number that never had it"),
    ];
    foreach (var (text, dCash, dWithdrawable, dSettled, note) in steps)
    {
        cash += dCash;
        withdrawable += dWithdrawable;
        settled += dSettled;
        string line = $"  {text,-27} cash {M.Money(cash)}, withdrawable {M.Money(withdrawable)}";
        Console.WriteLine($"{line,-70}{note}".TrimEnd());
    }
    Console.WriteLine($"  the entries say: {M.Money(settled)} settled, all of it can be withdrawn");
}

record Step(string When, string Kind, long Amount = 0, int Shares = 0, long Price = 0, string Day = "");

static class M
{
    public static string Money(long cents) => (cents < 0 ? "-" : "") + $"${Math.Abs(cents) / 100:N0}.{Math.Abs(cents) % 100:D2}";
}

interface IAccount
{
    string Do(string day, Step s);
    string Balances();
    long FirmLoss();
}

class OneNumber : IAccount
{
    long cash, shares, deposit;

    public string Do(string day, Step s)
    {
        switch (s.Kind)
        {
            case "deposit":
                cash += s.Amount;
                deposit = s.Amount;
                return "credited";
            case "buy":
                if (cash < s.Shares * s.Price) return "rejected";
                cash -= s.Shares * s.Price;
                shares += s.Shares;
                return "accepted";
            case "sell":
                long proceeds = shares * s.Price;
                cash += proceeds;
                shares = 0;
                return $"sold for {M.Money(proceeds)}";
            case "withdraw":
                long amount = cash;
                cash -= amount;
                return $"paid {M.Money(amount)}";
            case "return":
                cash -= deposit;
                return "returned";
            default:
                return "settled";
        }
    }

    public string Balances() => $"cash {M.Money(cash)}, can withdraw {M.Money(Math.Max(0, cash))}";
    public long FirmLoss() => shares == 0 ? Math.Max(0, -cash) : 0;
}

class Ledger : IAccount
{
    class Entry(string kind, long amount, string status, string day)
    {
        public string Kind = kind, Status = status, Day = day;
        public long Amount = amount;
    }

    const long InstantLimit = 1_000_00;
    readonly List<Entry> entries = [];
    long shares;

    long Total(string status, params string[] kinds) =>
        entries.Where(e => e.Status == status && (kinds.Length == 0 || kinds.Contains(e.Kind))).Sum(e => e.Amount);

    long ToTrade()
    {
        long settled = Total("settled");
        long owedOut = Total("pending", "buy", "withdraw");
        long comingIn = Total("pending", "sell");
        long onTheWay = Math.Min(Total("pending", "deposit"), InstantLimit);
        return settled + owedOut + comingIn + onTheWay;
    }

    long ToWithdraw() => Math.Max(0, Total("settled") + Total("pending", "buy", "withdraw"));

    long Owed() => Math.Max(0, -(Total("settled") + Total("pending")));

    public string Do(string day, Step s)
    {
        switch (s.Kind)
        {
            case "deposit":
                entries.Add(new("deposit", s.Amount, "pending", day));
                return "pending";
            case "buy":
                if (ToTrade() < s.Shares * s.Price) return "rejected";
                entries.Add(new("buy", -s.Shares * s.Price, "pending", day));
                shares += s.Shares;
                return "accepted";
            case "sell":
                long proceeds = shares * s.Price;
                entries.Add(new("sell", proceeds, "pending", day));
                shares = 0;
                return $"sold for {M.Money(proceeds)}";
            case "withdraw":
                long amount = ToTrade();
                if (ToWithdraw() < amount) return $"rejected, {M.Money(ToWithdraw())} has settled";
                entries.Add(new("withdraw", -amount, "pending", day));
                return $"paid {M.Money(amount)}";
            case "return":
                foreach (var e in entries.Where(e => e.Kind == "deposit" && e.Status == "pending"))
                    e.Status = "returned";
                return "returned";
            default:
                foreach (var e in entries.Where(e => (e.Kind == "buy" || e.Kind == "sell") && e.Day == s.Day && e.Status == "pending"))
                    e.Status = "settled";
                return "settled";
        }
    }

    public string Balances() =>
        $"to trade {M.Money(Math.Max(0, ToTrade()))}, to withdraw {M.Money(ToWithdraw())}"
        + (Owed() > 0 ? $", owed {M.Money(Owed())}" : "");

    public long FirmLoss() => shares == 0 ? Owed() : 0;
}
