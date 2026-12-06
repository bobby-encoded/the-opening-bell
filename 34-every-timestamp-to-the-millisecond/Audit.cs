using System.Globalization;
using System.Security.Cryptography;
using System.Text;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Audit.ByTimestamp();
Audit.BySequence();
Audit.ClockCheck();
Audit.AuditTrail();

record Event(int Seq, string Server, string What, int TrueMs, int? Cause);

record AuditRecord(int Seq, string Server, string What, int Stamp);

static class Audit
{
    const int ToleranceMs = 50;
    const int AlertMs = ToleranceMs / 2;

    static readonly Dictionary<string, int> Offset = new()
    {
        ["api-gw"] = 2, ["partition-17"] = 1, ["order-mgr"] = -3, ["exch-gw"] = 186, ["exchange"] = 0,
    };

    static readonly Event[] Events =
    [
        new(1, "api-gw", "received from leo's app", 102, null),
        new(2, "partition-17", "risk checked, shares reserved", 105, 1),
        new(3, "partition-17", "written to the journal", 107, 2),
        new(4, "order-mgr", "picked up from the journal", 110, 3),
        new(5, "exch-gw", "sent to the exchange", 112, 4),
        new(6, "exchange", "received", 113, 5),
        new(7, "exchange", "acknowledged", 114, 6),
        new(8, "exch-gw", "ack received", 116, 7),
        new(9, "exchange", "filled 120 at $72.50", 2450, 6),
        new(10, "exch-gw", "fill received", 2452, 9),
        new(11, "api-gw", "cancel request from leo", 2500, 1),
        new(12, "exch-gw", "cancel sent", 2506, 11),
        new(13, "exchange", "cancelled the other 180", 2508, 12),
        new(14, "exch-gw", "cancel confirmed", 2510, 13),
    ];

    static string Clock(int ms)
    {
        long total = (10 * 3600 + 14 * 60 + 7) * 1000L + ms;
        long h = total / 3_600_000, rest = total % 3_600_000;
        long m = rest / 60_000; rest %= 60_000;
        long s = rest / 1000, milli = rest % 1000;
        return $"{h:00}:{m:00}:{s:00}.{milli:000}";
    }

    static int Stamped(Event e) => e.TrueMs + Offset[e.Server];

    static string Signed(int v, int width) => (v >= 0 ? "+" + v : v.ToString()).PadLeft(width);

    public static void ByTimestamp()
    {
        Console.WriteLine("leo's order TB-58841, sorted by each server's timestamp");
        var rows = Events.OrderBy(Stamped).ThenBy(e => e.Seq).ToList();
        var seen = new HashSet<int>();
        int wrong = 0;
        foreach (var e in rows)
        {
            string flag = "";
            if (e.Cause is int cause && !seen.Contains(cause))
            {
                flag = $"  <- before its cause (#{cause})";
                wrong++;
            }
            seen.Add(e.Seq);
            Console.WriteLine($"  {Clock(Stamped(e))}  #{e.Seq,-2} {e.Server,-12} {e.What,-30}{flag}".TrimEnd());
        }
        Console.WriteLine($"  {wrong} of {Events.Length} events appear before the event that caused them\n");
    }

    public static void BySequence()
    {
        Console.WriteLine("the same order by sequence (cause before effect), with each clock's offset");
        foreach (var e in Events)
        {
            int off = Offset[e.Server];
            string flag = Math.Abs(off) > ToleranceMs ? "  OVER tolerance" : "";
            Console.WriteLine($"  #{e.Seq,-2} {Clock(Stamped(e))}  {e.Server,-12} {e.What,-30} {Signed(off, 4)} ms{flag}");
        }
        Console.WriteLine();
    }

    public static void ClockCheck()
    {
        Console.WriteLine($"clock check before the open (tolerance {ToleranceMs} ms, alert at {AlertMs} ms)");
        foreach (var server in new[] { "api-gw", "partition-17", "order-mgr", "exch-gw" })
        {
            int off = Offset[server];
            string status = Math.Abs(off) > ToleranceMs ? "OVER" : Math.Abs(off) > AlertMs ? "alert" : "ok";
            Console.WriteLine($"  {server,-12} {Signed(off, 5)} ms  {status}");
        }
        Console.WriteLine("exch-gw since its time server was switched off (+6 ms a day)");
        bool alerted = false, breached = false;
        for (int day = 1; day <= 31; day++)
        {
            int drift = 6 * day;
            if (drift > AlertMs && !alerted)
            {
                alerted = true;
                Console.WriteLine($"  day {day,2}: {Signed(drift, 4)} ms  an alert at {AlertMs} ms would have fired here");
            }
            else if (drift > ToleranceMs && !breached)
            {
                breached = true;
                Console.WriteLine($"  day {day,2}: {Signed(drift, 4)} ms  over the tolerance");
            }
            else if (day == 31)
            {
                Console.WriteLine($"  day {day,2}: {Signed(drift, 4)} ms  the day of leo's order");
            }
        }
        Console.WriteLine();
    }

    static string RecordText(AuditRecord r) => $"{r.Seq}|{r.Server}|{r.What}|{Clock(r.Stamp)}";

    static string Sha256Hex(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    static List<string> Chain(List<AuditRecord> records)
    {
        string prev = new('0', 64);
        var hashes = new List<string>();
        foreach (var r in records)
        {
            prev = Sha256Hex(prev + "|" + RecordText(r));
            hashes.Add(prev);
        }
        return hashes;
    }

    static string Verify(List<AuditRecord> records, List<string> hashes)
    {
        string prev = new('0', 64);
        for (int i = 0; i < records.Count; i++)
        {
            prev = Sha256Hex(prev + "|" + RecordText(records[i]));
            if (prev != hashes[i]) return $"broken at record #{records[i].Seq}";
        }
        return $"ok, {records.Count} records, last hash {hashes[^1][..12]}";
    }

    public static void AuditTrail()
    {
        var records = Events.Select(e => new AuditRecord(e.Seq, e.Server, e.What, e.TrueMs + Offset[e.Server])).ToList();
        var hashes = Chain(records);
        Console.WriteLine("audit trail: each record's hash covers the record and the previous hash");
        Console.WriteLine($"  verify: {Verify(records, hashes)}");

        var edited = records.ToList();
        edited[8] = edited[8] with { What = "filled 150 at $72.50" };
        Console.WriteLine("  a support tool edits record #9 in place (filled 120 -> filled 150)");
        Console.WriteLine($"  verify: {Verify(edited, hashes)}");

        records.Add(new AuditRecord(15, "ops", "note on #9: app showed 150, venue says 120", 2_873_000));
        hashes = Chain(records);
        Console.WriteLine("  instead: append record #15, a note that refers to #9 and changes nothing");
        Console.WriteLine($"  verify: {Verify(records, hashes)}");
    }
}
