using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var (versions, _) = Sim.Deploy(automated: false);
Console.WriteLine("the summer deploy: 8 routers, router 8 missed, the old SWEEP flag reused for the venue split");
var r = Sim.Run(versions, "SWEEP", 480);
Console.WriteLine($"  {Sim.Clock(0)} to {Sim.Clock(480)}  router 8 sweeps:                   {r.Sent,9:N0} orders sent");
r = Sim.Run(versions, "SWEEP", 600, rollbackAt: 480);
Console.WriteLine($"  {Sim.Clock(480)}             'roll back' routers 1-7, flag left on: all 8 sweep");
Console.WriteLine($"  {Sim.Clock(600)}             someone pulls the exchange sessions");
Console.WriteLine($"  customer orders: {r.CustomerOrders:N0}   orders sent: {r.Sent:N0}   shares no customer asked for: {r.Unwanted:N0}");
Console.WriteLine();

Console.WriteLine("the same bad deploy, with limits in the gateway (outside the router)");
r = Sim.Run(versions, "SWEEP", 600, gatewayLimits: true);
Console.WriteLine($"  router 8 over {Sim.RateLimit}/s for 2 s: kill switch cut it off at {Sim.Clock(r.StoppedAt ?? 0)}; routers cut off: {r.Killed}");
Console.WriteLine($"  customer orders: {r.CustomerOrders:N0}   orders sent: {r.Sent:N0}   refused: {r.Refused:N0}   shares no customer asked for: {r.Unwanted:N0}");
Console.WriteLine();

Console.WriteLine("automated deploy, version check, new flag name, sweep code deleted");
var (versions2, mayFlag) = Sim.Deploy(automated: true);
Console.WriteLine($"  versions: {string.Join(' ', versions2)}");
Console.WriteLine($"  turn on VENUE_SPLIT? {(mayFlag ? "yes" : "no: router 8 reports 4.11, deploy stopped")}");
r = Sim.Run(versions2, mayFlag ? "VENUE_SPLIT" : null, 600);
Console.WriteLine($"  customer orders: {r.CustomerOrders:N0}   orders sent: {r.Sent:N0}   shares no customer asked for: {r.Unwanted:N0}");

record Result(int CustomerOrders, int Sent, int Unwanted, int Refused, int? StoppedAt, int Killed);

static class Sim
{
    const int Servers = 8;
    const int SessionRate = 800;
    public const int RateLimit = 50;
    const int Open = 9 * 3600 + 30 * 60;

    public static string Clock(int t)
    {
        int s = Open + t;
        return $"{s / 3600}:{s % 3600 / 60:D2}:{s % 60:D2}";
    }

    public static Result Run(string[] start, string? flag, int seconds, int? rollbackAt = null, bool gatewayLimits = false)
    {
        long seed = 22;
        var versions = (string[])start.Clone();
        var sweeping = Enumerable.Range(0, Servers).Select(_ => new List<int[]>()).ToArray();
        var killed = new bool[Servers];
        var breach = new int[Servers];
        int customerOrders = 0, sent = 0, unwanted = 0, refused = 0;
        int? stoppedAt = null;

        for (int t = 0; t < seconds; t++)
        {
            if (t == rollbackAt)
            {
                versions = Enumerable.Repeat("4.11", Servers).ToArray();
            }

            for (int s = 0; s < Servers; s++)
            {
                if ((t + s) % 4 != 0) continue;
                customerOrders++;
                seed = (1103515245L * seed + 12345) % (1L << 31);
                int qty = 10 + (int)(seed % 191);
                int target = s;
                if (killed[target]) target = (s + 1) % Servers;
                if (versions[target] == "4.11" && flag == "SWEEP")
                    sweeping[target].Add([qty, 0]);
                else
                    sent++;
            }

            for (int s = 0; s < Servers; s++)
            {
                if (killed[s] || sweeping[s].Count == 0) continue;
                int attempts = SessionRate;
                int allowed = gatewayLimits ? Math.Min(attempts, RateLimit) : attempts;
                if (gatewayLimits && attempts > RateLimit) breach[s]++;
                for (int i = 0; i < allowed; i++)
                {
                    var order = sweeping[s][i % sweeping[s].Count];
                    if (gatewayLimits && order[1] >= order[0])
                    {
                        refused++;
                        continue;
                    }
                    order[1]++;
                    sent++;
                }
                refused += attempts - allowed;
                if (gatewayLimits && breach[s] >= 2)
                {
                    killed[s] = true;
                    stoppedAt ??= t + 1;
                }
            }
        }

        foreach (var list in sweeping)
            unwanted += list.Sum(o => Math.Max(0, o[1] - o[0]));
        return new Result(customerOrders, sent, unwanted, refused, stoppedAt, killed.Count(k => k));
    }

    public static (string[] versions, bool mayFlag) Deploy(bool automated)
    {
        var versions = Enumerable.Repeat("4.12", Servers).ToArray();
        versions[7] = "4.11";
        if (!automated) return (versions, true);
        return (versions, versions.Distinct().Count() == 1);
    }
}
