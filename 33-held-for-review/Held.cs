using System.Globalization;

const string ListVersion = "2027-09-14.1";
const int MaxDistance = 2;
const int ReportWithinBusinessDays = 10;
string[] watchList = ["viktor testov"];

Payment[] payments =
[
    new("P-901", "TB-1001", "maya (own account)", 600_00, false),
    new("P-902", "TB-6120", "Viktor Testov", 18_000_00, true),
    new("P-903", "TB-4410", "Victor Teston", 2_500_00, false),
    new("P-904", "TB-2002", "Viktor Tostov", 950_00, false),
    new("P-905", "TB-4477", "Dana Cho", 1_200_00, false),
];

string Money(long cents) => "$" + (cents / 100m).ToString("N2", CultureInfo.InvariantCulture);

int Distance(string a, string b)
{
    var previous = Enumerable.Range(0, b.Length + 1).ToArray();
    for (var i = 1; i <= a.Length; i++)
    {
        var current = new int[b.Length + 1];
        current[0] = i;
        for (var j = 1; j <= b.Length; j++)
            current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + (a[i - 1] != b[j - 1] ? 1 : 0));
        previous = current;
    }
    return previous[^1];
}

bool Hit(string name) => watchList.Any(listed => Distance(name.ToLowerInvariant(), listed) <= MaxDistance);

string Summary(Dictionary<string, string> outcomes) =>
    string.Join(", ", outcomes.Values.GroupBy(v => v).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"));

void ScreenAndReject()
{
    Console.WriteLine("1. a match is rejected and the money goes back to the customer");
    var outcomes = payments.ToDictionary(p => p.Id, p => Hit(p.To) ? "returned" : "sent");
    var wronglyRefused = payments.Count(p => outcomes[p.Id] == "returned" && !p.Listed);
    var handedBack = payments.Where(p => outcomes[p.Id] == "returned" && p.Listed).Sum(p => p.Cents);
    Console.WriteLine($"  {Summary(outcomes)}");
    Console.WriteLine($"  honest payments refused: {wronglyRefused}; money that should have been frozen, handed back: {Money(handedBack)}\n");
}

void OnePersonDecides()
{
    Console.WriteLine("2. a match is held, and whoever picks it up can release it");
    var outcomes = payments.ToDictionary(p => p.Id, _ => "sent");
    var released = payments.Count(p => Hit(p.To));
    var sentToListed = payments.Where(p => p.Listed).Sum(p => p.Cents);
    Console.WriteLine($"  {Summary(outcomes)}");
    Console.WriteLine($"  held and released by one person: {released}; sent to a listed name: {Money(sentToListed)}\n");
}

void HeldForReview()
{
    Console.WriteLine("3. a match is held with the money set aside, and two people decide");
    var outcomes = new Dictionary<string, string>();
    var cases = new List<Case>();
    foreach (var p in payments)
    {
        if (Hit(p.To)) cases.Add(new Case(p, ListVersion));
        else outcomes[p.Id] = "sent";
    }
    Console.WriteLine($"  held: {cases.Count} payments, {Money(cases.Sum(c => c.Payment.Cents))} set aside: not sent, not returned, not spendable");
    var refused = 0;
    foreach (var c in cases)
    {
        c.Propose("sam", "release");
        if (!c.Decide("sam", true)) refused++;
        c.Decide("ines", !c.Payment.Listed);
        outcomes[c.Payment.Id] = c.State;
    }
    foreach (var c in cases)
    {
        var steps = string.Join("; ", c.History.Select(h => $"{h.Who} {h.What}"));
        Console.WriteLine($"  {c.Payment.Id}  {c.Payment.To,-14} {Money(c.Payment.Cents),10}  list {c.ListVersion}  {steps}");
    }
    var frozen = cases.Where(c => c.State == "frozen").Sum(c => c.Payment.Cents);
    var sentToListed = cases.Where(c => c.State == "sent" && c.Payment.Listed).Sum(c => c.Payment.Cents);
    Console.WriteLine($"  {Summary(outcomes)}");
    Console.WriteLine($"  own proposals refused: {refused}; sent to a listed name: {Money(sentToListed)}; " +
                      $"frozen: {Money(frozen)}, report due within {ReportWithinBusinessDays} business days");
}

var flagged = payments.Where(p => Hit(p.To)).Select(p => p.To);
Console.WriteLine($"{payments.Length} payments out. The screening list (version {ListVersion}) has one name: {watchList[0]}.");
Console.WriteLine($"Names within {MaxDistance} letters of it are flagged: {string.Join(", ", flagged)}. Only the first is the listed person.\n");
ScreenAndReject();
OnePersonDecides();
HeldForReview();

record Payment(string Id, string Account, string To, long Cents, bool Listed);

class Case(Payment payment, string listVersion)
{
    private string? proposedBy;
    private string? proposal;
    public Payment Payment { get; } = payment;
    public string ListVersion { get; } = listVersion;
    public string State { get; private set; } = "held";
    public List<(string Who, string What)> History { get; } = [];

    public void Propose(string who, string what)
    {
        proposedBy = who;
        proposal = what;
        History.Add((who, $"proposes {what}"));
    }

    public bool Decide(string who, bool agree)
    {
        if (who == proposedBy)
        {
            History.Add((who, "tries to approve their own proposal: refused"));
            return false;
        }
        if (agree)
        {
            State = proposal == "release" ? "sent" : "frozen";
            History.Add((who, $"approves {proposal}"));
        }
        else
        {
            State = proposal == "release" ? "frozen" : "held";
            History.Add((who, $"rejects {proposal}: {(State == "frozen" ? "blocks the payment" : "back to the queue")}"));
        }
        return true;
    }
}
