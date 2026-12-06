using System.Text;
using Bell.Ledger;
using Npgsql;
using Xunit;

namespace Bell.Tests;

// The ledger service alone: its own database, no broker and no other service.
[Collection("database")]
public class LedgerTests
{
    const string LedgerDb = "Host=localhost;Port=55450;Username=tally;Password=local-lab-only;Database=ledger_db";
    const string Trade = """
        {"exec_id": "E-1", "kind": "trade", "qty": 25, "price_cents": 4105, "order_id": 88201,
         "account": "TB-1001", "side": "buy", "symbol": "LDLM"}
        """;

    static async Task<NpgsqlConnection> Fresh()
    {
        var db = new NpgsqlConnection(LedgerDb);
        await db.OpenAsync();
        await Db.Run(db, Db.Schema);
        return db;
    }

    static ReadOnlyMemory<byte> Body(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public async Task A_trade_is_four_entries_that_add_to_zero()
    {
        await using var db = await Fresh();
        Assert.Equal("applied", await Reports.Handle(db, Body(Trade)));
        Assert.Equal(4L, await Db.Scalar(db, "SELECT count(*) FROM ledger WHERE txn = 'E-1'"));
        Assert.Equal(0L, await Db.Scalar(db, "SELECT count(*) FROM (SELECT asset FROM ledger GROUP BY asset HAVING sum(amount) <> 0) x"));
    }

    [Fact]
    public async Task A_trade_delivered_twice_is_posted_once()
    {
        await using var db = await Fresh();
        await Reports.Handle(db, Body(Trade));
        Assert.Equal("duplicate", await Reports.Handle(db, Body(Trade)));
        Assert.Equal(4L, await Db.Scalar(db, "SELECT count(*) FROM ledger WHERE txn = 'E-1'"));
    }

    [Fact]
    public async Task An_unknown_account_is_dead_lettered_and_posts_nothing()
    {
        await using var db = await Fresh();
        Assert.Equal("dead-letter", await Reports.Handle(db, Body(Trade.Replace("TB-1001", "TB-0000"))));
        Assert.Equal(0L, await Db.Scalar(db, "SELECT count(*) FROM ledger WHERE txn = 'E-1'"));
    }

    [Fact]
    public async Task A_cancel_moves_no_money()
    {
        await using var db = await Fresh();
        Assert.Equal("skipped", await Reports.Handle(db, Body(Trade.Replace("\"trade\"", "\"cancelled\""))));
    }
}
