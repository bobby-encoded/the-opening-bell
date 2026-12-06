using System.Text.Json;
using Npgsql;

namespace Bell.Orders;

record NewOrder(string Account, string ClientOrderId, string Side, string Symbol, int Qty, int LimitCents);

// Placing and cancelling orders. Each is one database transaction that also writes the message to send.
static class OrderDesk
{
    // The order's life, as a table. A move that isn't here is refused (chapter 6).
    public static readonly Dictionary<string, HashSet<string>> Allowed = new()
    {
        ["new"] = ["partially_filled", "filled", "pending_cancel"],
        ["partially_filled"] = ["partially_filled", "filled", "pending_cancel"],
        ["pending_cancel"] = ["pending_cancel", "filled", "cancelled"],
    };

    public static bool CanMove(string from, string to) => Allowed.TryGetValue(from, out var next) && next.Contains(to);

    // The message goes into the outbox in the SAME transaction as the order. Either both are saved or
    // neither is. A relay publishes it afterwards (OutboxRelay.cs).
    // Other scenario: publish to the broker here, inside the transaction, and a rollback after the
    // publish leaves the exchange with an order this service has no record of.
    static Task SendLater(NpgsqlConnection db, string account, object message) =>
        Db.Run(db, "INSERT INTO outbox (partition, body) VALUES ($1, $2)", Broker.PartitionOf(account), JsonSerializer.Serialize(message));

    static async Task<string> Reject(NpgsqlConnection db, int orderId, string reason)
    {
        var answer = $"rejected: {reason}";
        await Db.Run(db, "UPDATE orders SET status = 'rejected', answer = $1 WHERE order_id = $2", answer, orderId);
        return answer;
    }

    public static async Task<(string Answer, int? OrderId)> Place(NpgsqlConnection db, NewOrder order)
    {
        await using var transaction = await db.BeginTransactionAsync();
        var result = await PlaceInTransaction(db, order);
        await transaction.CommitAsync();
        return result;
    }

    static async Task<(string, int?)> PlaceInTransaction(NpgsqlConnection db, NewOrder order)
    {
        // One request claims the tap (chapter 5). A retry finds the row and gets the first answer.
        var claimed = await Db.Scalar(db,
            """
            INSERT INTO orders (order_id, account_id, client_order_id, side, symbol, qty, limit_cents, status)
            VALUES (nextval('order_ids'), $1, $2, $3, $4, $5, $6, 'new')
            ON CONFLICT (account_id, client_order_id) DO NOTHING RETURNING order_id
            """, order.Account, order.ClientOrderId, order.Side, order.Symbol, order.Qty, order.LimitCents);
        if (claimed is null)
        {
            var earlier = (string)(await Db.Scalar(db,
                "SELECT answer FROM orders WHERE account_id = $1 AND client_order_id = $2", order.Account, order.ClientOrderId))!;
            return (earlier + " (the same order, nothing new placed)", null);
        }
        int orderId = (int)claimed;

        var status = (string)(await Db.Scalar(db, "SELECT status FROM symbols WHERE symbol = $1", order.Symbol))!;
        if (status != "trading") return (await Reject(db, orderId, $"{order.Symbol} is {status}"), null);

        string answer;
        if (order.Side == "buy")
        {
            // Check and hold in one statement (chapter 4).
            long cost = (long)order.Qty * order.LimitCents;
            var held = await Db.Scalar(db,
                """
                UPDATE accounts SET reserved_cents = reserved_cents + $1
                WHERE account_id = $2 AND cash_cents - reserved_cents >= $1 RETURNING account_id
                """, cost, order.Account);
            if (held is null)
            {
                long free = (long)(await Db.Scalar(db,
                    "SELECT cash_cents - reserved_cents FROM accounts WHERE account_id = $1", order.Account))!;
                return (await Reject(db, orderId, $"insufficient buying power ({Db.Money(free)} available)"), null);
            }
            answer = $"accepted TB-{orderId}, {Db.Money(cost)} held";
        }
        else
        {
            var held = await Db.Scalar(db,
                """
                UPDATE positions SET reserved_qty = reserved_qty + $1
                WHERE account_id = $2 AND symbol = $3 AND qty - reserved_qty >= $1 RETURNING account_id
                """, order.Qty, order.Account, order.Symbol);
            if (held is null) return (await Reject(db, orderId, $"not enough {order.Symbol} to sell"), null);
            answer = $"accepted TB-{orderId}, {order.Qty} {order.Symbol} held";
        }

        await Db.Run(db, "UPDATE orders SET answer = $1 WHERE order_id = $2", answer, orderId);
        await SendLater(db, order.Account, new
        {
            type = "new", order_id = orderId, account = order.Account, client_order_id = order.ClientOrderId,
            side = order.Side, symbol = order.Symbol, qty = order.Qty, limit_cents = order.LimitCents,
        });
        return (answer, orderId);
    }

    // A cancel is a request to the exchange. Nothing is released until it answers (chapter 7).
    public static async Task<string> RequestCancel(NpgsqlConnection db, int orderId)
    {
        await using var transaction = await db.BeginTransactionAsync();
        string account, status;
        await using (var row = await Db.Sql(db, "SELECT account_id, status FROM orders WHERE order_id = $1 FOR UPDATE", orderId).ExecuteReaderAsync())
        {
            await row.ReadAsync();
            (account, status) = (row.GetString(0), row.GetString(1));
        }
        string answer;
        if (!CanMove(status, "pending_cancel"))
        {
            answer = $"TB-{orderId} is {status}, nothing to cancel";
        }
        else
        {
            await Db.Run(db, "UPDATE orders SET status = 'pending_cancel' WHERE order_id = $1", orderId);
            await SendLater(db, account, new { type = "cancel", order_id = orderId, account });
            answer = $"TB-{orderId} pending_cancel, everything still held";
        }
        await transaction.CommitAsync();
        return answer;
    }

    public static void Map(WebApplication app)
    {
        app.MapPost("/orders", async (NewOrder order, Db db) =>
        {
            await using var connection = await db.Open();
            var (answer, orderId) = await Place(connection, order);
            return Results.Json(new { answer, order_id = orderId });
        });

        app.MapPost("/orders/{orderId:int}/cancel", async (int orderId, Db db) =>
        {
            await using var connection = await db.Open();
            return Results.Json(new { answer = await RequestCancel(connection, orderId) });
        });

        app.MapGet("/orders/{orderId:int}", async (int orderId, Db db) =>
        {
            await using var connection = await db.Open();
            string status; int filled, qty;
            await using (var row = await Db.Sql(connection, "SELECT status, filled_qty, qty FROM orders WHERE order_id = $1", orderId).ExecuteReaderAsync())
            {
                await row.ReadAsync();
                (status, filled, qty) = (row.GetString(0), row.GetInt32(1), row.GetInt32(2));
            }
            var history = new List<string>();
            await using (var row = await Db.Sql(connection, "SELECT line FROM order_events WHERE order_id = $1 ORDER BY event_id", orderId).ExecuteReaderAsync())
                while (await row.ReadAsync()) history.Add(row.GetString(0));
            return Results.Json(new { status, filled, qty, history });
        });
    }
}
