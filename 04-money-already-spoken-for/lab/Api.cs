#:sdk Microsoft.NET.Sdk.Web
#:package Npgsql@11.0.0
#:property PublishAot=false

using Npgsql;

const string Dsn = "Host=localhost;Port=55432;Username=tally;Password=local-lab-only;Database=tallybell";
var riskCheck = TimeSpan.FromMilliseconds(50);

var builder = WebApplication.CreateBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();
var db = NpgsqlDataSource.Create(Dsn);

app.MapPost("/orders", async (OrderRequest order, string? mode) =>
{
    long cost = (long)Math.Round(order.Qty * order.LimitPrice * 100);
    await using var conn = await db.OpenConnectionAsync();

    if (mode == "check-then-hold")
    {
        await using var read = new NpgsqlCommand(
            "SELECT cash_cents - reserved_cents FROM accounts WHERE account_id = $1", conn);
        read.Parameters.AddWithValue(order.AccountId);
        long available = (long)(await read.ExecuteScalarAsync())!;
        await Task.Delay(riskCheck);
        if (available < cost) return Results.Ok(new { status = "rejected", reason = "insufficient_buying_power" });
        await using var hold = new NpgsqlCommand(
            "UPDATE accounts SET reserved_cents = reserved_cents + $1 WHERE account_id = $2", conn);
        hold.Parameters.AddWithValue(cost);
        hold.Parameters.AddWithValue(order.AccountId);
        await hold.ExecuteNonQueryAsync();
    }
    else
    {
        await Task.Delay(riskCheck);
        await using var reserve = new NpgsqlCommand(
            """
            UPDATE accounts SET reserved_cents = reserved_cents + $1
            WHERE account_id = $2 AND cash_cents - reserved_cents >= $1
            RETURNING cash_cents - reserved_cents
            """, conn);
        reserve.Parameters.AddWithValue(cost);
        reserve.Parameters.AddWithValue(order.AccountId);
        if (await reserve.ExecuteScalarAsync() is null)
            return Results.Ok(new { status = "rejected", reason = "insufficient_buying_power" });
    }

    await using var insert = new NpgsqlCommand(
        """
        INSERT INTO orders (account_id, symbol, side, qty, limit_cents, cost_cents, status)
        VALUES ($1, $2, $3, $4, $5, $6, 'accepted') RETURNING order_id
        """, conn);
    insert.Parameters.AddWithValue(order.AccountId);
    insert.Parameters.AddWithValue(order.Symbol);
    insert.Parameters.AddWithValue(order.Side);
    insert.Parameters.AddWithValue(order.Qty);
    insert.Parameters.AddWithValue((long)Math.Round(order.LimitPrice * 100));
    insert.Parameters.AddWithValue(cost);
    var orderId = await insert.ExecuteScalarAsync();
    return Results.Ok(new { status = "accepted", order_id = orderId });
});

app.MapGet("/accounts/{accountId}", async (string accountId) =>
{
    await using var cmd = db.CreateCommand("SELECT cash_cents, reserved_cents FROM accounts WHERE account_id = $1");
    cmd.Parameters.AddWithValue(accountId);
    await using var r = await cmd.ExecuteReaderAsync();
    await r.ReadAsync();
    long cash = r.GetInt64(0), reserved = r.GetInt64(1);
    return Results.Ok(new { account_id = accountId, cash_cents = cash, reserved_cents = reserved, available_cents = cash - reserved });
});

app.MapPost("/reset", async () =>
{
    await using var cmd = db.CreateCommand("DELETE FROM orders; UPDATE accounts SET reserved_cents = 0;");
    await cmd.ExecuteNonQueryAsync();
    return Results.Ok(new { status = "reset" });
});

app.Run("http://127.0.0.1:8002");

record OrderRequest(
    [property: System.Text.Json.Serialization.JsonPropertyName("account_id")] string AccountId,
    string Symbol,
    int Qty,
    [property: System.Text.Json.Serialization.JsonPropertyName("limit_price")] double LimitPrice,
    string Side = "buy");
