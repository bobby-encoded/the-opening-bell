using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine("maya's phone, 10 symbols, tunnel 9:30:10 to 9:31:10, weak signal after; her screen at 9:31:40");
Console.WriteLine($"  {"",-30}{"buffer",12}{"LDLM age",11}{"XNAM",8}{"server",10}{"out of",9}");
Console.WriteLine($"  {"",-30}{"per client",12}{"on screen",11}{"behind",8}{"memory",10}{"memory",9}");
Show("unbounded queue (as it ran)", Quotes.Run("unbounded"));
Show("unbounded, 48 GB server", Quotes.Run("unbounded", 49_152), 49_152);
Show("bounded 1,000, drop oldest", Quotes.Run("bounded"));
Show("conflate, latest wins", Quotes.Run("conflate"));
var last = Quotes.Run("close");
Show("+ close at 30 s, snapshot", last);
Console.WriteLine();
Console.WriteLine($"with close: connection closed at {Quotes.Clock(last.ClosedAt)}, resubscribed at {Quotes.Clock(last.ReconnectedAt)} with a snapshot of 10 prices");

static void Show(string label, Result r, long memoryMb = 12_288)
{
    string oom = r.OomAt >= 0 ? Quotes.Clock(r.OomAt) : "never";
    string peak = Tenths(Math.Min(r.PeakMb, memoryMb), 1024) + " GB";
    string buffer = r.PeakBytes >= 1024 * 1024 ? Tenths(r.PeakBytes, 1024 * 1024) + " MB" : Tenths(r.PeakBytes, 1024) + " KB";
    Console.WriteLine($"  {label,-30}{buffer,12}{Tenths(r.LdlmAge, 1000),9} s{r.XnamBehind,8}{peak,10}{oom,9}");
}

static string Tenths(long numerator, long denominator)
{
    long n = (numerator * 10 * 2 + denominator) / (2 * denominator);
    return $"{n / 10:N0}.{n % 10}";
}

record Result(long LdlmAge, long XnamBehind, long PeakBytes, long PeakMb, int OomAt, int ClosedAt, int ReconnectedAt);

static class Quotes
{
    const int Step = 50;
    const int End = 600_000;
    const int Check = 100_000;
    static readonly int[] Period = [10, 50, 100, 100, 100, 100, 100, 100, 100, 15_000];
    static readonly int[] Offset = [0, 0, 0, 0, 0, 0, 0, 0, 0, 5_000];
    const long BytesPerUpdate = 200;
    const long SlowClients = 3_000;
    const long BaseMb = 2_048;
    const int MinGap = 250;
    const int CloseAfter = 30_000;

    record Update(int When, int Symbol, int Seq);

    static int LinkCapacity(int t) => t < 10_000 ? 25 : t < 70_000 ? 0 : 2;

    static List<Update> UpdatesIn(int t)
    {
        var output = new List<Update>();
        for (int s = 0; s < Period.Length; s++)
        {
            int k = Math.Max(0, (t - Offset[s] + Period[s] - 1) / Period[s]);
            for (; Offset[s] + k * Period[s] < t + Step; k++) output.Add(new(Offset[s] + k * Period[s], s, k + 1));
        }
        return output.OrderBy(u => u.When).ThenBy(u => u.Symbol).ToList();
    }

    public static string Clock(int ms) => $"9:{30 + ms / 1_000 / 60:00}:{ms / 1_000 % 60:00}";

    public static Result Run(string mode, long memoryMb = 12_288)
    {
        var queue = new LinkedList<Update>();
        var latest = new (int when, int seq)?[10];
        var dirtySince = new int[10];
        Array.Fill(dirtySince, -1);
        var lastSent = new int[10];
        Array.Fill(lastSent, -MinGap);
        var screen = new (int when, int seq)[10];
        var newest = new int[10];
        long peakBytes = 0, ldlmAge = 0, xnamBehind = 0;
        int oomAt = -1, closedAt = -1, reconnectedAt = -1, unwritableSince = -1;
        bool connected = true;
        for (int t = 0; t < End; t += Step)
        {
            foreach (var u in UpdatesIn(t))
            {
                newest[u.Symbol] = u.Seq;
                if (!connected) continue;
                if (mode is "unbounded" or "bounded")
                {
                    queue.AddLast(u);
                    if (mode == "bounded" && queue.Count > 1_000)
                        queue.RemoveFirst();
                }
                else
                {
                    latest[u.Symbol] = (u.When, u.Seq);
                    if (dirtySince[u.Symbol] < 0) dirtySince[u.Symbol] = u.When;
                }
            }
            int cap = LinkCapacity(t);
            if (mode == "close")
            {
                if (cap == 0 && connected)
                {
                    if (unwritableSince < 0) unwritableSince = t;
                    if (t - unwritableSince >= CloseAfter)
                    {
                        connected = false;
                        closedAt = t;
                        Array.Fill(latest, null);
                        Array.Fill(dirtySince, -1);
                    }
                }
                else if (cap > 0)
                {
                    unwritableSince = -1;
                    if (!connected)
                    {
                        connected = true;
                        reconnectedAt = t;
                        for (int s = 0; s < 10; s++)
                        {
                            latest[s] = (t, newest[s]);
                            dirtySince[s] = t;
                        }
                    }
                }
            }
            long buffered;
            if (mode is "unbounded" or "bounded")
            {
                for (int i = Math.Min(cap, queue.Count); i > 0; i--)
                {
                    var u = queue.First!.Value;
                    queue.RemoveFirst();
                    screen[u.Symbol] = (u.When, u.Seq);
                }
                buffered = queue.Count;
            }
            else
            {
                var ready = Enumerable.Range(0, 10)
                    .Where(s => dirtySince[s] >= 0 && t - lastSent[s] >= MinGap)
                    .OrderBy(s => dirtySince[s]).ThenBy(s => s).Take(cap).ToList();
                foreach (var s in ready)
                {
                    screen[s] = latest[s]!.Value;
                    lastSent[s] = t;
                    dirtySince[s] = -1;
                }
                buffered = connected ? latest.Count(x => x.HasValue) : 0;
            }
            peakBytes = Math.Max(peakBytes, buffered * BytesPerUpdate);
            long usedMb = BaseMb + SlowClients * buffered * BytesPerUpdate / (1024 * 1024);
            if (usedMb > memoryMb)
            {
                oomAt = t;
                break;
            }
            if (t + Step == Check)
            {
                ldlmAge = Check - screen[0].when;
                xnamBehind = newest[9] - screen[9].seq;
            }
        }
        long peakMb = BaseMb + SlowClients * peakBytes / (1024 * 1024);
        return new(ldlmAge, xnamBehind, peakBytes, peakMb, oomAt, closedAt, reconnectedAt);
    }
}
