#:package Npgsql@11.0.0
// Build 1: the simple brokerage. One program, one database, one transaction per step.
//
// Run it:  docker compose up -d --wait   (in the capstone folder), then:  dotnet run Brokerage.cs
using System.Globalization;
using Npgsql;

const string Database = "Host=localhost;Port=55450;Username=tally;Password=local-lab-only;Database=simple";

const string Schema = """
    DROP TABLE IF EXISTS ledger, executions, orders, positions, accounts, symbols;
    DROP SEQUENCE IF EXISTS order_ids;
    CREATE SEQUENCE order_ids START 88201;
    CREATE TABLE symbols   (symbol text PRIMARY KEY, status text NOT NULL);
    CREATE TABLE accounts  (account_id text PRIMARY KEY, owner text NOT NULL,
                            cash_cents bigint NOT NULL, reserved_cents bigint NOT NULL DEFAULT 0,
                            CHECK (reserved_cents >= 0 AND reserved_cents <= cash_cents));
    CREATE TABLE positions (account_id text REFERENCES accounts, symbol text REFERENCES symbols,
                            qty int NOT NULL, reserved_qty int NOT NULL DEFAULT 0,
                            PRIMARY KEY (account_id, symbol), CHECK (reserved_qty >= 0 AND reserved_qty <= qty));
    CREATE TABLE orders    (order_id int PRIMARY KEY, account_id text NOT NULL REFERENCES accounts,
                            client_order_id text NOT NULL, side text NOT NULL, symbol text NOT NULL REFERENCES symbols,
                            qty int NOT NULL, limit_cents int NOT NULL, status text NOT NULL,
                            filled_qty int NOT NULL DEFAULT 0, answer text NOT NULL DEFAULT '',
                            UNIQUE (account_id, client_order_id));
    CREATE TABLE executions (exec_id text PRIMARY KEY, order_id int NOT NULL REFERENCES orders,
                            qty int NOT NULL, price_cents int NOT NULL);
    CREATE TABLE ledger    (entry_id bigserial PRIMARY KEY, txn text NOT NULL, account text NOT NULL,
                            asset text NOT NULL, amount bigint NOT NULL);
    INSERT INTO symbols VALUES ('LDLM', 'trading'), ('XNAM', 'trading'), ('KTWK', 'halted');
    INSERT INTO accounts (account_id, owner, cash_cents) VALUES ('TB-1001', 'maya', 200000), ('TB-2002', 'leo', 2000000);
    INSERT INTO positions (account_id, symbol, qty) VALUES ('TB-1001', 'LDLM', 0), ('TB-2002', 'LDLM', 200);
    INSERT INTO ledger (txn, account, asset, amount) VALUES
      ('opening', 'TB-1001', 'CAD', 200000), ('opening', 'street', 'CAD', -200000),
      ('opening', 'TB-2002', 'CAD', 2000000), ('opening', 'street', 'CAD', -2000000),
      ('opening', 'TB-2002', 'LDLM', 200), ('opening', 'street', 'LDLM', -200);
    """;

// The order's life, as a table. A move that isn't here is refused (chapter 6).
var allowed = new Dictionary<string, HashSet<string>>
{
    ["new"] = ["partially_filled", "filled", "pending_cancel"],
    ["partially_filled"] = ["partially_filled", "filled", "pending_cancel"],
    ["pending_cancel"] = ["pending_cancel", "filled", "cancelled"],
};

// Order numbers skip one: the retried tap used up a sequence value before the unique key turned it away.
// Gaps in an ID sequence are normal. Never treat them as missing orders.
// What the exchange says happened today. At the close we compare our books with it (chapter 29).
(string ExecId, int OrderId, int Qty, int Price)[] exchangeRecord =
    [("E-1", 88201, 25, 4105), ("E-2", 88201, 15, 4120), ("E-3", 88205, 100, 4200)];

await using var db = new NpgsqlConnection(Database);
await db.OpenAsync();
await Run(Schema);
await TheDay();

string Money(long cents) =>
    "$" + (cents / 100).ToString("N0", CultureInfo.InvariantCulture) + "." + (cents % 100).ToString("D2");

NpgsqlCommand Command(string sql, object[] args)
{
    var command = new NpgsqlCommand(sql, db);
    foreach (var arg in args) command.Parameters.AddWithValue(arg);
    return command;
}

async Task Run(string sql, params object[] args)
{
    await using var command = Command(sql, args);
    await command.ExecuteNonQueryAsync();
}

async Task<object?> Scalar(string sql, params object[] args)
{
    await using var command = Command(sql, args);
    return await command.ExecuteScalarAsync();
}

async Task<string> PlaceOrder(string account, string clientOrderId, string side, string symbol, int qty, int limitCents)
{
    // ONE transaction: remember the tap, run the checks, and set the money or shares aside.
    // If anything fails, the database undoes all of it.
    await using var transaction = await db.BeginTransactionAsync();

    // The unique key on (account, client order ID) lets exactly one request claim a tap (chapter 5).
    // Other scenario: check for the row with a SELECT first, and two retries arriving together
    // both see "not there" and both place the order.
    var claimed = await Scalar(
        """
        INSERT INTO orders (order_id, account_id, client_order_id, side, symbol, qty, limit_cents, status)
        VALUES (nextval('order_ids'), $1, $2, $3, $4, $5, $6, 'new')
        ON CONFLICT (account_id, client_order_id) DO NOTHING RETURNING order_id
        """, account, clientOrderId, side, symbol, qty, limitCents);
    if (claimed is null)
    {
        var earlier = (string)(await Scalar(
            "SELECT answer FROM orders WHERE account_id = $1 AND client_order_id = $2", account, clientOrderId))!;
        await transaction.CommitAsync();
        return earlier + " (the same order, nothing new placed)";
    }
    int orderId = (int)claimed;
    string answer;

    // Cheap checks first, the ones that set things aside last (chapter 3).
    var status = (string)(await Scalar("SELECT status FROM symbols WHERE symbol = $1", symbol))!;
    if (status != "trading")
    {
        answer = await Reject(orderId, $"{symbol} is {status}");
    }
    else if (side == "buy")
    {
        // Check and hold in one statement. The WHERE clause is the check (chapter 4).
        // Other scenario: read the balance, decide, then update, and two orders spend the same money.
        long cost = (long)qty * limitCents;
        var held = await Scalar(
            """
            UPDATE accounts SET reserved_cents = reserved_cents + $1
            WHERE account_id = $2 AND cash_cents - reserved_cents >= $1 RETURNING account_id
            """, cost, account);
        if (held is null)
        {
            long free = (long)(await Scalar(
                "SELECT cash_cents - reserved_cents FROM accounts WHERE account_id = $1", account))!;
            answer = await Reject(orderId, $"insufficient buying power ({Money(free)} available)");
        }
        else
        {
            answer = $"accepted TB-{orderId}, {Money(cost)} held";
            await Run("UPDATE orders SET answer = $1 WHERE order_id = $2", answer, orderId);
        }
    }
    else
    {
        var held = await Scalar(
            """
            UPDATE positions SET reserved_qty = reserved_qty + $1
            WHERE account_id = $2 AND symbol = $3 AND qty - reserved_qty >= $1 RETURNING account_id
            """, qty, account, symbol);
        if (held is null)
        {
            answer = await Reject(orderId, $"not enough {symbol} to sell");
        }
        else
        {
            answer = $"accepted TB-{orderId}, {qty} {symbol} held";
            await Run("UPDATE orders SET answer = $1 WHERE order_id = $2", answer, orderId);
        }
    }
    await transaction.CommitAsync();
    return answer;
}

async Task<string> Reject(int orderId, string reason)
{
    // The rejected order is kept, with its reason, so a retry of the same tap gets the same answer.
    var answer = $"rejected: {reason}";
    await Run("UPDATE orders SET status = 'rejected', answer = $1 WHERE order_id = $2", answer, orderId);
    return answer;
}

async Task<string> RequestCancel(int orderId)
{
    // A cancel is a request. Nothing is released until the exchange answers (chapter 7).
    await using var transaction = await db.BeginTransactionAsync();
    var status = (string)(await Scalar("SELECT status FROM orders WHERE order_id = $1 FOR UPDATE", orderId))!;
    string result;
    if (!allowed.TryGetValue(status, out var next) || !next.Contains("pending_cancel"))
    {
        result = $"TB-{orderId} is {status}, nothing to cancel";
    }
    else
    {
        await Run("UPDATE orders SET status = 'pending_cancel' WHERE order_id = $1", orderId);
        result = $"TB-{orderId} pending_cancel, everything still held";
    }
    await transaction.CommitAsync();
    return result;
}

async Task<string> OnReport(string execId, int orderId, string kind, int qty = 0, int priceCents = 0)
{
    // ONE transaction for each report from the exchange: the order's state, the position, the cash,
    // the hold and the ledger all change together or not at all.
    await using var transaction = await db.BeginTransactionAsync();

    // Each report is applied once. The exchange resends after a reconnect (chapter 6).
    var fresh = await Scalar(
        "INSERT INTO executions VALUES ($1, $2, $3, $4) ON CONFLICT (exec_id) DO NOTHING RETURNING exec_id",
        execId, orderId, qty, priceCents);
    if (fresh is null)
    {
        await transaction.CommitAsync();
        return $"{execId} already applied, ignored";
    }

    string account, side, symbol, status;
    int total, limitCents, filled;
    await using (var command = Command(
        """
        SELECT account_id, side, symbol, qty, limit_cents, status, filled_qty
        FROM orders WHERE order_id = $1 FOR UPDATE
        """, [orderId]))
    await using (var row = await command.ExecuteReaderAsync())
    {
        await row.ReadAsync();
        (account, side, symbol) = (row.GetString(0), row.GetString(1), row.GetString(2));
        (total, limitCents, status, filled) = (row.GetInt32(3), row.GetInt32(4), row.GetString(5), row.GetInt32(6));
    }

    string target = kind == "cancelled" ? "cancelled"
        : filled + qty == total ? "filled"
        : status == "pending_cancel" ? "pending_cancel" : "partially_filled";
    if (!allowed.TryGetValue(status, out var next) || !next.Contains(target))
        throw new InvalidOperationException($"TB-{orderId}: {status} -> {target} is not allowed");

    if (kind == "cancelled")
    {
        int openQty = total - filled;
        await Release(account, side, symbol, openQty, limitCents);
        await Run("UPDATE orders SET status = 'cancelled' WHERE order_id = $1", orderId);
        await transaction.CommitAsync();
        return $"TB-{orderId} cancelled, {openQty} released";
    }

    int sign = side == "buy" ? 1 : -1;
    long value = (long)qty * priceCents;
    // Release the hold for the part that filled, then move the real amounts.
    await Release(account, side, symbol, qty, limitCents);
    await Run("UPDATE accounts SET cash_cents = cash_cents - $1 WHERE account_id = $2", sign * value, account);
    await Run("INSERT INTO positions (account_id, symbol, qty) VALUES ($1, $2, 0) ON CONFLICT DO NOTHING", account, symbol);
    await Run("UPDATE positions SET qty = qty + $1 WHERE account_id = $2 AND symbol = $3", sign * qty, account, symbol);
    // Double entry: what the customer gets, the street gives, in each asset (chapters 12 and 13).
    await Run(
        """
        INSERT INTO ledger (txn, account, asset, amount) VALUES
          ($1, $2, $3, $4), ($1, 'street', $3, -$4), ($1, $2, 'CAD', -$5), ($1, 'street', 'CAD', $5)
        """, execId, account, symbol, (long)(sign * qty), sign * value);
    await Run("UPDATE orders SET status = $1, filled_qty = filled_qty + $2 WHERE order_id = $3", target, qty, orderId);
    await transaction.CommitAsync();
    return $"TB-{orderId} {target}, {filled + qty} of {total} at {Money(priceCents)}";
}

async Task Release(string account, string side, string symbol, int qty, int limitCents)
{
    if (side == "buy")
        await Run("UPDATE accounts SET reserved_cents = reserved_cents - $1 WHERE account_id = $2",
                  (long)qty * limitCents, account);
    else
        await Run("UPDATE positions SET reserved_qty = reserved_qty - $1 WHERE account_id = $2 AND symbol = $3",
                  qty, account, symbol);
}

async Task TheDay()
{
    void Say(string what, string result) => Console.WriteLine($"  {what,-44} -> {result}");

    Console.WriteLine("orders");
    Say("maya buys 40 LDLM at $41.20", await PlaceOrder("TB-1001", "maya-ph-0001", "buy", "LDLM", 40, 4120));
    Say("her app retries the same tap", await PlaceOrder("TB-1001", "maya-ph-0001", "buy", "LDLM", 40, 4120));
    Say("maya's plan buys 19 XNAM at $52.40", await PlaceOrder("TB-1001", "maya-plan-0301", "buy", "XNAM", 19, 5240));
    Say("leo buys 100 KTWK at $18.90", await PlaceOrder("TB-2002", "leo-ph-0001", "buy", "KTWK", 100, 1890));
    Say("leo sells 150 LDLM at $42.00", await PlaceOrder("TB-2002", "leo-ph-0002", "sell", "LDLM", 150, 4200));

    Console.WriteLine("\nreports from the exchange");
    Say("E-1: 25 of maya's fill at $41.05", await OnReport("E-1", 88201, "trade", 25, 4105));
    Say("E-1 again, after a reconnect", await OnReport("E-1", 88201, "trade", 25, 4105));
    Say("E-2: the other 15 fill at $41.20", await OnReport("E-2", 88201, "trade", 15, 4120));
    Say("E-3: 100 of leo's fill at $42.00", await OnReport("E-3", 88205, "trade", 100, 4200));
    Say("leo taps cancel", await RequestCancel(88205));
    Say("E-4: the exchange cancels the rest", await OnReport("E-4", 88205, "cancelled"));

    Console.WriteLine("\nat the close");
    var accounts = new List<(string Id, string Owner, long Cash, long Reserved)>();
    await using (var command = Command("SELECT account_id, owner, cash_cents, reserved_cents FROM accounts ORDER BY account_id", []))
    await using (var row = await command.ExecuteReaderAsync())
        while (await row.ReadAsync()) accounts.Add((row.GetString(0), row.GetString(1), row.GetInt64(2), row.GetInt64(3)));
    foreach (var a in accounts)
    {
        var shares = (int)(await Scalar("SELECT qty FROM positions WHERE account_id = $1 AND symbol = 'LDLM'", a.Id))!;
        Console.WriteLine($"  {a.Id} {a.Owner,-5} cash {Money(a.Cash),10}   held {Money(a.Reserved)}   LDLM {shares}");
    }

    var orders = new List<string>();
    await using (var command = Command("SELECT order_id, status, filled_qty, qty FROM orders ORDER BY order_id", []))
    await using (var row = await command.ExecuteReaderAsync())
        while (await row.ReadAsync()) orders.Add($"TB-{row.GetInt32(0)} {row.GetString(1)} {row.GetInt32(2)}/{row.GetInt32(3)}");
    Console.WriteLine("  orders        " + string.Join(", ", orders));

    var entries = (long)(await Scalar("SELECT count(*) FROM ledger"))!;
    var off = (long)(await Scalar(
        "SELECT count(*) FROM (SELECT asset FROM ledger GROUP BY asset HAVING sum(amount) <> 0) x"))!;
    var drift = (long)(await Scalar(
        """
        SELECT count(*) FROM accounts a WHERE a.cash_cents <>
          (SELECT sum(amount) FROM ledger l WHERE l.account = a.account_id AND l.asset = 'CAD')
        """))!;
    Console.WriteLine($"  ledger        {entries} entries, assets that don't add to zero: {off}, " +
                      $"cash balances that differ from the ledger: {drift}");

    var ours = new HashSet<(string, int, int, int)>();
    await using (var command = Command("SELECT exec_id, order_id, qty, price_cents FROM executions WHERE qty > 0", []))
    await using (var row = await command.ExecuteReaderAsync())
        while (await row.ReadAsync()) ours.Add((row.GetString(0), row.GetInt32(1), row.GetInt32(2), row.GetInt32(3)));
    var theirs = exchangeRecord.Select(e => (e.ExecId, e.OrderId, e.Qty, e.Price)).ToHashSet();
    int inOurs = ours.Count;
    ours.SymmetricExceptWith(theirs);
    Console.WriteLine($"  reconciliation {exchangeRecord.Length} trades at the exchange, {inOurs} in our books, " +
                      $"breaks: {ours.Count}");
}
