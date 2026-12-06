// The script: what this stand-in exchange does with each order, so the day comes out the same every time.
static class Script
{
    // By client order ID: a list of (exec ID, quantity, price in cents). E-1 appears twice on purpose:
    // a real venue resends reports after a reconnect.
    public static readonly Dictionary<string, (string ExecId, int Qty, int PriceCents)[]> Fills = new()
    {
        ["maya-ph-0001"] = [("E-1", 25, 4105), ("E-1", 25, 4105), ("E-2", 15, 4120)],
        ["leo-ph-0002"] = [("E-3", 100, 4200)],
    };

    // A report about an order nobody here placed. It is sent after leo's fills.
    public const string StrayAfter = "leo-ph-0002";
    public static readonly object Stray = new
    {
        exec_id = "E-9", order_id = 99999, kind = "trade", qty = 10, price_cents = 4100,
        account = "TB-0000", side = "buy", symbol = "LDLM",
    };
}
