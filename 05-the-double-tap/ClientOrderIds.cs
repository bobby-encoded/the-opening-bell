using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

int lostReplies = Data.Requests.Count(r => r.ReplyLost);
Console.WriteLine($"8:51 on the train: {Data.Taps.Count} orders tapped, {Data.Requests.Length} requests sent, {lostReplies} replies lost");
Console.WriteLine();
Console.WriteLine($"  {"version",-40}{"placed",7}{"extra",7}{"lost",6}   maya's app shows");
var names = new Dictionary<int, string>
{
    [1] = "1. no key, the app retries",
    [2] = "2. same details within 5 s = retry",
    [3] = "3. client order ID, kept per server",
    [4] = "4. client order ID, kept in partition",
};
foreach (int v in new[] { 1, 2, 3, 4 })
{
    var r = Gateway.Run(v);
    Console.WriteLine($"  {names[v],-40}{r.Placed,7}{r.Extra,7}{r.Lost,6}   {r.MayaSees}");
}
Console.WriteLine();

var run4 = Gateway.Run(4);
Console.WriteLine("version 4, request by request");
foreach (var (t, tap, key, server, how, answer, replyLost) in run4.Trace)
{
    string who = Data.Taps[tap].Who;
    string note = replyLost ? "  (reply lost)" : "";
    Console.WriteLine($"  {t,4:F1} s  {who,-5}{Data.Details(tap),-22}{key,-14}server {server + 1}  {how,-5} -> {answer}{note}");
}
Console.WriteLine();

{
    string tap = "maya-1";
    var (account, key) = (Data.Taps[tap].Account, Data.Taps[tap].Key);
    string other = "buy 400 LDLM @ 41.20";
    var seen = run4.Memory[(account, key)];
    string answer = seen.Details != other ? "rejected: client order ID already used for a different order" : seen.Answer;
    Console.WriteLine($"same key, different order ({key}: {other})");
    Console.WriteLine($"  -> {answer}");
}

record Tap(string Who, string Account, string Side, int Qty, string Symbol, long Limit, string Key);
record Request(double T, string Tap, bool ReplyLost);

static class Data
{
    public const int Servers = 6;
    public const double Window = 5.0;

    public static readonly Dictionary<string, Tap> Taps = new()
    {
        ["maya-1"] = new("maya", "TB-1001", "buy", 40, "LDLM", 41_20, "maya-ph-0001"),
        ["leo-1"] = new("leo", "TB-2002", "sell", 50, "LDLM", 42_00, "leo-ph-0001"),
        ["leo-2"] = new("leo", "TB-2002", "sell", 50, "LDLM", 42_00, "leo-ph-0002"),
        ["leo-3"] = new("leo", "TB-2002", "buy", 20, "XNAM", 52_40, "leo-ph-0003"),
    };

    public static readonly Request[] Requests =
    [
        new(0.0, "maya-1", true),
        new(1.0, "leo-1", false),
        new(2.5, "leo-2", false),
        new(3.0, "maya-1", true),
        new(4.0, "leo-3", true),
        new(7.0, "leo-3", true),
        new(9.0, "maya-1", false),
        new(13.0, "leo-3", false),
    ];

    public static string Details(string tap)
    {
        var x = Taps[tap];
        return $"{x.Side} {x.Qty} {x.Symbol} @ {x.Limit / 100.0:F2}";
    }
}

class Partition
{
    readonly Dictionary<string, long> cash = new() { ["TB-1001"] = 2_000_00, ["TB-2002"] = 15_000_00 };
    readonly Dictionary<(string, string), int> shares = new() { [("TB-1001", "LDLM")] = 40, [("TB-2002", "LDLM")] = 200 };
    int nextId = 88201;
    public readonly Dictionary<string, int> Placed = Data.Taps.Keys.ToDictionary(k => k, _ => 0);

    public string Place(string tap)
    {
        var x = Data.Taps[tap];
        if (x.Side == "buy")
        {
            long cost = x.Qty * x.Limit;
            if (cash[x.Account] < cost) return "rejected: insufficient buying power";
            cash[x.Account] -= cost;
        }
        else
        {
            if (shares[(x.Account, x.Symbol)] < x.Qty) return "rejected: not enough shares";
            shares[(x.Account, x.Symbol)] -= x.Qty;
        }
        Placed[tap]++;
        return $"accepted TB-{nextId++}";
    }
}

record RunResult(int Placed, int Extra, int Lost, string MayaSees,
    List<(double T, string Tap, string Key, int Server, string How, string Answer, bool ReplyLost)> Trace,
    Dictionary<(string, string), (string Details, string Answer)> Memory);

static class Gateway
{
    public static RunResult Run(int version)
    {
        var p = new Partition();
        var perServer = Enumerable.Range(0, Data.Servers).Select(_ => new Dictionary<string, string>()).ToArray();
        var inPartition = new Dictionary<(string, string), (string Details, string Answer)>();
        var recent = new List<(double T, string Account, string Details, string Answer)>();
        var appShows = new Dictionary<string, string>();
        var trace = new List<(double, string, string, int, string, string, bool)>();

        for (int i = 0; i < Data.Requests.Length; i++)
        {
            var (t, tap, replyLost) = Data.Requests[i];
            int server = i % Data.Servers;
            var (account, key) = (Data.Taps[tap].Account, Data.Taps[tap].Key);
            string answer, how;

            if (version == 1)
            {
                (answer, how) = (p.Place(tap), "new");
            }
            else if (version == 2)
            {
                var match = recent.FirstOrDefault(r => r.Account == account && r.Details == Data.Details(tap) && t - r.T <= Data.Window);
                if (match.Answer is not null) (answer, how) = (match.Answer, "looks like a retry");
                else
                {
                    (answer, how) = (p.Place(tap), "new");
                    recent.Add((t, account, Data.Details(tap), answer));
                }
            }
            else if (version == 3)
            {
                var memory = perServer[server];
                if (memory.TryGetValue(key, out var seen)) (answer, how) = (seen, "seen");
                else
                {
                    (answer, how) = (p.Place(tap), "new");
                    memory[key] = answer;
                }
            }
            else
            {
                if (inPartition.TryGetValue((account, key), out var seen) && seen.Details != Data.Details(tap))
                    (answer, how) = ("rejected: client order ID already used for a different order", "reused");
                else if (inPartition.ContainsKey((account, key)))
                    (answer, how) = (seen.Answer, "seen");
                else
                {
                    (answer, how) = (p.Place(tap), "new");
                    inPartition[(account, key)] = (Data.Details(tap), answer);
                }
            }

            if (!replyLost) appShows[tap] = answer;
            trace.Add((t, tap, key, server, how, answer, replyLost));
        }

        int extra = p.Placed.Values.Sum(n => Math.Max(0, n - 1));
        int lost = p.Placed.Values.Count(n => n == 0);
        return new RunResult(p.Placed.Values.Sum(), extra, lost, appShows["maya-1"], trace, inPartition);
    }
}
