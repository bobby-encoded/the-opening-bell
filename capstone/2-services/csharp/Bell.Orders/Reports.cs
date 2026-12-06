using System.Text.Json;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Bell.Orders;

// Reports from the exchange: this service's queue, and what each report does to an order.
//
// Three rules (chapters 6, 7 and 9):
//   - acknowledge a report only after it has been applied, so a crash in between means it comes again;
//   - applying it twice is impossible, because its ID goes into the inbox in the same transaction;
//   - a report that can never be applied goes to the dead-letter queue, and the ones behind it carry on.
sealed class Reports(Db db, Broker broker) : BackgroundService
{
    static Task Release(NpgsqlConnection database, string account, string side, string symbol, int qty, int limitCents) =>
        side == "buy"
            ? Db.Run(database, "UPDATE accounts SET reserved_cents = reserved_cents - $1 WHERE account_id = $2", (long)qty * limitCents, account)
            : Db.Run(database, "UPDATE positions SET reserved_qty = reserved_qty - $1 WHERE account_id = $2 AND symbol = $3", qty, account, symbol);

    static Task Note(NpgsqlConnection database, int orderId, string line) =>
        Db.Run(database, "INSERT INTO order_events (order_id, line) VALUES ($1, $2)", orderId, line);

    // Apply one report. Returns "applied", "duplicate", or "dead-letter".
    public static async Task<string> Handle(NpgsqlConnection database, ReadOnlyMemory<byte> body)
    {
        string execId, kind; int orderId, qty, priceCents;
        try
        {
            var json = JsonDocument.Parse(body).RootElement;
            (execId, orderId, kind) = (json.GetProperty("exec_id").GetString()!, json.GetProperty("order_id").GetInt32(), json.GetProperty("kind").GetString()!);
            qty = json.TryGetProperty("qty", out var q) ? q.GetInt32() : 0;
            priceCents = json.TryGetProperty("price_cents", out var p) ? p.GetInt32() : 0;
        }
        catch (Exception unreadable) when (unreadable is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return "dead-letter";
        }

        await using var transaction = await database.BeginTransactionAsync();
        string account, side, symbol, status; int total, limitCents, filled;
        await using (var row = await Db.Sql(database,
            "SELECT account_id, side, symbol, qty, limit_cents, status, filled_qty FROM orders WHERE order_id = $1 FOR UPDATE", orderId).ExecuteReaderAsync())
        {
            // A report for an order we never sent. Retrying won't make it ours.
            if (!await row.ReadAsync()) return "dead-letter";
            (account, side, symbol) = (row.GetString(0), row.GetString(1), row.GetString(2));
            (total, limitCents, status, filled) = (row.GetInt32(3), row.GetInt32(4), row.GetString(5), row.GetInt32(6));
        }
        var fresh = await Db.Scalar(database, "INSERT INTO inbox VALUES ($1) ON CONFLICT DO NOTHING RETURNING exec_id", execId);
        if (fresh is null)
        {
            await Note(database, orderId, $"{execId} again: already applied, ignored");
            await transaction.CommitAsync();
            return "duplicate";
        }

        string target = kind == "cancelled" ? "cancelled"
            : filled + qty == total ? "filled"
            : status == "pending_cancel" ? "pending_cancel" : "partially_filled";
        // Returning here without a commit undoes the inbox row, so nothing about this report is kept.
        if (!OrderDesk.CanMove(status, target)) return "dead-letter";

        if (kind == "cancelled")
        {
            await Release(database, account, side, symbol, total - filled, limitCents);
            await Db.Run(database, "UPDATE orders SET status = 'cancelled' WHERE order_id = $1", orderId);
            await Note(database, orderId, $"{execId}: cancelled, {total - filled} released");
            await transaction.CommitAsync();
            return "applied";
        }

        int sign = side == "buy" ? 1 : -1;
        await Release(database, account, side, symbol, qty, limitCents);
        // This service keeps its own running cash and positions, to answer "can this account afford
        // the next order?" without asking anyone. The ledger service keeps the record. The two are
        // compared at the close.
        await Db.Run(database, "UPDATE accounts SET cash_cents = cash_cents - $1 WHERE account_id = $2", (long)sign * qty * priceCents, account);
        await Db.Run(database, "INSERT INTO positions (account_id, symbol, qty) VALUES ($1, $2, 0) ON CONFLICT DO NOTHING", account, symbol);
        await Db.Run(database, "UPDATE positions SET qty = qty + $1 WHERE account_id = $2 AND symbol = $3", sign * qty, account, symbol);
        await Db.Run(database, "UPDATE orders SET status = $1, filled_qty = filled_qty + $2 WHERE order_id = $3", target, qty, orderId);
        await Note(database, orderId, $"{execId}: {qty} at {Db.Money(priceCents)}, {target} {filled + qty}/{total}");
        await transaction.CommitAsync();
        return "applied";
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        if (broker.Address is null) return;
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await using var connection = await broker.Connect();
                await using var channel = await Broker.OpenChannel(connection);
                await using var database = await db.Open();
                await channel.BasicQosAsync(0, 1, false);
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    // A temporary failure, such as the database being down, throws here. The message is
                    // not acknowledged, and the broker delivers it again.
                    if (await Handle(database, delivery.Body) == "dead-letter") await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false);
                    else await channel.BasicAckAsync(delivery.DeliveryTag, false);
                };
                await channel.BasicConsumeAsync(Broker.Queue, autoAck: false, consumer);
                await Task.Delay(Timeout.Infinite, stopping);
            }
            catch (Exception) when (!stopping.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), stopping);
            }
        }
    }
}
