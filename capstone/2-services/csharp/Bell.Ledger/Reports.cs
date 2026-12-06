using System.Text.Json;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Bell.Ledger;

// The ledger's reader of exchange reports, and how a trade becomes four entries.
//
// The order service reads the same reports from a different queue. Neither knows about the other.
sealed class Reports(Db db, Broker broker) : BackgroundService
{
    // Post one trade as four entries. Returns "applied", "duplicate", "skipped" or "dead-letter".
    public static async Task<string> Handle(NpgsqlConnection database, ReadOnlyMemory<byte> body)
    {
        string execId, account, symbol, side; long qty, priceCents;
        try
        {
            var json = JsonDocument.Parse(body).RootElement;
            if (json.GetProperty("kind").GetString() != "trade") return "skipped";
            (execId, account, symbol, side) = (json.GetProperty("exec_id").GetString()!, json.GetProperty("account").GetString()!,
                json.GetProperty("symbol").GetString()!, json.GetProperty("side").GetString()!);
            (qty, priceCents) = (json.GetProperty("qty").GetInt64(), json.GetProperty("price_cents").GetInt64());
        }
        catch (Exception unreadable) when (unreadable is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return "dead-letter";
        }

        long sign = side == "buy" ? 1 : -1, value = qty * priceCents;
        await using var transaction = await database.BeginTransactionAsync();
        if (await Db.Scalar(database, "SELECT 1 FROM known_accounts WHERE account = $1", account) is null) return "dead-letter";
        // The inbox row and the entries are saved together, so a report is posted exactly once however
        // many times the broker delivers it.
        if (await Db.Scalar(database, "INSERT INTO inbox VALUES ($1) ON CONFLICT DO NOTHING RETURNING exec_id", execId) is null)
            return "duplicate";
        // What the customer gets, the street gives, in each asset. Every transaction adds to zero.
        await Db.Run(database,
            """
            INSERT INTO ledger (txn, account, asset, amount) VALUES
              ($1, $2, $3, $4), ($1, 'street', $3, -$4), ($1, $2, 'CAD', -$5), ($1, 'street', 'CAD', $5)
            """, execId, account, symbol, sign * qty, sign * value);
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
