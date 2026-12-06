using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const int Accounts = 3_000;
const long Minimum = 30, Floor = 20, Target = 35;
int[] sweeps = [30, 60, 90];
const int Pace = 25;
const int LastMinute = 90;

var accounts = MakeAccounts();
var a = SweepEvery30(accounts, sweeps);
var b = Incremental(accounts);
Console.WriteLine($"LDLM falls from {Money(LdlmPrice(0))} to {Money(LdlmPrice(LastMinute))} between 10:05 and 11:05");
Console.WriteLine($"{Accounts:N0} margin accounts, {b.Holders:N0} hold LDLM; minimum {Minimum}% equity, forced sale below {Floor}%");
Console.WriteLine();
Console.WriteLine("1. sweep every 30 minutes (10:30, 11:00, 11:30), reading every account");
Console.WriteLine($"  accounts below the minimum:       {a.Below:N0}");
Console.WriteLine($"  minutes below before the call:    average {Average(a.Delays)}, worst {a.Delays.Max()}");
Console.WriteLine($"  forced sales:                     {a.SoldAccounts:N0} accounts, {a.SoldShares:N0} shares (everything)");
Console.WriteLine($"  most forced sales in one minute:  {a.Busiest:N0}");
Console.WriteLine($"  work:                             {sweeps.Length} sweeps x {Accounts:N0} = {a.Work:N0} account reads");
Console.WriteLine($"  to call within a minute instead:  {LastMinute + 1} sweeps x {Accounts:N0} = {(LastMinute + 1) * Accounts:N0} account reads");
Console.WriteLine();
Console.WriteLine("2. recompute on every price change, only for accounts that hold LDLM");
Console.WriteLine($"  accounts below the minimum:       {b.Below:N0}");
Console.WriteLine($"  minutes below before the call:    average {Average(b.Delays)}, worst {b.Delays.Max()}");
Console.WriteLine($"  forced sales:                     {b.SoldAccounts:N0} accounts, {b.SoldShares:N0} shares (only enough for {Target}%)");
Console.WriteLine($"  most forced sales in one minute:  {b.Busiest:N0} (pace limit {Pace})");
Console.WriteLine($"  work:                             {b.Work:N0} in-memory updates, spread over the hour");
Console.WriteLine();
var leo = accounts[0];
int crossedAt = b.Called[0];
Console.WriteLine("leo, TB-2002: 1,000 LDLM, $32,000.00 borrowed");
Console.WriteLine($"  falls below the minimum at {Clock(crossedAt)}");
Console.WriteLine($"  sweep:       call at {Clock(a.Called[0])}, deposit needed {Money(Needed(leo, LdlmPrice(a.Called[0])))}");
Console.WriteLine($"  incremental: call at {Clock(crossedAt)}, deposit needed {Money(Needed(leo, LdlmPrice(crossedAt)))}");

static string Money(long cents) => $"${cents / 100.0:N2}";
static string Clock(int minute) => $"{10 + minute / 60}:{minute % 60:00}";
static string Average(List<int> values)
{
    long tenths = (values.Sum() * 10L + values.Count / 2) / values.Count;
    return $"{tenths / 10}.{tenths % 10}";
}

static long LdlmPrice(int minute) => minute <= 5 ? 50_00 : 50_00 - 15 * (Math.Min(minute, 65) - 5);

static List<Account> MakeAccounts()
{
    var rng = new Lcg(1212);
    var list = new List<Account>();
    for (int i = 0; i < Accounts; i++)
    {
        long qty, loan;
        if (i == 0) { qty = 1_000; loan = 32_000_00; }
        else if (rng.Next(10) < 4)
        {
            qty = 100 + rng.Next(901);
            long startPct = 31 + rng.Next(30);
            loan = qty * 50_00 * (100 - startPct) / 100;
        }
        else { qty = 0; loan = 0; }
        list.Add(new Account(i, qty, loan));
    }
    return list;
}

static long Equity(Account a, long price) => a.Qty * price - a.Loan;

static bool Below(Account a, long price, long pct)
{
    long value = a.Qty * price;
    return value > 0 && Equity(a, price) * 100 < pct * value;
}

static long Needed(Account a, long price) =>
    Math.Max(0, (Minimum * a.Qty * price + 99) / 100 - Equity(a, price));

static Dictionary<int, int> FirstCrossings(List<Account> accounts)
{
    var crossed = new Dictionary<int, int>();
    for (int m = 0; m <= LastMinute; m++)
        foreach (var a in accounts)
            if (!crossed.ContainsKey(a.Id) && Below(a, LdlmPrice(m), Minimum)) crossed[a.Id] = m;
    return crossed;
}

static Result SweepEvery30(List<Account> accounts, int[] sweeps)
{
    var crossed = FirstCrossings(accounts);
    var called = new Dictionary<int, int>();
    var sold = new HashSet<int>();
    long soldShares = 0;
    int busiest = 0, reads = 0;
    foreach (var s in sweeps)
    {
        long price = LdlmPrice(s);
        int thisMinute = 0;
        foreach (var a in accounts)
        {
            reads++;
            if (!called.ContainsKey(a.Id) && Below(a, price, Minimum))
                called[a.Id] = s;
            if (!sold.Contains(a.Id) && Below(a, price, Floor))
            {
                sold.Add(a.Id);
                soldShares += a.Qty;
                thisMinute++;
            }
        }
        busiest = Math.Max(busiest, thisMinute);
    }
    var delays = called.Keys.Select(i => called[i] - crossed[i]).ToList();
    return new Result(crossed.Count, delays, sold.Count, soldShares, busiest, reads, 0, called);
}

static Result Incremental(List<Account> original)
{
    var crossed = FirstCrossings(original);
    var accounts = original.Select(a => a with { }).ToList();
    var holders = accounts.Where(a => a.Qty > 0).Select(a => a.Id).ToList();
    var called = new Dictionary<int, int>();
    var soldIds = new HashSet<int>();
    long soldShares = 0;
    int busiest = 0, updates = 0;
    var waiting = new List<int>();
    long previous = LdlmPrice(0);
    for (int m = 0; m <= LastMinute; m++)
    {
        long price = LdlmPrice(m);
        if (price != previous)
        {
            foreach (var id in holders)
            {
                var a = accounts[id];
                updates++;
                if (!called.ContainsKey(id) && Below(a, price, Minimum))
                    called[id] = m;
                if (Below(a, price, Floor) && !waiting.Contains(id)) waiting.Add(id);
            }
            previous = price;
        }
        waiting = waiting.OrderBy(i => Equity(accounts[i], price) * 10_000 / (accounts[i].Qty * price)).ThenBy(i => i).ToList();
        int thisMinute = 0;
        while (waiting.Count > 0 && thisMinute < Pace)
        {
            int id = waiting[0];
            waiting.RemoveAt(0);
            var a = accounts[id];
            long value = a.Qty * price, eq = Equity(a, price);
            long den = Target * price;
            long shares = (Target * value - 100 * eq + den - 1) / den;
            shares = Math.Min(shares, a.Qty);
            accounts[id] = a with { Qty = a.Qty - shares, Loan = a.Loan - shares * price };
            soldIds.Add(id);
            soldShares += shares;
            thisMinute++;
        }
        busiest = Math.Max(busiest, thisMinute);
    }
    var delays = called.Keys.Select(i => called[i] - crossed[i]).ToList();
    return new Result(crossed.Count, delays, soldIds.Count, soldShares, busiest, updates, holders.Count, called);
}

record Account(int Id, long Qty, long Loan);
record Result(int Below, List<int> Delays, int SoldAccounts, long SoldShares, int Busiest, int Work, int Holders,
              Dictionary<int, int> Called);

class Lcg(uint seed)
{
    uint state = seed;
    public long Next(long n)
    {
        state = unchecked(state * 1664525u + 1013904223u);
        return (state >> 8) % n;
    }
}
