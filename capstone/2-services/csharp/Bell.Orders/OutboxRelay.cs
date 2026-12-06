using System.Text;
using Npgsql;
using RabbitMQ.Client;

namespace Bell.Orders;

// The outbox relay (chapter 9): copies saved messages to the broker, in order, and marks each one only
// after the broker has confirmed it.
sealed class OutboxRelay(Db db, Broker broker) : BackgroundService
{
    static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        if (broker.Address is null) return;
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await using var connection = await broker.Connect();
                await using var channel = await Broker.OpenChannel(connection, confirms: true);
                await using var database = await db.Open();
                while (!stopping.IsCancellationRequested)
                {
                    // The channel has publisher confirms on, so the publish returns only when the broker
                    // has the message. Persistent asks the broker to write it to disk.
                    await PublishPending(database, (partition, body) => channel.BasicPublishAsync(Broker.OrdersOut, partition, false,
                        new BasicProperties { Persistent = true, ContentType = "application/json" }, body).AsTask());
                    await Task.Delay(Poll, stopping);
                }
            }
            catch (Exception) when (!stopping.IsCancellationRequested)
            {
                // The broker or the database went away. Nothing is lost: unpublished rows are still in the outbox.
                await Task.Delay(TimeSpan.FromSeconds(1), stopping);
            }
        }
    }

    // If the process dies after publishing and before the UPDATE, the row is published again on the
    // next pass. Delivery is at least once, so the exchange must cope with a repeat. It does: it keys
    // every order by its ID (chapter 5).
    public static async Task<int> PublishPending(NpgsqlConnection database, Func<string, byte[], Task> publish)
    {
        var pending = new List<(long Id, string Partition, byte[] Body)>();
        await using (var row = await Db.Sql(database,
            "SELECT message_id, partition, body FROM outbox WHERE published_at IS NULL ORDER BY message_id").ExecuteReaderAsync())
        {
            while (await row.ReadAsync())
                pending.Add((row.GetInt64(0), row.GetString(1), Encoding.UTF8.GetBytes(row.GetString(2))));
        }
        foreach (var (id, partition, body) in pending)
        {
            await publish(partition, body);
            await Db.Run(database, "UPDATE outbox SET published_at = now() WHERE message_id = $1", id);
        }
        return pending.Count;
    }
}
