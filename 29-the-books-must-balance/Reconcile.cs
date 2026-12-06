using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var (accounts, opening, fills, busts) = BuildDay();
var bustSet = busts.ToHashSet();
var entries = JournalFrom(fills);
var ours = PositionsFrom(opening, entries);
var tonight = ClearingFile(Today, opening, fills, bustSet);
Console.WriteLine($"Tuesday: {accounts.Count:N0} accounts, {fills.Count:N0} fills, {busts.Count} busted by the exchange after the close\n");

var breaks = Compare(ours, tonight);
Console.WriteLine($"1. Tuesday night: our positions vs the clearing firm's file ({tonight.Rows.Count:N0} rows)");
Console.WriteLine($"  matched {tonight.Rows.Count - breaks.Count:N0}, breaks {breaks.Count}");
foreach (var (key, qOurs, qTheirs) in breaks)
    Console.WriteLine($"    {key.Account}  {key.Symbol}  ours {qOurs,4}  theirs {qTheirs,4}  diff {Signed(qOurs - qTheirs)}");
Console.WriteLine();

var overwritten = new Dictionary<Key, long>(ours);
foreach (var (key, _, qTheirs) in breaks)
    overwritten[key] = qTheirs;
var rebuilt = PositionsFrom(opening, entries);
int drift = overwritten.Count(kv => kv.Value != rebuilt[kv.Key]);
long paid = entries.Where(e => bustSet.Contains(e.Ref)).Sum(e => -e.Cash);
Console.WriteLine("2. The wrong fix: UPDATE our positions to match their file");
Console.WriteLine($"  breaks after the update: {Compare(overwritten, tonight).Count}");
Console.WriteLine($"  positions that no longer match the journal: {drift}");
Console.WriteLine($"  cash paid for shares the positions no longer show: {Money(paid)}");
Console.WriteLine("  entries explaining the change: 0\n");

var stale = ClearingFile("MON", opening, [], []);
var staleBreaks = Compare(ours, stale);
Console.WriteLine("3. Another night: the clearing firm resends the previous day's file by mistake");
Console.WriteLine($"  compared anyway: {staleBreaks.Count:N0} breaks; 'make ours match' would rewrite {staleBreaks.Count:N0} positions");
Console.WriteLine("  checked first:");
foreach (var (name, ok) in FileChecks(stale, accounts.ToHashSet(), tonight.Rows.Count))
    Console.WriteLine($"    {(ok ? "pass" : "FAIL")}  {name}");
Console.WriteLine("  -> file quarantined, clearing firm asked to resend; nothing compared\n");

Console.WriteLine("4. The right way, on Tuesday's file");
var checks = FileChecks(tonight, accounts.ToHashSet(), tonight.Rows.Count);
Console.WriteLine($"  file checks: {checks.Count(c => c.ok)} of {checks.Count} pass");
var byFill = fills.ToDictionary(f => f.Id);
var corrections = new List<Entry>();
int n = 0;
foreach (var (key, qOurs, qTheirs) in Compare(ours, tonight))
{
    string caseId = $"BRK-{++n:D3}";
    var explained = busts.Select(id => byFill[id]).Where(f => f.Account == key.Account && f.Symbol == key.Symbol).ToList();
    if (explained.Sum(f => f.Qty) == qOurs - qTheirs)
    {
        foreach (var f in explained)
            corrections.Add(new Entry(f.Account, f.Symbol, -f.Qty, f.Qty * f.Price, $"{caseId} reverses {f.Id} (exchange bust)"));
    }
    else
    {
        Console.WriteLine($"  {caseId} {key.Account} {key.Symbol}: not explained, stays open and escalates");
    }
}
foreach (var c in corrections.Where(c => c.Account == "TB-2002"))
    Console.WriteLine($"  {c.Account}  {c.Symbol}  {Signed(c.Qty)} shares  {Money(c.Cash)} back  {c.Ref}");
Console.WriteLine($"  correcting entries posted: {corrections.Count} (each points at its case)");
var fixedPos = PositionsFrom(opening, [.. entries, .. corrections]);
Console.WriteLine($"  breaks after corrections: {Compare(fixedPos, tonight).Count}");
Console.WriteLine($"  cases: {corrections.Count} closed, 0 open; positions edited by hand: 0");
Console.WriteLine($"  cash returned to customers: {Money(corrections.Sum(c => c.Cash))}");

static string Signed(long v) => v.ToString("+0;-0;+0");
static string Money(long cents) => (cents < 0 ? "-" : "") + $"${Math.Abs(cents) / 100.0:N2}";

static (List<string>, Dictionary<Key, long>, List<Fill>, List<string>) BuildDay()
{
    var accounts = new List<string> { "TB-1001", "TB-2002" };
    for (int i = 0; i < 2000; i++) accounts.Add($"TB-{3000 + i}");
    var opening = new Dictionary<Key, long>();
    foreach (var a in accounts)
        foreach (var s in Symbols)
            opening[new Key(a, s)] = Rng.Next(3) > 0 ? 10 * (1 + Rng.Next(50)) : 0;
    opening[new Key("TB-1001", "LDLM")] = 40;
    opening[new Key("TB-2002", "LDLM")] = 300;

    var raw = new List<(string a, string s, long qty, long price, long second)>();
    foreach (var a in accounts.Skip(2))
    {
        long count = Rng.Next(4);
        for (long i = 0; i < count; i++)
        {
            string s = Symbols[Rng.Next(3)];
            long qty = 1 + Rng.Next(100);
            if (Rng.Next(2) == 0 && opening[new Key(a, s)] >= qty) qty = -qty;
            long second = 9 * 3600 + 30 * 60 + Rng.Next(6 * 3600 + 30 * 60);
            if (s == "LDLM" && SpikeFrom <= second && second < SpikeTo)
                second -= 60;
            raw.Add((a, s, qty, Price[s] + Rng.Next(41) - 20, second));
        }
    }
    var spike = new List<(string, long)> { ("TB-2002", 15) };
    for (int i = 0; i < 6; i++)
    {
        string a = accounts[2 + (int)Rng.Next(2000)];
        spike.Add((a, 5 * (1 + Rng.Next(20))));
    }
    for (int i = 0; i < spike.Count; i++)
        raw.Add((spike[i].Item1, "LDLM", spike[i].Item2, 44_10 - i * 3, SpikeFrom + i / 2));
    var sorted = raw.OrderBy(f => f.second).ThenBy(f => f.a, StringComparer.Ordinal).ThenBy(f => f.s, StringComparer.Ordinal).ToList();
    var fills = sorted.Select((f, i) => new Fill($"F-{i + 1:D5}", f.a, f.s, f.qty, f.price, f.second)).ToList();
    var busts = fills.Where(f => f.Symbol == "LDLM" && SpikeFrom <= f.Second && f.Second < SpikeTo).Select(f => f.Id).ToList();
    return (accounts, opening, fills, busts);
}

static List<Entry> JournalFrom(List<Fill> fills) =>
    fills.Select(f => new Entry(f.Account, f.Symbol, f.Qty, -f.Qty * f.Price, f.Id)).ToList();

static Dictionary<Key, long> PositionsFrom(Dictionary<Key, long> opening, List<Entry> entries)
{
    var pos = new Dictionary<Key, long>(opening);
    foreach (var e in entries) pos[new Key(e.Account, e.Symbol)] += e.Qty;
    return pos;
}

static ClearingFile ClearingFile(string date, Dictionary<Key, long> opening, List<Fill> fills, HashSet<string> busts)
{
    var rows = new Dictionary<Key, long>(opening);
    foreach (var f in fills)
        if (!busts.Contains(f.Id)) rows[new Key(f.Account, f.Symbol)] += f.Qty;
    var body = rows.OrderBy(kv => kv.Key.Account, StringComparer.Ordinal).ThenBy(kv => kv.Key.Symbol, StringComparer.Ordinal)
                   .Select(kv => (kv.Key, kv.Value)).ToList();
    return new ClearingFile(date, ClearingFirm, body, body.Count, body.Sum(r => r.Value));
}

static List<(Key key, long ours, long theirs)> Compare(Dictionary<Key, long> ours, ClearingFile file)
{
    var theirs = file.Rows.ToDictionary(r => r.Key, r => r.Qty);
    return ours.Keys.Union(theirs.Keys)
        .OrderBy(k => k.Account, StringComparer.Ordinal).ThenBy(k => k.Symbol, StringComparer.Ordinal)
        .Select(k => (k, ours.GetValueOrDefault(k), theirs.GetValueOrDefault(k)))
        .Where(t => t.Item2 != t.Item3).ToList();
}

static List<(string name, bool ok)> FileChecks(ClearingFile file, HashSet<string> knownAccounts, int yesterdayRows)
{
    var keys = file.Rows.Select(r => r.Key).ToList();
    return
    [
        ("business date is today", file.Date == Today),
        ("sender is the clearing firm", file.Sender == ClearingFirm),
        ("row count matches the trailer", file.Rows.Count == file.TrailerRows),
        ("quantities add up to the trailer total", file.Rows.Sum(r => r.Qty) == file.TrailerTotal),
        ("no duplicate account and symbol", keys.Count == keys.Distinct().Count()),
        ("every account and symbol is known", keys.All(k => knownAccounts.Contains(k.Account) && Symbols.Contains(k.Symbol))),
        ("row count within 5% of yesterday's", Math.Abs(keys.Count - yesterdayRows) * 20 <= yesterdayRows),
    ];
}

record Key(string Account, string Symbol);
record Fill(string Id, string Account, string Symbol, long Qty, long Price, long Second);
record Entry(string Account, string Symbol, long Qty, long Cash, string Ref);
record ClearingFile(string Date, string Sender, List<(Key Key, long Qty)> Rows, int TrailerRows, long TrailerTotal);

static class Rng
{
    static ulong state = 2400;
    public static long Next(long n)
    {
        state = state * 6364136223846793005UL + 1442695040888963407UL;
        return (long)((state >> 33) % (ulong)n);
    }
}

partial class Program
{
    static readonly string[] Symbols = ["KTWK", "LDLM", "XNAM"];
    static readonly Dictionary<string, long> Price = new() { ["KTWK"] = 18_40, ["LDLM"] = 41_20, ["XNAM"] = 96_15 };
    const long SpikeFrom = 14 * 3600 + 31 * 60 + 5, SpikeTo = 14 * 3600 + 31 * 60 + 9;
    const string ClearingFirm = "CLEARCO";
    const string Today = "TUE";
}
