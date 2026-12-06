using System.Globalization;

const long RateScale = 1_000_000;
const int OrderCount = 60;
const long StatementRate = 1_391_200;

string Money(long cents, string currency) =>
    (cents < 0 ? "-" : "") + (Math.Abs(cents) / 100m).ToString("N2", CultureInfo.InvariantCulture) + " " + currency;

long HalfUp(long numerator, long denominator) => (2 * numerator + denominator) / (2 * denominator);

List<Order> MakeOrders()
{
    var rng = new Lcg(2002);
    var orders = new List<Order>();
    for (var i = 0; i < OrderCount; i++)
    {
        var day = 1 + i * 3 / 2;
        var rate = 1_362_000 + rng.Next(24_001);
        var qty = 5 + rng.Next(46);
        var price = 27_10 + rng.Next(3_01);
        var parts = (int)(1 + rng.Next(3));
        var fills = Enumerable.Repeat((qty / parts, price), parts - 1)
            .Append((qty - qty / parts * (parts - 1), price)).ToList();
        orders.Add(new Order(day, rate, fills));
    }
    return orders;
}

long UsdCents(Order order) => order.Fills.Sum(f => f.Qty * f.Price);

List<double> FloatCharges(List<Order> orders)
{
    var charges = new List<double>();
    foreach (var order in orders)
    {
        var rate = (double)order.Rate / RateScale;
        foreach (var (qty, price) in order.Fills)
            charges.Add((long)(qty * (price / 100.0) * rate * 100 + 0.5) / 100.0);
    }
    return charges;
}

(int Refused, bool ExactlyZero) PayFromExactDeposit(List<double> charges)
{
    var balance = 0.0;
    var refused = 0;
    foreach (var charge in charges) balance += charge;
    foreach (var charge in Enumerable.Reverse(charges))
    {
        if (balance < charge) refused++;
        balance -= charge;
    }
    return (refused, balance == 0);
}

long IntegersPerOrder(IEnumerable<Order> orders) => orders.Sum(o => HalfUp(UsdCents(o) * o.Rate, RateScale));

long IntegersPerFill(IEnumerable<Order> orders)
{
    long total = 0;
    foreach (var order in orders)
        foreach (var (qty, price) in order.Fills)
            total += HalfUp(qty * price * order.Rate, RateScale);
    return total;
}

long StatementWithTodaysRate(IEnumerable<Order> orders, int uptoDay) =>
    HalfUp(orders.Where(o => o.Day <= uptoDay).Sum(UsdCents) * StatementRate, RateScale);

Conversion PostConversion(Order order, int number)
{
    var usd = UsdCents(order);
    var cad = HalfUp(usd * order.Rate, RateScale);
    return new Conversion($"FX-{number:000}", order.Day, order.Rate, "desk 16:00 fix", "half up, once per order",
    [
        ("customer:TB-2002", "CAD", -cad),
        ("firm:fx", "CAD", cad),
        ("firm:fx", "USD", -usd),
        ("customer:TB-2002", "USD", usd),
    ]);
}

long Totals(List<Conversion> ledger, string currency, string? account = null) =>
    ledger.SelectMany(tx => tx.Entries)
          .Where(e => e.Currency == currency && (account is null || e.Account == account))
          .Sum(e => e.Amount);

int Unbalanced(List<Conversion> ledger)
{
    var count = 0;
    foreach (var tx in ledger)
        foreach (var currency in new[] { "CAD", "USD" })
            if (Totals([tx], currency) != 0) count++;
    return count;
}

var orders = MakeOrders();
var fills = orders.Sum(o => o.Fills.Count);
var usdTotal = orders.Sum(UsdCents);
Console.WriteLine($"leo's account TB-2002: {OrderCount} buys of XNAM.U in US dollars, {fills} fills, paid for from Canadian dollars");
Console.WriteLine($"  shares cost {Money(usdTotal, "USD")}\n");

var truth = IntegersPerOrder(orders);
Console.WriteLine("1. amounts as floating-point dollars");
var (refused, exactlyZero) = PayFromExactDeposit(FloatCharges(orders));
Console.WriteLine($"  leo deposits exactly what the {fills} fills cost, then pays for each one");
Console.WriteLine($"  payments refused for not enough money: {refused}");
Console.WriteLine($"  balance at the end is exactly zero: {(exactlyZero ? "yes" : "no")}\n");

Console.WriteLine("2. whole cents, rounded on every fill, with the rate looked up when the statement prints");
var perFill = IntegersPerFill(orders);
Console.WriteLine($"  charged, rounding each of {fills} fills   {Money(perFill, "CAD"),16}");
Console.WriteLine($"  charged, rounding each of {OrderCount} orders   {Money(truth, "CAD"),17}   differs by {Money(perFill - truth, "CAD")}");
var asCharged = IntegersPerOrder(orders.Where(o => o.Day <= 31));
var reprinted = StatementWithTodaysRate(orders, 31);
Console.WriteLine($"  January, as charged   {Money(asCharged, "CAD"),18}");
Console.WriteLine($"  January, reprinted    {Money(reprinted, "CAD"),18}   moved {Money(reprinted - asCharged, "CAD")} with today's rate\n");

Console.WriteLine("3. a currency on every entry, four entries per conversion, the rate stored with it");
var ledger = orders.Select((order, index) => PostConversion(order, index + 1)).ToList();
var first = ledger[0];
var rateText = ((decimal)first.Rate / RateScale).ToString("F6", CultureInfo.InvariantCulture);
Console.WriteLine($"  {first.Id}  day {first.Day}  rate {rateText} ({first.RateSource})  rounding: {first.Rounding}");
foreach (var (account, currency, amount) in first.Entries)
    Console.WriteLine($"      {account,-18} {Money(amount, currency),16}");
Console.WriteLine($"  charged to leo        {Money(-Totals(ledger, "CAD", "customer:TB-2002"), "CAD"),18}");
Console.WriteLine($"  all CAD entries add to {Money(Totals(ledger, "CAD"), "CAD")}; all USD entries add to {Money(Totals(ledger, "USD"), "USD")}");
Console.WriteLine($"  conversions that don't balance in a currency: {Unbalanced(ledger)} of {ledger.Count}");
var stored = -Totals(ledger.Where(tx => tx.Day <= 31).ToList(), "CAD", "customer:TB-2002");
Console.WriteLine($"  January, reprinted    {Money(stored, "CAD"),18}   the same as charged, from the stored rates");
Console.WriteLine($"  the firm's side: holds {Money(Totals(ledger, "CAD", "firm:fx"), "CAD")}, owes {Money(-Totals(ledger, "USD", "firm:fx"), "USD")}");

record Order(int Day, long Rate, List<(long Qty, long Price)> Fills);

record Conversion(string Id, int Day, long Rate, string RateSource, string Rounding,
    List<(string Account, string Currency, long Amount)> Entries);

class Lcg(long seed)
{
    private long state = seed;

    public long Next(long n)
    {
        state = (state * 1664525 + 1013904223) % 4294967296;
        return (state >> 8) % n;
    }
}
