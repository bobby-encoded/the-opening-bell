using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine("part 1: 120 orders accepted on partition 17, then the leader dies");
var (has, lost) = Sim.JournalAfterCrash(120, 3, sync: false);
Console.WriteLine($"  async replica, 3 behind:      replica has {has}, accepted orders lost: {lost}");
(has, lost) = Sim.JournalAfterCrash(120, 3, sync: true);
Console.WriteLine($"  ack after the replica writes: replica has {has}, accepted orders lost: {lost}");
Console.WriteLine();

int n = Sim.InFlight.Length;
Console.WriteLine($"part 2: {n} orders on their way to the exchange when the leader died");
var (gw, late) = Sim.ResendEverything();
Console.WriteLine("  resend everything, no fencing:");
Console.WriteLine($"    orders at the exchange:     {gw.Orders.Count} for {n} the customers sent ({gw.Orders.Count - n} duplicates)");
Console.WriteLine($"    old leader's late sends:    {late} accepted");
Console.WriteLine($"    leo's KTWK:                 {gw.Shares("TB-2002", "KTWK")} shares (he asked for 300)");

var (gw2, known, resent, late2) = Sim.FenceThenAsk();
Console.WriteLine("  fence, then ask the exchange:");
Console.WriteLine($"    asked about {n}:              {known.Count} known ({Sim.Describe(gw2, known)}), {n - known.Count} never arrived");
Console.WriteLine($"    resent under the same ID:   {resent}");
Console.WriteLine($"    old leader's late sends:    {late2} accepted, {gw2.Refused} refused (epoch 41 < 42)");
Console.WriteLine($"    orders at the exchange:     {gw2.Orders.Count} for {n} the customers sent ({gw2.Orders.Count - n} duplicates)");
Console.WriteLine($"    leo's KTWK:                 {gw2.Shares("TB-2002", "KTWK")} shares");

record Order(string ClId, string Account, string Side, int Qty, string Symbol);
record Placed(string Account, int Qty, string Symbol, string Status, int Filled);

static class Sim
{
    public static readonly Order[] InFlight =
    [
        new("p17-88406", "TB-2002", "buy", 300, "KTWK"),
        new("p17-88407", "TB-3141", "buy", 50, "XNAM"),
        new("p17-88408", "TB-2718", "sell", 20, "LDLM"),
        new("p17-88409", "TB-1717", "buy", 100, "LDLM"),
        new("p17-88410", "TB-4401", "buy", 10, "XNAM"),
        new("p17-88411", "TB-5150", "sell", 80, "KTWK"),
        new("p17-88412", "TB-6262", "buy", 25, "LDLM"),
    ];
    public const int ReachedExchange = 4;

    public static (int has, int lost) JournalAfterCrash(int accepted, int replicaLag, bool sync)
    {
        int replicaHas = sync ? accepted : accepted - replicaLag;
        return (replicaHas, accepted - replicaHas);
    }

    public static (ExchangeGateway gw, int late) ResendEverything()
    {
        var gw = new ExchangeGateway(checkEpoch: false);
        foreach (var o in InFlight.Take(ReachedExchange)) gw.Send(17, 41, o);

        for (int i = 0; i < InFlight.Length; i++)
            gw.Send(17, 42, InFlight[i] with { ClId = $"p17-r{i + 1:D5}" });

        int late = InFlight.Skip(ReachedExchange).Count(o => gw.Send(17, 41, o) == "accepted");
        return (gw, late);
    }

    public static (ExchangeGateway gw, List<Order> known, int resent, int late) FenceThenAsk()
    {
        var gw = new ExchangeGateway(checkEpoch: true);
        foreach (var o in InFlight.Take(ReachedExchange)) gw.Send(17, 41, o);

        gw.RegisterLeader(17, 42);

        var known = new List<Order>();
        var missing = new List<Order>();
        foreach (var o in InFlight) (gw.Status(o.ClId) is not null ? known : missing).Add(o);

        int resent = missing.Count(o => gw.Send(17, 42, o) == "accepted");

        int late = InFlight.Skip(ReachedExchange).Count(o => gw.Send(17, 41, o) == "accepted");
        return (gw, known, resent, late);
    }

    public static string Describe(ExchangeGateway gw, List<Order> orders)
    {
        var counts = new List<(string status, int n)>();
        foreach (var o in orders)
        {
            string s = gw.Status(o.ClId)!.Status;
            int i = counts.FindIndex(c => c.status == s);
            if (i < 0) counts.Add((s, 1)); else counts[i] = (s, counts[i].n + 1);
        }
        return string.Join(", ", counts.Select(c => $"{c.n} {c.status}"));
    }
}

class ExchangeGateway(bool checkEpoch)
{
    static readonly Dictionary<string, (string status, double share)> Outcome = new()
    {
        ["TB-2002"] = ("filled", 1.0), ["TB-3141"] = ("filled", 1.0),
        ["TB-2718"] = ("partly filled", 0.5), ["TB-1717"] = ("open", 0.0),
        ["TB-4401"] = ("filled", 1.0), ["TB-5150"] = ("open", 0.0), ["TB-6262"] = ("filled", 1.0),
    };

    readonly Dictionary<int, int> highestEpoch = [];
    public readonly Dictionary<string, Placed> Orders = [];
    public int Refused;

    public void RegisterLeader(int partition, int epoch) =>
        highestEpoch[partition] = Math.Max(epoch, highestEpoch.GetValueOrDefault(partition));

    public string Send(int partition, int epoch, Order o)
    {
        if (checkEpoch && epoch < highestEpoch.GetValueOrDefault(partition))
        {
            Refused++;
            return "refused: stale epoch";
        }
        if (Orders.ContainsKey(o.ClId)) return "refused: duplicate ID";
        var (status, share) = Outcome[o.Account];
        Orders[o.ClId] = new Placed(o.Account, o.Qty, o.Symbol, status, (int)(o.Qty * share));
        return "accepted";
    }

    public Placed? Status(string clId) => Orders.GetValueOrDefault(clId);

    public int Shares(string account, string symbol) =>
        Orders.Values.Where(p => p.Account == account && p.Symbol == symbol).Sum(p => p.Filled);
}
