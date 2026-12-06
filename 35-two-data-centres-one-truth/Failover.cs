using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine("DC A loses power at 11:00:40.000; one order every 15 ms; every 3rd one fills at once\n");
Dr.Report("async copy to DC B (40 ms behind, 1.8 s behind during the backup job)", "async");
Console.WriteLine();
Dr.Report("sync copy to DC B (acknowledge after DC B has it)", "sync");
Console.WriteLine($"  added to every acknowledgement:            {Dr.Ms(Dr.RoundTripBMs)} of a 100 ms budget\n");
Dr.Placement();
Console.WriteLine();
Dr.Fencing();

static class Dr
{
    const int Cut = 40_000;
    const int First = -20_002, Every = 15;
    const int LocalMs = 2;
    public const int RoundTripBMs = 1;
    const int BackupStarts = 0;
    const int LagNormal = 40, LagBusy = 1_800;

    static IEnumerable<(int n, int t)> Orders()
    {
        int n = 0;
        for (int t = First; t < Cut; t += Every) yield return (++n, t);
    }

    static int Lag(int t) => t >= BackupStarts ? LagBusy : LagNormal;

    public static string Ms(double value) => $"{value:N1} ms";

    static (int acked, int inB, int missing, int missingFilled, int inFlight) Replicate(string mode)
    {
        int acked = 0, inB = 0, missing = 0, missingFilled = 0, inFlight = 0;
        foreach (var (n, t) in Orders())
        {
            int ackAt, reachesB;
            if (mode == "async")
            {
                ackAt = t + LocalMs;
                reachesB = ackAt + Lag(t);
            }
            else
            {
                reachesB = t + LocalMs + RoundTripBMs;
                ackAt = reachesB;
            }
            if (ackAt > Cut)
            {
                inFlight++;
                continue;
            }
            acked++;
            if (reachesB <= Cut) inB++;
            else
            {
                missing++;
                if (n % 3 == 0) missingFilled++;
            }
        }
        return (acked, inB, missing, missingFilled, inFlight);
    }

    public static void Report(string title, string mode)
    {
        var (acked, inB, missing, filled, inFlight) = Replicate(mode);
        Console.WriteLine(title);
        Console.WriteLine($"  acknowledged to customers before the cut:  {acked,5:N0}");
        Console.WriteLine($"  in DC B's journal when it took over:       {inB,5:N0}");
        Console.WriteLine($"  acknowledged but missing in DC B:          {missing,5:N0}   filled at an exchange: {filled}");
        Console.WriteLine($"  in flight at the cut, never acknowledged:  {inFlight,5:N0}");
    }

    public static void Placement()
    {
        Console.WriteLine("where accounts live: 64 partitions, DC A fails");
        var layouts = new (string name, string[] homes)[]
        {
            ("all active in DC A", Enumerable.Repeat("A", 64).ToArray()),
            ("half active in each", Enumerable.Range(0, 64).Select(i => i % 2 == 0 ? "A" : "B").ToArray()),
        };
        foreach (var (name, homes) in layouts)
        {
            int moving = homes.Count(h => h == "A");
            Console.WriteLine($"  {name,-22} {moving} of 64 partitions fail over; {moving * 100 / 64}% of accounts wait");
        }
    }

    public static void Fencing()
    {
        Console.WriteLine("15:10, DC A gets power back and its order manager restarts");
        var gateway = new Gateway(8);
        Console.WriteLine("  " + gateway.Send("DC B", 8, "new order for TB-1001"));
        Console.WriteLine("  " + gateway.Send("DC A", 7, "resend of an order it still thinks is open"));
        Console.WriteLine("  DC A rejoins as the passive copy and catches up from DC B");
    }
}

class Gateway(int epoch)
{
    readonly int current = epoch;

    public string Send(string sender, int epoch, string order)
    {
        if (epoch < current) return $"{sender} epoch {epoch}: {order} refused (current epoch {current})";
        return $"{sender} epoch {epoch}: {order} sent";
    }
}
