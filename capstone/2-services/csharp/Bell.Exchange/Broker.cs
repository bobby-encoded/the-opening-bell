using System.Text.Json;
using RabbitMQ.Client;

// The message broker, as the exchange sees it.
//
//   orders.out (direct)          orders and cancel requests arrive here
//       exchange.orders.p0, p1   one queue for each partition of accounts
//   exchange.reports (fanout)    this side publishes what happened
sealed class Broker(IConfiguration configuration)
{
    public const string OrdersOut = "orders.out";
    public const string Reports = "exchange.reports";
    public static readonly string[] Partitions = ["p0", "p1"];

    public string? Address { get; } = configuration.GetConnectionString("broker");

    public static string QueueFor(string partition) => $"exchange.orders.{partition}";

    public Task<IConnection> Connect() => new ConnectionFactory { Uri = new Uri(Address!) }.CreateConnectionAsync();

    public static async Task<IChannel> OpenChannel(IConnection connection)
    {
        var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(OrdersOut, ExchangeType.Direct, durable: true);
        await channel.ExchangeDeclareAsync(Reports, ExchangeType.Fanout, durable: true);
        foreach (var partition in Partitions)
        {
            await channel.QueueDeclareAsync(QueueFor(partition), durable: true, exclusive: false, autoDelete: false);
            await channel.QueueBindAsync(QueueFor(partition), OrdersOut, partition);
        }
        return channel;
    }

    public static Task Report(IChannel channel, object body) =>
        channel.BasicPublishAsync(Reports, "", false, new BasicProperties { Persistent = true, ContentType = "application/json" },
            JsonSerializer.SerializeToUtf8Bytes(body)).AsTask();

    public async Task Purge()
    {
        await using var connection = await Connect();
        await using var channel = await OpenChannel(connection);
        foreach (var partition in Partitions) await channel.QueuePurgeAsync(QueueFor(partition));
    }
}
