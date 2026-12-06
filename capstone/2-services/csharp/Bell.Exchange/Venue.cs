using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

record Resting(int OrderId, string ClientOrderId, string Account, string Side, string Symbol, int Qty)
{
    public int Open { get; set; } = Qty;
}

record Trade(string ExecId, int OrderId, int Qty, int PriceCents);

// The venue: orders rest here until the opening bell, then trade according to the script.
sealed class Venue(Broker broker) : BackgroundService
{
    readonly Dictionary<int, Resting> orders = [];
    readonly Lock gate = new();
    int nextCancel = 4;
    bool open;

    public List<Trade> Record { get; } = [];
    public List<Resting> Resting { get; } = [];

    public async Task Reset()
    {
        // Empty the order queues too, so that nothing sent before the reset turns up after it.
        await broker.Purge();
        lock (gate)
        {
            orders.Clear(); Record.Clear(); Resting.Clear();
            (nextCancel, open) = (4, false);
        }
    }

    async Task Fill(IChannel channel, Resting order)
    {
        var seen = new HashSet<string>();
        foreach (var (execId, qty, priceCents) in Script.Fills.GetValueOrDefault(order.ClientOrderId, []))
        {
            if (seen.Add(execId))
            {
                order.Open -= qty;
                lock (gate) Record.Add(new Trade(execId, order.OrderId, qty, priceCents));
            }
            await Broker.Report(channel, new
            {
                exec_id = execId, kind = "trade", qty, price_cents = priceCents,
                order_id = order.OrderId, account = order.Account, side = order.Side, symbol = order.Symbol,
            });
        }
        if (order.ClientOrderId == Script.StrayAfter) await Broker.Report(channel, Script.Stray);
    }

    // The opening bell: everything that was resting trades now, in the order it arrived.
    public async Task<int> RingTheBell()
    {
        List<Resting> resting;
        lock (gate)
        {
            open = true;
            resting = [.. Resting];
            Resting.Clear();
        }
        await using var connection = await broker.Connect();
        await using var channel = await Broker.OpenChannel(connection);
        foreach (var order in resting) await Fill(channel, order);
        return resting.Count;
    }

    async Task OnOrder(IChannel channel, JsonElement message)
    {
        int orderId = message.GetProperty("order_id").GetInt32();
        if (message.GetProperty("type").GetString() == "new")
        {
            Resting order;
            bool fillNow;
            lock (gate)
            {
                // The same order delivered again. The exchange keys orders by ID and ignores the repeat.
                if (orders.ContainsKey(orderId)) return;
                order = new Resting(orderId, message.GetProperty("client_order_id").GetString()!, message.GetProperty("account").GetString()!,
                    message.GetProperty("side").GetString()!, message.GetProperty("symbol").GetString()!, message.GetProperty("qty").GetInt32());
                orders[orderId] = order;
                fillNow = open;
                if (!fillNow) Resting.Add(order);
            }
            if (fillNow) await Fill(channel, order);
        }
        else
        {
            Resting order;
            string execId;
            lock (gate)
            {
                order = orders[orderId];
                execId = $"E-{nextCancel++}";
            }
            await Broker.Report(channel, new
            {
                exec_id = execId, kind = "cancelled", order_id = orderId, open = order.Open,
                account = order.Account, side = order.Side, symbol = order.Symbol,
            });
            order.Open = 0;
        }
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
                // One queue for each partition, read one message at a time. An account's order and its
                // cancel arrive on the same queue, so they are handled in the order they were sent.
                await channel.BasicQosAsync(0, 1, false);
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    await OnOrder(channel, JsonDocument.Parse(delivery.Body).RootElement);
                    await channel.BasicAckAsync(delivery.DeliveryTag, false);
                };
                foreach (var partition in Broker.Partitions)
                    await channel.BasicConsumeAsync(Broker.QueueFor(partition), autoAck: false, consumer);
                await Task.Delay(Timeout.Infinite, stopping);
            }
            catch (Exception) when (!stopping.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), stopping);
            }
        }
    }
}
