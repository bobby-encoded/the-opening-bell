// The ledger service. It owns the record of money and shares: a double-entry ledger fed by exchange reports.
//
//   Reports.cs    its queue of reports, and how a trade becomes four entries
//   Broker.cs     the names it uses on the message broker
//   Db.cs         its own database
//
// Run it alone:  dotnet run --project Bell.Ledger
using Bell.Ledger;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddSingleton<Db>();
builder.Services.AddSingleton<Broker>();
builder.Services.AddHostedService<Reports>();

var app = builder.Build();
await using (var connection = await app.Services.GetRequiredService<Db>().Open())
{
    // Create the tables on the first start only. A restart must find everything it had saved.
    if (await Db.Scalar(connection, "SELECT to_regclass('ledger')::text") is null or DBNull)
        await Db.Run(connection, Db.Schema);
}

app.MapDefaultEndpoints();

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
    var entries = (long)(await Db.Scalar(connection, "SELECT count(*) FROM ledger"))!;
    var off = (long)(await Db.Scalar(connection,
        "SELECT count(*) FROM (SELECT asset FROM ledger GROUP BY asset HAVING sum(amount) <> 0) x"))!;
    var cash = new Dictionary<string, long>();
    await using (var row = await Db.Sql(connection,
        "SELECT account, sum(amount)::bigint FROM ledger WHERE asset = 'CAD' AND account <> 'street' GROUP BY account").ExecuteReaderAsync())
        while (await row.ReadAsync()) cash[row.GetString(0)] = row.GetInt64(1);
    var trades = new List<string>();
    await using (var row = await Db.Sql(connection, "SELECT exec_id FROM inbox ORDER BY exec_id").ExecuteReaderAsync())
        while (await row.ReadAsync()) trades.Add(row.GetString(0));
    return Results.Json(new
    {
        entries, assets_off = off, cash_cents = cash, trades_posted = trades.Count, trades,
        dead_letters = await broker.DeadLetterCount(),
    });
});

app.Run();
