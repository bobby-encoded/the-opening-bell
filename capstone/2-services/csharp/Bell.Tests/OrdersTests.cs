using System.Text;
using Bell.Orders;
using Npgsql;
using Xunit;

namespace Bell.Tests;

// The order service alone: its own database, no broker and no other service.
// Needs the capstone's Postgres only (docker compose up -d --wait db, in the capstone folder).
[Collection("database")]
public class OrdersTests
{
    const string OrdersDb = "Host=localhost;Port=55450;Username=tally;Password=local-lab-only;Database=orders_db";
    static readonly NewOrder Buy = new("TB-1001", "maya-ph-0001", "buy", "LDLM", 40, 4120);
    const string Fill = """{"exec_id": "E-1", "order_id": 88201, "kind": "trade", "qty": 25, "price_cents": 4105}""";

    static async Task<NpgsqlConnection> Fresh()
    {
        var db = new NpgsqlConnection(OrdersDb);
        await db.OpenAsync();
        await Db.Run(db, Db.Schema);
        return db;
    }

    static ReadOnlyMemory<byte> Body(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public async Task A_retried_tap_places_one_order_and_one_message()
    {
        await using var db = await Fresh();
        var (first, _) = await OrderDesk.Place(db, Buy);
        var (again, _) = await OrderDesk.Place(db, Buy);
        Assert.Equal(first + " (the same order, nothing new placed)", again);
        Assert.Equal(1L, await Db.Scalar(db, "SELECT count(*) FROM outbox"));
        Assert.Equal(164800L, await Db.Scalar(db, "SELECT reserved_cents FROM accounts WHERE account_id = 'TB-1001'"));
    }

    [Fact]
    public async Task A_rejected_order_sends_nothing()
    {
        await using var db = await Fresh();
        var (answer, _) = await OrderDesk.Place(db, Buy with { Symbol = "KTWK" });
        Assert.Equal("rejected: KTWK is halted", answer);
        Assert.Equal(0L, await Db.Scalar(db, "SELECT count(*) FROM outbox"));
    }

    [Fact]
    public async Task A_report_delivered_twice_is_applied_once()
    {
        await using var db = await Fresh();
        await OrderDesk.Place(db, Buy);
        Assert.Equal("applied", await Reports.Handle(db, Body(Fill)));
        Assert.Equal("duplicate", await Reports.Handle(db, Body(Fill)));
        Assert.Equal(25, await Db.Scalar(db, "SELECT filled_qty FROM orders WHERE order_id = 88201"));
    }

    [Fact]
    public async Task Reports_that_can_never_be_applied_are_dead_lettered()
    {
        await using var db = await Fresh();
        Assert.Equal("dead-letter", await Reports.Handle(db, Body("not json")));
        Assert.Equal("dead-letter", await Reports.Handle(db, Body(Fill.Replace("88201", "99999"))));
    }

    [Fact]
    public async Task A_cancel_releases_nothing_until_the_exchange_answers()
    {
        await using var db = await Fresh();
        await OrderDesk.Place(db, Buy);
        await OrderDesk.RequestCancel(db, 88201);
        Assert.Equal(164800L, await Db.Scalar(db, "SELECT reserved_cents FROM accounts WHERE account_id = 'TB-1001'"));
        await Reports.Handle(db, Body("""{"exec_id": "E-4", "order_id": 88201, "kind": "cancelled"}"""));
        Assert.Equal(0L, await Db.Scalar(db, "SELECT reserved_cents FROM accounts WHERE account_id = 'TB-1001'"));
    }

    [Fact]
    public async Task The_relay_keeps_a_message_until_the_broker_has_it()
    {
        await using var db = await Fresh();
        await OrderDesk.Place(db, Buy);
        var published = new List<string>();
        bool fail = true;
        Task Publish(string partition, byte[] body)
        {
            if (fail) { fail = false; throw new IOException("broker unreachable"); }
            published.Add(partition);
            return Task.CompletedTask;
        }
        await Assert.ThrowsAsync<IOException>(() => OutboxRelay.PublishPending(db, Publish));
        Assert.Equal(1L, await Db.Scalar(db, "SELECT count(*) FROM outbox WHERE published_at IS NULL"));
        Assert.Equal(1, await OutboxRelay.PublishPending(db, Publish));
        Assert.Equal(0, await OutboxRelay.PublishPending(db, Publish));
        Assert.Equal(["p1"], published);
    }
}
