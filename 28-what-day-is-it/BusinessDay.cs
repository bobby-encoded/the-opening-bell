using System.Globalization;

const int CrashAfterInterestPostings = 2;
var friday = new DateOnly(2027, 5, 21);
var holidays = new Dictionary<string, Dictionary<DateOnly, string>>
{
    ["Toronto"] = new() { [new DateOnly(2027, 5, 24)] = "Victoria Day" },
    ["New York"] = new() { [new DateOnly(2027, 5, 31)] = "Memorial Day" },
};
(string Id, string Account, string Symbol, string Market)[] trades =
[
    ("T-1", "TB-1001", "LDLM", "Toronto"),
    ("T-2", "TB-2002", "LDLM", "Toronto"),
    ("T-3", "TB-2002", "XNAM.U", "New York"),
];
string[] marginAccounts = ["TB-2002", "TB-3301", "TB-3302", "TB-3303"];
const int NextTradeDateStartsAtHour = 20;
DateTime[] nightTrades = [new(2027, 5, 23, 21, 30, 0), new(2027, 5, 24, 2, 15, 0), new(2027, 5, 27, 21, 5, 0)];
string[] steps = ["settle trades that are due", "charge margin interest", "build statements"];

string Show(DateOnly day) => day.ToString("ddd dd MMM", CultureInfo.InvariantCulture);

bool IsWeekend(DateOnly day) => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

DateOnly NextCalendarDay(DateOnly day, string market) => day.AddDays(1);

DateOnly SkipWeekends(DateOnly day, string market)
{
    day = day.AddDays(1);
    while (IsWeekend(day)) day = day.AddDays(1);
    return day;
}

DateOnly NextBusinessDay(DateOnly day, string market)
{
    day = day.AddDays(1);
    while (IsWeekend(day) || holidays[market].ContainsKey(day)) day = day.AddDays(1);
    return day;
}

void SettlementDates()
{
    Console.WriteLine($"A trade on {Show(friday)}. Monday {Show(new DateOnly(2027, 5, 24))} is a holiday in Toronto and a normal day in New York.");
    Console.WriteLine("  rule                          LDLM (Toronto)   XNAM.U (New York)");
    (string, Func<DateOnly, string, DateOnly>)[] rules =
    [
        ("trade date + 1 day", NextCalendarDay), ("skip weekends", SkipWeekends), ("a calendar for each market", NextBusinessDay),
    ];
    foreach (var (name, rule) in rules)
        Console.WriteLine($"  {name,-28}  {Show(rule(friday, "Toronto")),-15}  {Show(rule(friday, "New York"))}");
    Console.WriteLine();
}

DateOnly TradeDate(DateTime executedAt)
{
    var day = DateOnly.FromDateTime(executedAt);
    return executedAt.Hour < NextTradeDateStartsAtHour ? day : NextBusinessDay(day, "New York");
}

void NightSession()
{
    Console.WriteLine("Trades in New York's night session (Eastern time)");
    Console.WriteLine("  executed            the date on the clock   the trade date");
    foreach (var executedAt in nightTrades)
    {
        var stamp = executedAt.ToString("ddd dd MMM HH:mm", CultureInfo.InvariantCulture);
        Console.WriteLine($"  {stamp}    {Show(DateOnly.FromDateTime(executedAt)),-21}   {Show(TradeDate(executedAt))}");
    }
    Console.WriteLine();
}

List<string> Due(Night night, Func<DateOnly, string, DateOnly> settleRule, DateOnly asOf) =>
    trades.Where(t => settleRule(friday, t.Market) <= asOf && night.Settled.All(s => s.Trade != t.Id))
          .Select(t => t.Id).ToList();

void ChargeInterest(Night night, DateOnly forDay, string? key)
{
    foreach (var account in marginAccounts)
    {
        if (key is not null && night.Done.Contains(key + "|" + account)) continue;
        if (night.CrashesLeft > 0 && night.Interest.Count == CrashAfterInterestPostings)
        {
            night.CrashesLeft = 0;
            throw new Crash();
        }
        night.Interest.Add((account, forDay));
        if (key is not null) night.Done.Add(key + "|" + account);
    }
}

(Night, int) ByTheWallClock()
{
    var night = new Night();
    DateOnly friNight = friday, satMorning = friday.AddDays(1);
    var attempts = 0;
    try
    {
        attempts++;
        night.Settled.AddRange(Due(night, NextCalendarDay, friNight).Select(id => (id, friNight)));
        ChargeInterest(night, satMorning, null);
    }
    catch (Crash)
    {
        attempts++;
        night.Settled.AddRange(Due(night, NextCalendarDay, satMorning).Select(id => (id, satMorning)));
        ChargeInterest(night, satMorning, null);
        night.Statements.Add(satMorning);
    }
    return (night, attempts);
}

(Night, int) ByTheBusinessDate()
{
    var night = new Night();
    var businessDate = friday;
    var attempts = 0;
    while (true)
    {
        attempts++;
        try
        {
            foreach (var step in steps)
            {
                var key = businessDate.ToString("O", CultureInfo.InvariantCulture) + "|" + step;
                if (night.Done.Contains(key)) continue;
                if (step == steps[0])
                    night.Settled.AddRange(Due(night, NextBusinessDay, businessDate).Select(id => (id, businessDate)));
                else if (step == steps[1])
                    ChargeInterest(night, businessDate, key);
                else
                    night.Statements.Add(businessDate);
                night.Done.Add(key);
            }
            return (night, attempts);
        }
        catch (Crash)
        {
        }
    }
}

void Describe(string title, (Night Night, int Attempts) result)
{
    var (night, attempts) = result;
    Console.WriteLine(title);
    var chargedTwice = marginAccounts.Count(a => night.Interest.Count(i => i.Account == a) > 1);
    var interestDays = night.Interest.Select(i => i.Day).Distinct().OrderBy(d => d);
    Console.WriteLine($"  attempts: {attempts}");
    Console.WriteLine($"  Friday's trades settled tonight: {night.Settled.Count} of {trades.Length}   (none are due before Monday)");
    Console.WriteLine($"  interest postings: {night.Interest.Count} for {marginAccounts.Length} accounts, " +
                      $"dated {string.Join(", ", interestDays.Select(Show))}; accounts charged twice: {chargedTwice}");
    Console.WriteLine($"  statements dated: {string.Join(", ", night.Statements.Select(Show))}\n");
}

SettlementDates();
NightSession();
Console.WriteLine("The nightly run starts Friday at 22:00, crashes at 00:20 on Saturday while charging interest, and is restarted at 01:00.\n");
Describe("1. every step asks the clock what day it is, and a restart starts from the top", ByTheWallClock());
Describe("2. the run is given its business date, and each finished piece is written down", ByTheBusinessDate());

class Crash : Exception;

class Night
{
    public List<(string Trade, DateOnly Day)> Settled { get; } = [];
    public List<(string Account, DateOnly Day)> Interest { get; } = [];
    public List<DateOnly> Statements { get; } = [];
    public HashSet<string> Done { get; } = [];
    public int CrashesLeft { get; set; } = 1;
}
