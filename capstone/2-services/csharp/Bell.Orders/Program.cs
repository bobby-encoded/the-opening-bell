// The order service. It owns orders, holds and buying power, and talks to the exchange through the broker.
//
//   OrderDesk.cs    place and cancel: one transaction each, with the outgoing message in an outbox
//   OutboxRelay.cs  the relay that publishes the outbox
//   Reports.cs      this service's queue of reports from the exchange
//   Broker.cs       the names it uses on the message broker
//   Db.cs           its own database
//
// Run it alone:  dotnet run --project Bell.Orders
using Bell.Orders;

var builder = WebApplication.CreateBuilder(args);
// Service discovery, tracing and the /health route: what Aspire needs from a service.
builder.AddServiceDefaults();
builder.Services.AddSingleton<Db>();
builder.Services.AddSingleton<Broker>();
builder.Services.AddHostedService<OutboxRelay>();
builder.Services.AddHostedService<Reports>();

var app = builder.Build();
await using (var connection = await app.Services.GetRequiredService<Db>().Open())
{
    // Create the tables on the first start only. A restart must find everything it had saved.
    if (await Db.Scalar(connection, "SELECT to_regclass('orders')::text") is null or DBNull)
        await Db.Run(connection, Db.Schema);
}

app.MapDefaultEndpoints();
OrderDesk.Map(app);

app.MapPost("/admin/reset", async (Db db, Broker broker) =>
{
    await using var connection = await db.Open();
    await Db.Run(connection, Db.Schema);
    if (broker.Address is not null) await broker.Purge();
    return Results.Json(new { reset = true });
});

app.MapGet("/close", async (Db db, Broker broker) =>
{
    await using var connection = await db.Open();
    var rows = new List<(string Account, string Owner, long Cash, long Reserved)>();
    await using (var row = await Db.Sql(connection, "SELECT account_id, owner, cash_cents, reserved_cents FROM accounts ORDER BY account_id").ExecuteReaderAsync())
        while (await row.ReadAsync()) rows.Add((row.GetString(0), row.GetString(1), row.GetInt64(2), row.GetInt64(3)));
    var accounts = new List<object>();
    foreach (var a in rows)
    {
        var ldlm = (int)(await Db.Scalar(connection, "SELECT qty FROM positions WHERE account_id = $1 AND symbol = 'LDLM'", a.Account))!;
        accounts.Add(new { account = a.Account, owner = a.Owner, cash_cents = a.Cash, reserved_cents = a.Reserved, ldlm });
    }
    var orders = new List<string>();
    await using (var row = await Db.Sql(connection, "SELECT order_id, status, filled_qty, qty FROM orders ORDER BY order_id").ExecuteReaderAsync())
        while (await row.ReadAsync()) orders.Add($"TB-{row.GetInt32(0)} {row.GetString(1)} {row.GetInt32(2)}/{row.GetInt32(3)}");
    var applied = (long)(await Db.Scalar(connection, "SELECT count(*) FROM inbox"))!;
    var sent = (long)(await Db.Scalar(connection, "SELECT count(*) FROM outbox"))!;
    var waiting = (long)(await Db.Scalar(connection, "SELECT count(*) FROM outbox WHERE published_at IS NULL"))!;
    uint? deadLetters = null;
    try
    {
        deadLetters = await broker.DeadLetterCount();
    }
    catch (Exception)
    {
        // The broker is unreachable. This service still answers from its own database.
    }
    return Results.Json(new { accounts, orders, reports_applied = applied, outbox_sent = sent, outbox_waiting = waiting, dead_letters = deadLetters });
});

app.Run();
