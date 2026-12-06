#:sdk Microsoft.NET.Sdk.Web
#:package Npgsql@11.0.0
#:property PublishAot=false

using System.Globalization;
using System.Text.Json.Serialization;
using Npgsql;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string dsn = Environment.GetEnvironmentVariable("TB_DSN_NPGSQL")
    ?? "Host=localhost;Port=55432;Username=tally;Password=local-lab-only;Database=tallybell";
var work = TimeSpan.FromMilliseconds(500);

var builder = WebApplication.CreateBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();
var db = NpgsqlDataSource.Create(dsn);

await using (var schema = db.CreateCommand(File.ReadAllText(Path.Combine(AppContext.GetData("EntryPointFileDirectoryPath") as string ?? ".", "lab.sql"))))
    await schema.ExecuteNonQueryAsync();

app.MapPost("/orders", async (OrderRequest order, string? mode) =>
{
    string details = $"{order.Side} {order.Qty} {order.Symbol} @ {order.LimitPrice:F2}";
    await using var conn = await db.OpenConnectionAsync();

    if (mode == "no-key")
    {
        await Task.Delay(work);
        await using var insert = new NpgsqlCommand(
            "INSERT INTO ch05_orders (account_id, details, status) VALUES ($1, $2, 'accepted') RETURNING order_id", conn);
        insert.Parameters.AddWithValue(order.AccountId);
        insert.Parameters.AddWithValue(details);
        return Results.Ok(new { status = "accepted", order_id = (long)(await insert.ExecuteScalarAsync())! });
    }

    await using var claim = new NpgsqlCommand(
        """
        INSERT INTO ch05_orders (account_id, client_order_id, details, status)
        VALUES ($1, $2, $3, 'pending')
        ON CONFLICT (account_id, client_order_id) DO NOTHING
        RETURNING order_id
        """, conn);
    claim.Parameters.AddWithValue(order.AccountId);
    claim.Parameters.AddWithValue(order.ClientOrderId ?? "");
    claim.Parameters.AddWithValue(details);
    if (await claim.ExecuteScalarAsync() is long claimed)
    {
        await Task.Delay(work);
        await using var done = new NpgsqlCommand("UPDATE ch05_orders SET status = 'accepted' WHERE order_id = $1", conn);
        done.Parameters.AddWithValue(claimed);
        await done.ExecuteNonQueryAsync();
        return Results.Ok(new { status = "accepted", order_id = claimed });
    }

    long orderId = 0;
    for (int i = 0; i < 40; i++)
    {
        await using var read = new NpgsqlCommand(
            "SELECT order_id, details, status FROM ch05_orders WHERE account_id = $1 AND client_order_id = $2", conn);
        read.Parameters.AddWithValue(order.AccountId);
        read.Parameters.AddWithValue(order.ClientOrderId ?? "");
        await using var r = await read.ExecuteReaderAsync();
        await r.ReadAsync();
        orderId = r.GetInt64(0);
        if (r.GetString(1) != details)
            return Results.Json(new { status = "rejected", reason = "client_order_id_reused" }, statusCode: 422);
        string status = r.GetString(2);
        if (status != "pending")
            return Results.Ok(new { status, order_id = orderId, repeat = true });
        await r.CloseAsync();
        await Task.Delay(50);
    }
    return Results.Json(new { status = "pending", order_id = orderId }, statusCode: 202);
});

app.MapGet("/orders/count", async () =>
{
    await using var cmd = db.CreateCommand("SELECT count(*) FROM ch05_orders");
    return Results.Ok(new { orders = (long)(await cmd.ExecuteScalarAsync())! });
});

app.MapPost("/reset", async () =>
{
    await using var cmd = db.CreateCommand("TRUNCATE ch05_orders RESTART IDENTITY");
    await cmd.ExecuteNonQueryAsync();
    return Results.Ok(new { status = "reset" });
});

app.Run("http://127.0.0.1:8105");

record OrderRequest(
    [property: JsonPropertyName("account_id")] string AccountId,
    [property: JsonPropertyName("client_order_id")] string? ClientOrderId,
    string Symbol,
    int Qty,
    [property: JsonPropertyName("limit_price")] double LimitPrice,
    string Side = "buy");
