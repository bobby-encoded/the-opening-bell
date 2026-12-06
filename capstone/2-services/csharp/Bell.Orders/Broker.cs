using RabbitMQ.Client;

namespace Bell.Orders;

// The message broker, as the order service sees it. These names are its contract with the others.
//
//   orders.out (direct exchange)       this service publishes new orders and cancel requests here
//       routing key p0 or p1           one key for each partition of accounts
//   exchange.reports (fanout)          the exchange publishes what happened; every reader gets a copy
//       orders.reports                 this service's queue
//       orders.reports.dead            where a report goes if it can never be applied
//
// On Azure the fanout exchange is a Service Bus topic with subscriptions; on AWS, an SNS topic with SQS queues.
sealed class Broker(IConfiguration configuration)
{
    public const string OrdersOut = "orders.out";
    public const int Partitions = 2;
    public const string Reports = "exchange.reports";
    public const string Queue = "orders.reports";
    public const string DeadLetters = Queue + ".dead";

    // No address configured means no broker: the service still runs, and its own tests need nothing else.
    public string? Address { get; } = configuration.GetConnectionString("broker");

    // Every message about one account takes the same route, so the exchange sees an account's order
    // and its cancel in the order they were sent (chapters 4 and 20).
    // Other scenario: one shared queue with several consumers is faster, and a cancel can then
    // overtake the order it cancels.
    public static string PartitionOf(string account) => $"p{(account[^1] - '0') % Partitions}";

    public Task<IConnection> Connect() => new ConnectionFactory { Uri = new Uri(Address!) }.CreateConnectionAsync();

    public static async Task<IChannel> OpenChannel(IConnection connection, bool confirms = false)
    {
        // Publisher confirms: a publish waits for the broker to say it has the message.
        var channel = await connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: confirms, publisherConfirmationTrackingEnabled: confirms));
        // Declaring is safe to repeat: it creates what is missing and does nothing otherwise.
        await channel.ExchangeDeclareAsync(OrdersOut, ExchangeType.Direct, durable: true);
        await channel.ExchangeDeclareAsync(Reports, ExchangeType.Fanout, durable: true);
        await channel.ExchangeDeclareAsync(DeadLetters, ExchangeType.Fanout, durable: true);
        await channel.QueueDeclareAsync(DeadLetters, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(DeadLetters, DeadLetters, "");
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = DeadLetters });
        await channel.QueueBindAsync(Queue, Reports, "");
        return channel;
    }

    public async Task<uint> DeadLetterCount()
    {
        await using var connection = await Connect();
        await using var channel = await OpenChannel(connection);
        return (await channel.QueueDeclarePassiveAsync(DeadLetters)).MessageCount;
    }

    public async Task Purge()
    {
        await using var connection = await Connect();
        await using var channel = await OpenChannel(connection);
        await channel.QueuePurgeAsync(Queue);
        await channel.QueuePurgeAsync(DeadLetters);
    }
}
