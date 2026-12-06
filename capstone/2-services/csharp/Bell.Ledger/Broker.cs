using RabbitMQ.Client;

namespace Bell.Ledger;

// The message broker, as the ledger service sees it. These names are its contract with the others.
//
//   exchange.reports (fanout)   the exchange publishes what happened; every reader gets a copy
//       ledger.reports          this service's queue
//       ledger.reports.dead     where a report goes if it can never be posted
sealed class Broker(IConfiguration configuration)
{
    public const string Exchange = "exchange.reports";
    public const string Queue = "ledger.reports";
    public const string DeadLetters = Queue + ".dead";

    public string? Address { get; } = configuration.GetConnectionString("broker");

    public Task<IConnection> Connect() => new ConnectionFactory { Uri = new Uri(Address!) }.CreateConnectionAsync();

    public static async Task<IChannel> OpenChannel(IConnection connection)
    {
        var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Fanout, durable: true);
        await channel.ExchangeDeclareAsync(DeadLetters, ExchangeType.Fanout, durable: true);
        await channel.QueueDeclareAsync(DeadLetters, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(DeadLetters, DeadLetters, "");
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = DeadLetters });
        await channel.QueueBindAsync(Queue, Exchange, "");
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
