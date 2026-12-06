using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Msg[] orders =
[
    new("sell", 500, 18_45, "firm A"),
    new("sell", 400, 18_50, "firm A"),
    new("buy", 800, 18_40, "firm B"),
    new("buy", 600, 18_38, "firm C"),
    new("buy", 700, 18_40, "firm D"),
    new("buy", 300, 18_40, "leo"),
    new("buy", 200, 18_41, "firm C"),
    new("sell", 1_200, 18_40, "firm E"),
    new("buy", 500, 18_40, "firm F"),
    new("sell", 900, 18_39, "firm E"),
];
const int Leo = 6;

Console.WriteLine("KTWK at the exchange: one thread, inputs in sequence order");
var output = new List<string>();
var primary = OneThread(JournalOf(orders), output);
foreach (var line in output) Console.WriteLine(line);
Console.WriteLine($"  market data: {primary.MdSeq} messages, md#1 to md#{primary.MdSeq}, no gaps");
Console.WriteLine();

var resend = orders.Take(9).Concat([Msg.Cancel(Leo), new Msg("buy", 300, 18_40, "leo")]).Concat(orders.Skip(9)).ToArray();
var again = OneThread(JournalOf(resend));
Console.WriteLine($"leo's buy 300 @ $18.40 (in#{Leo}, 3rd in line at $18.40)");
int first = primary.Trades.FindIndex(t => t.Buyer == "leo");
int ahead = primary.Trades.Take(first).Count(t => t.Price == 18_40);
Console.WriteLine($"  trades printed at $18.40 before his turn: {ahead}");
Console.WriteLine($"  kept his place:     filled {primary.FilledOf(Leo)}");
Console.WriteLine($"  cancel and resend:  filled {again.FilledOf(11)}, now behind firm F");
Console.WriteLine();

Console.WriteLine("the same ten orders on sixteen threads and one lock (the scheduler picks who goes first)");
var results = new HashSet<string>();
for (int run = 1; run <= 5; run++)
{
    var book = SixteenThreads(orders, run);
    results.Add(book.Fingerprint());
    Console.WriteLine($"  run {run}   leo filled {book.FilledOf(Leo),3}   {book.Trades.Count} trades   fingerprint {book.Fingerprint()}");
}
Console.WriteLine($"  5 runs, {results.Count} different results, and no journal to replay any of them");
Console.WriteLine();

Console.WriteLine("one thread, and a standby replaying the journal");
var journal = JournalOf(orders);
var standby = OneThread(journal);
var takeover = OneThread(journal.Take(8).ToList());
foreach (var (seq, msg) in journal.Skip(8)) takeover.Apply(seq, msg);
foreach (var (name, book) in new[] { ("primary", primary), ("standby, full replay", standby), ("standby, took over at in#9", takeover) })
{
    string same = ReferenceEquals(book, primary) ? "" : book.Fingerprint() == primary.Fingerprint() ? "  same" : "  DIFFERENT";
    Console.WriteLine($"  {name,-27} leo filled {book.FilledOf(Leo),3}   fingerprint {book.Fingerprint()}{same}");
}

static List<(int seq, Msg msg)> JournalOf(Msg[] msgs) =>
    msgs.Select((m, i) => (i + 1, m)).ToList();

static OrderBook OneThread(List<(int seq, Msg msg)> journal, List<string>? output = null)
{
    var book = new OrderBook();
    foreach (var (seq, msg) in journal) book.Apply(seq, msg, output);
    return book;
}

static OrderBook SixteenThreads(Msg[] msgs, long run)
{
    var order = Enumerable.Range(0, msgs.Length).ToArray();
    long state = run;
    for (int i = order.Length - 1; i > 0; i--)
    {
        state = (state * 1_103_515_245 + 12_345) % 2_147_483_648;
        int j = (int)(state % (i + 1));
        (order[i], order[j]) = (order[j], order[i]);
    }
    var book = new OrderBook();
    foreach (var i in order) book.Apply(i + 1, msgs[i]);
    return book;
}

record Msg(string Side, long Qty, long Price, string Who, int CancelId = 0)
{
    public static Msg Cancel(int id) => new("cancel", 0, 0, "", id);
}

record Trade(string Seller, string Buyer, long Qty, long Price);

class Order
{
    public int Id;
    public string Side = "", Who = "";
    public long Qty, Price;
}

class OrderBook
{
    readonly Dictionary<string, Dictionary<long, List<Order>>> levels = new()
    {
        ["buy"] = new(), ["sell"] = new(),
    };
    public int MdSeq;
    public readonly List<Trade> Trades = [];
    readonly Dictionary<int, long> filled = [];

    public long FilledOf(int id) => filled.GetValueOrDefault(id);

    int Publish() => ++MdSeq;

    long? Best(string side)
    {
        var prices = levels[side];
        if (prices.Count == 0) return null;
        return side == "buy" ? prices.Keys.Max() : prices.Keys.Min();
    }

    public void Apply(int seq, Msg msg, List<string>? output = null)
    {
        if (msg.Side == "cancel") { Cancel(msg.CancelId); return; }
        var order = new Order { Id = seq, Side = msg.Side, Qty = msg.Qty, Price = msg.Price, Who = msg.Who };
        string other = msg.Side == "buy" ? "sell" : "buy";
        var lines = new List<string>();

        while (order.Qty > 0)
        {
            long? best = Best(other);
            bool crosses = best is long b && (msg.Side == "buy" ? msg.Price >= b : msg.Price <= b);
            if (!crosses) break;
            long price = best!.Value;
            var line = levels[other][price];
            var resting = line[0];
            long n = Math.Min(order.Qty, resting.Qty);
            order.Qty -= n;
            resting.Qty -= n;
            foreach (var o in new[] { order, resting }) filled[o.Id] = filled.GetValueOrDefault(o.Id) + n;
            var (seller, buyer) = msg.Side == "sell" ? (order, resting) : (resting, order);
            Trades.Add(new Trade(seller.Who, buyer.Who, n, price));
            lines.Add($"           md#{Publish(),-3} trade {n,5:N0} @ {Money(price)}  {seller.Who} sells to {buyer.Who}");
            if (resting.Qty == 0)
            {
                line.RemoveAt(0);
                if (line.Count == 0) levels[other].Remove(price);
            }
        }

        string status;
        if (order.Qty > 0)
        {
            if (!levels[msg.Side].TryGetValue(msg.Price, out var line))
                levels[msg.Side][msg.Price] = line = [];
            line.Add(order);
            Publish();
            long done = msg.Qty - order.Qty;
            status = (done > 0 ? $"filled {done:N0}, rests {order.Qty:N0}" : "rests") + $" ({Ordinal(line.Count)} at {Money(msg.Price)})";
        }
        else
        {
            status = $"filled {msg.Qty:N0}";
        }

        if (output is not null)
        {
            output.Add($"  in#{seq,-3} {msg.Side,-4} {msg.Qty,5:N0} @ {Money(msg.Price)}  {msg.Who,-7} {status}");
            output.AddRange(lines);
        }
    }

    void Cancel(int orderId)
    {
        foreach (var side in new[] { "buy", "sell" })
            foreach (var (price, line) in levels[side])
            {
                int i = line.FindIndex(o => o.Id == orderId);
                if (i < 0) continue;
                line.RemoveAt(i);
                if (line.Count == 0) levels[side].Remove(price);
                Publish();
                return;
            }
    }

    public string Fingerprint()
    {
        string text = string.Join(";", Trades.Select(t => $"{t.Seller}>{t.Buyer}:{t.Qty}@{t.Price}"));
        uint h = 0x811C9DC5;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(text)) h = unchecked((h ^ b) * 0x01000193);
        return h.ToString("x8");
    }

    static string Money(long cents) => $"${cents / 100}.{cents % 100:D2}";
    static string Ordinal(int n) => n switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{n}th" };
}
